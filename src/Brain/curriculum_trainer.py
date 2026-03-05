#!/usr/bin/env python3
"""
Curriculum Trainer — Progressive difficulty training for naval AI brain.

Automatically escalates battle complexity as the brain improves:
  Stage 0: 2v2 Battleships only (simplest)
  Stage 1: 4v4 Battleships + Destroyers
  Stage 2: 6v6 + Cruisers
  Stage 3: 8v8 All surface ships
  Stage 4: Full fleet with Carriers + Submarines

Usage:
  python curriculum_trainer.py
  python curriculum_trainer.py --start-stage 2 --action-mode macro
  python curriculum_trainer.py --episodes 50 --side RED
"""

import subprocess
import sys
import os
import time
import json
import argparse
import signal
from datetime import datetime

BRAIN_SCRIPT = os.path.join(os.path.dirname(__file__), "naval_dqn_brain.py")

# ═══ CURRICULUM STAGES ═══
STAGES = [
    {"name": "2v2 BB",          "ships": 2, "types": "BB",           "threshold": 0.70},
    {"name": "4v4 BB+DD",       "ships": 4, "types": "BB,DD",       "threshold": 0.65},
    {"name": "6v6 BB+DD+CA",    "ships": 6, "types": "BB,DD,CA",    "threshold": 0.60},
    {"name": "8v8 All Surface", "ships": 8, "types": "BB,DD,CA,TB", "threshold": 0.55},
    {"name": "Full Fleet",      "ships": 12,"types": "ALL",          "threshold": 1.00},
]

WINDOW = 20  # Win rate computed over this many games


