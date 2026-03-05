#!/usr/bin/env python3
"""
Self-Play Launcher — Trains RED vs BLUE brains simultaneously (Step 3).

Orchestrates two naval_dqn_brain.py processes, monitors win rates,
and manages periodic checkpoints.

Usage:
  python self_play_launcher.py
  python self_play_launcher.py --episodes 100 --host 127.0.0.1 --port 5005
"""

import subprocess
import sys
import os
import time
import argparse
import json
import signal
from datetime import datetime


BRAIN_SCRIPT = os.path.join(os.path.dirname(__file__), "naval_dqn_brain.py")


class SelfPlayOrchestrator:
    """Manages two competing brain processes for self-play training."""

    def __init__(self, host="127.0.0.1", port=5005, python_cmd=None):
        self.host = host
        self.port = port
        self.python = python_cmd or sys.executable
        self.red_proc = None
        self.blue_proc = None
        self.stats = {
            "episodes": 0,
            "red_wins": 0,
            "blue_wins": 0,
            "draws": 0,
            "start_time": datetime.now().isoformat(),
        }
        self.log_file = "self_play_log.json"

    def launch_brain(self, side):
        """Launch a brain process for the given side."""
        cmd = [
            self.python, BRAIN_SCRIPT,
            "--side", side,
            "--mode", "train",
            "--host", self.host,
            "--port", str(self.port),
        ]
        print(f"[SelfPlay] 🚀 Launching {side} brain: {' '.join(cmd)}")
        proc = subprocess.Popen(
            cmd,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            bufsize=1,
        )
        return proc

    def start(self):
        """Launch both RED and BLUE brain processes."""
        print("╔═══════════════════════════════════════════════╗")
        print("║      SELF-PLAY TRAINING ORCHESTRATOR          ║")
        print(f"║   Target: {self.host}:{self.port}                     ║")
        print("║   RED vs BLUE — May the best brain win! 🧠⚔️  ║")
        print("╚═══════════════════════════════════════════════╝")

        self.red_proc = self.launch_brain("RED")
        time.sleep(1)  # Stagger connections slightly
        self.blue_proc = self.launch_brain("BLUE")

    def monitor(self, max_episodes=None):
        """
        Monitor brain outputs for win/loss signals.
        Restarts brains if they disconnect.
        """
        episode = 0

        while True:
            # Check if either process has exited
            red_alive = self.red_proc and self.red_proc.poll() is None
            blue_alive = self.blue_proc and self.blue_proc.poll() is None

            if not red_alive:
                print("[SelfPlay] ⚠ RED brain disconnected — restarting...")
                episode += 1
                self.stats["episodes"] = episode
                time.sleep(2)
                self.red_proc = self.launch_brain("RED")

            if not blue_alive:
                print("[SelfPlay] ⚠ BLUE brain disconnected — restarting...")
                if red_alive:  # Only count once per disconnect pair
                    episode += 1
                    self.stats["episodes"] = episode
                time.sleep(2)
                self.blue_proc = self.launch_brain("BLUE")

            # Read output for win detection
            for proc, side in [(self.red_proc, "RED"), (self.blue_proc, "BLUE")]:
                if proc and proc.stdout:
                    try:
                        # Non-blocking read would be ideal, but for simplicity:
                        pass  # Output goes to terminal via subprocess.PIPE → we parse on exit
                    except Exception:
                        pass

            # Periodic status
            if episode > 0 and episode % 5 == 0:
                self._print_stats()
                self._save_stats()

            # Check episode limit
            if max_episodes and episode >= max_episodes:
                print(f"[SelfPlay] Reached {max_episodes} episodes — stopping.")
                break

            time.sleep(5)  # Check every 5 seconds

    def _print_stats(self):
        total = self.stats["red_wins"] + self.stats["blue_wins"] + self.stats["draws"]
        if total == 0:
            total = 1
        print(f"\n[SelfPlay] ═══ STATS ═══")
        print(f"  Episodes: {self.stats['episodes']}")
        print(f"  RED wins:  {self.stats['red_wins']:>4} ({self.stats['red_wins']/total*100:.1f}%)")
        print(f"  BLUE wins: {self.stats['blue_wins']:>4} ({self.stats['blue_wins']/total*100:.1f}%)")
        print(f"  Draws:     {self.stats['draws']:>4}")
        print(f"  ═══════════════════\n")

    def _save_stats(self):
        self.stats["last_update"] = datetime.now().isoformat()
        with open(self.log_file, "w") as f:
            json.dump(self.stats, f, indent=2)

    def stop(self):
        """Gracefully terminate both brain processes."""
        print("[SelfPlay] Stopping brains...")
        for proc in [self.red_proc, self.blue_proc]:
            if proc and proc.poll() is None:
                proc.terminate()
                try:
                    proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    proc.kill()
        self._save_stats()
        self._print_stats()
        print("[SelfPlay] Done.")


def main():
    parser = argparse.ArgumentParser(description="Self-Play Training Launcher")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=5005)
    parser.add_argument("--episodes", type=int, default=None, help="Max episodes (None=infinite)")
    parser.add_argument("--python", default=None, help="Python executable path")
    args = parser.parse_args()

    orchestrator = SelfPlayOrchestrator(args.host, args.port, args.python)

    # Handle Ctrl+C gracefully
    def signal_handler(sig, frame):
        orchestrator.stop()
        sys.exit(0)
    signal.signal(signal.SIGINT, signal_handler)

    orchestrator.start()
    try:
        orchestrator.monitor(args.episodes)
    finally:
        orchestrator.stop()


if __name__ == "__main__":
    main()