class CurriculumTrainer:
    """Manages progressive difficulty training for a single brain."""

    def __init__(self, side, action_mode, host, port, start_stage=0, python_cmd=None):
        self.side = side
        self.action_mode = action_mode
        self.host = host
        self.port = port
        self.python = python_cmd or sys.executable
        self.stage = start_stage
        self.history = []  # List of bool (win/loss)
        self.total_episodes = 0
        self.brain_proc = None
        self.log_file = f"curriculum_{side.lower()}_log.json"

        # Load existing log if available
        if os.path.exists(self.log_file):
            try:
                with open(self.log_file) as f:
                    data = json.load(f)
                    self.stage = data.get("stage", start_stage)
                    self.total_episodes = data.get("total_episodes", 0)
                    self.history = data.get("history", [])[-WINDOW:]
                    print(f"[Curriculum] Resuming from stage {self.stage}: {STAGES[self.stage]['name']}")
            except Exception:
                pass

    def launch_brain(self):
        """Launch the brain training process."""
        cmd = [
            self.python, BRAIN_SCRIPT,
            "--side", self.side,
            "--mode", "train",
            "--action-mode", self.action_mode,
            "--host", self.host,
            "--port", str(self.port),
        ]
        print(f"[Curriculum] 🚀 Launching {self.side} brain (Stage {self.stage}: {STAGES[self.stage]['name']})")
        self.brain_proc = subprocess.Popen(
            cmd,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            bufsize=1,
        )
        return self.brain_proc

    def record_result(self, won):
        """Record a battle result and check for stage advancement."""
        self.history.append(won)
        self.total_episodes += 1

        # Keep window size
        if len(self.history) > WINDOW:
            self.history = self.history[-WINDOW:]

        wins = sum(1 for w in self.history if w)
        win_rate = wins / len(self.history) if self.history else 0

        stage_info = STAGES[self.stage]
        print(f"[Curriculum] {'🏆 WIN' if won else '💀 LOSS'} | "
              f"Stage {self.stage}: {stage_info['name']} | "
              f"Win rate: {win_rate:.0%} ({wins}/{len(self.history)}) | "
              f"Threshold: {stage_info['threshold']:.0%}")

        # Check advancement
        if (len(self.history) >= WINDOW and
            win_rate >= stage_info["threshold"] and
            self.stage < len(STAGES) - 1):

            self.stage += 1
            self.history.clear()
            print(f"\n[Curriculum] 🌟 ADVANCED to Stage {self.stage}: {STAGES[self.stage]['name']}!")
            print(f"[Curriculum] Fleet size: {STAGES[self.stage]['ships']}v{STAGES[self.stage]['ships']}")
            print(f"[Curriculum] Ship types: {STAGES[self.stage]['types']}\n")
            return True  # Stage changed

        return False  # Same stage

    def get_win_rate(self):
        """Get current win rate."""
        if not self.history:
            return 0.0
        return sum(1 for w in self.history if w) / len(self.history)

    def save_log(self):
        """Save curriculum progress to JSON."""
        data = {
            "side": self.side,
            "stage": self.stage,
            "stage_name": STAGES[self.stage]["name"],
            "total_episodes": self.total_episodes,
            "win_rate": self.get_win_rate(),
            "history": self.history[-WINDOW:],
            "last_update": datetime.now().isoformat(),
        }
        with open(self.log_file, "w") as f:
            json.dump(data, f, indent=2)

    def print_status(self):
        """Print current training status."""
        stage = STAGES[self.stage]
        wr = self.get_win_rate()
        bar_len = 20
        filled = int(bar_len * wr)
        bar = "█" * filled + "░" * (bar_len - filled)
        threshold_pos = int(bar_len * stage["threshold"])

        print(f"\n╔═══ CURRICULUM STATUS ═══╗")
        print(f"║ Fleet: {self.side:<5} | Episodes: {self.total_episodes}")
        print(f"║ Stage {self.stage}: {stage['name']:<16}")
        print(f"║ Ships: {stage['ships']}v{stage['ships']} | Types: {stage['types']}")
        print(f"║ Win Rate: [{bar}] {wr:.0%}")
        print(f"║ Threshold: {stage['threshold']:.0%} ({WINDOW} game window)")
        print(f"╚═════════════════════════╝\n")

    def run(self, max_episodes=None):
        """Main training loop — monitors brain output for win/loss signals."""
        self.launch_brain()
        last_status = time.time()

        try:
            while True:
                # Check if brain is still running
                if self.brain_proc.poll() is not None:
                    print("[Curriculum] Brain process exited — restarting...")
                    self.total_episodes += 1
                    time.sleep(2)
                    self.launch_brain()

                # Periodic status + save
                if time.time() - last_status > 30:
                    self.print_status()
                    self.save_log()
                    last_status = time.time()

                # Check episode limit
                if max_episodes and self.total_episodes >= max_episodes:
                    print(f"[Curriculum] Reached {max_episodes} episodes.")
                    break

                time.sleep(5)

        except KeyboardInterrupt:
            print("[Curriculum] Interrupted.")
        finally:
            if self.brain_proc and self.brain_proc.poll() is None:
                self.brain_proc.terminate()
                try:
                    self.brain_proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    self.brain_proc.kill()
            self.save_log()
            self.print_status()
            print("[Curriculum] Done.")

    def stop(self):
        if self.brain_proc and self.brain_proc.poll() is None:
            self.brain_proc.terminate()


def main():
    parser = argparse.ArgumentParser(description="Curriculum Training for Naval AI Brain")
    parser.add_argument("--side", default="RED", choices=["RED", "BLUE"])
    parser.add_argument("--action-mode", default="macro", choices=["raw", "macro"])
    parser.add_argument("--start-stage", type=int, default=0, choices=range(5))
    parser.add_argument("--episodes", type=int, default=None)
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=5005)
    parser.add_argument("--python", default=None)
    args = parser.parse_args()

    print("╔═══════════════════════════════════════════════╗")
    print("║      CURRICULUM TRAINER — Naval AI Brain       ║")
    print(f"║   Fleet: {args.side:<5} | Mode: {args.action_mode:<5}              ║")
    print(f"║   Starting Stage: {args.start_stage} ({STAGES[args.start_stage]['name']:<16}) ║")
    print("╚═══════════════════════════════════════════════╝")

    trainer = CurriculumTrainer(
        args.side, args.action_mode,
        args.host, args.port,
        args.start_stage, args.python
    )

    def signal_handler(sig, frame):
        trainer.stop()
        trainer.save_log()
        sys.exit(0)
    signal.signal(signal.SIGINT, signal_handler)

    trainer.run(args.episodes)


if __name__ == "__main__":
    main()
