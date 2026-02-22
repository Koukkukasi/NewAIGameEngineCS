#!/usr/bin/env python3
"""
Naval AI Brain — Controls a fleet's Admiral via the Engine TCP protocol.

Protocol:
  1. Connect to TCP port 5005
  2. Send "IDENTITY RED\n" (or BLUE) — handshake
  3. Receive EngineState JSON lines (10Hz) with ship positions/health/enemies
  4. Send AICommand JSON lines:
       { "moveInput": {"x": turn, "y": throttle}, "shoot": true/false }

Tactical AI:
  - ENGAGE:  Approach enemy fleet, maintain broadside distance
  - FIRE:    Shoot when within weapon range
  - EVADE:   Zig-zag when heavily damaged
  - RETREAT: Pull back when critically low
"""

import socket
import json
import math
import time
import sys
import argparse


# ─── Configuration ───────────────────────────────────────────
HOST = '127.0.0.1'
PORT = 5005

ENGAGE_DISTANCE   = 1500.0   # Ideal broadside distance (u)
WEAPON_RANGE      = 4000.0   # Max firing range (u)
RETREAT_THRESHOLD  = 20.0    # Health % to trigger retreat
PANIC_THRESHOLD    = 10.0    # Health % to go full evasive
CLOSE_RANGE        = 800.0   # Pull back if closer than this


# ─── Helpers ─────────────────────────────────────────────────
def vec3_dist(a, b):
    dx = a.get('X', a.get('x', 0)) - b.get('X', b.get('x', 0))
    dz = a.get('Z', a.get('z', 0)) - b.get('Z', b.get('z', 0))
    return math.sqrt(dx*dx + dz*dz)

def vec3_sub(a, b):
    return {
        'x': a.get('X', a.get('x', 0)) - b.get('X', b.get('x', 0)),
        'y': 0,
        'z': a.get('Z', a.get('z', 0)) - b.get('Z', b.get('z', 0)),
    }

def normalize2d(dx, dz):
    length = math.sqrt(dx*dx + dz*dz)
    if length < 0.0001:
        return 0.0, 0.0
    return dx / length, dz / length


# ─── Core ────────────────────────────────────────────────────
def connect(identity: str):
    """Connect and perform the IDENTITY handshake."""
    print(f"[NavalBrain] Connecting to {HOST}:{PORT} as {identity}...")
    while True:
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
            s.connect((HOST, PORT))
            # Handshake (CRITICAL — without this, engine assigns clientId 2+)
            s.sendall(f"IDENTITY {identity}\n".encode('utf-8'))
            print(f"[NavalBrain] Connected! Handshake sent: IDENTITY {identity}")
            return s
        except ConnectionRefusedError:
            print("[NavalBrain] Connection refused. Retrying in 2s...")
            time.sleep(2)


def run_brain(sock, identity: str):
    """Main observe-think-act loop."""
    f = sock.makefile('r', encoding='utf-8')
    frame = 0
    last_health = 100.0
    zig_timer = 0.0
    zig_dir = 1.0

    while True:
        try:
            line = f.readline()
            if not line:
                print("[NavalBrain] Engine disconnected.")
                break

            state = json.loads(line)
            player = state.get('player') or state.get('Player')
            enemies = state.get('enemies') or state.get('Enemies') or []

            if not player:
                continue

            my_pos = player.get('position') or player.get('Position') or {'X': 0, 'Y': 0, 'Z': 0}
            my_hp  = player.get('health') or player.get('Health') or 100.0
            max_hp = 100.0  # Default

            # ─── Default Command ───
            cmd = {
                "moveInput": {"x": 0.0, "y": 0.0},
                "lookDirection": {"x": 0.0, "y": 0.0, "z": 0.0},
                "shoot": False,
                "debugColor": {"x": 0.0, "y": 1.0, "z": 0.0}  # Green = idle
            }

            # ─── Find Nearest Alive Enemy ───
            nearest = None
            nearest_dist = 999999.0
            enemy_center = {'X': 0, 'Y': 0, 'Z': 0}
            alive_count = 0

            for e in enemies:
                alive = e.get('isAlive') or e.get('IsAlive')
                if not alive:
                    continue
                epos = e.get('position') or e.get('Position') or {'X': 0, 'Y': 0, 'Z': 0}
                dist = vec3_dist(my_pos, epos)
                alive_count += 1
                enemy_center['X'] += epos.get('X', epos.get('x', 0))
                enemy_center['Z'] += epos.get('Z', epos.get('z', 0))
                if dist < nearest_dist:
                    nearest_dist = dist
                    nearest = e

            if alive_count > 0:
                enemy_center['X'] /= alive_count
                enemy_center['Z'] /= alive_count

            # ─── THINK ───
            hp_ratio = my_hp / max_hp if max_hp > 0 else 1.0
            damage_taken = last_health - my_hp
            last_health = my_hp

            if nearest and alive_count > 0:
                epos = nearest.get('position') or nearest.get('Position')
                diff = vec3_sub(epos, my_pos)
                nx, nz = normalize2d(diff['x'], diff['z'])

                # ── RETREAT MODE (critically low) ──
                if hp_ratio < RETREAT_THRESHOLD / 100.0:
                    # Run away from the enemy
                    cmd['moveInput'] = {"x": 0.0, "y": -1.0}  # Full reverse
                    cmd['shoot'] = nearest_dist < WEAPON_RANGE  # Still shoot while retreating
                    cmd['debugColor'] = {"x": 0.2, "y": 0.2, "z": 1.0}  # Blue = retreat
                    if frame % 60 == 0:
                        print(f"[NavalBrain] RETREAT! HP: {my_hp:.0f} | Dist: {nearest_dist:.0f}")

                # ── EVASIVE MODE (taking fire) ──
                elif damage_taken > 5.0 or hp_ratio < 0.5:
                    # Zig-zag pattern
                    zig_timer += 0.1
                    if zig_timer > 2.0:
                        zig_dir *= -1
                        zig_timer = 0.0

                    throttle = 0.8 if nearest_dist > CLOSE_RANGE else -0.5
                    turn = zig_dir * 0.7

                    cmd['moveInput'] = {"x": turn, "y": throttle}
                    cmd['shoot'] = nearest_dist < WEAPON_RANGE
                    cmd['debugColor'] = {"x": 1.0, "y": 1.0, "z": 0.0}  # Yellow = evasive
                    if frame % 60 == 0:
                        print(f"[NavalBrain] EVASIVE! HP: {my_hp:.0f} | Dist: {nearest_dist:.0f}")

                # ── BROADSIDE ENGAGEMENT ──
                elif nearest_dist > ENGAGE_DISTANCE * 1.5:
                    # Too far — full speed ahead toward enemy
                    # Turn toward the enemy (use X component of normalized direction)
                    cmd['moveInput'] = {"x": nx * 0.3, "y": 1.0}  # Approach
                    cmd['shoot'] = False
                    cmd['debugColor'] = {"x": 0.0, "y": 1.0, "z": 0.0}  # Green = approach
                    if frame % 120 == 0:
                        print(f"[NavalBrain] APPROACH | Dist: {nearest_dist:.0f}")

                elif nearest_dist < CLOSE_RANGE:
                    # Too close — reverse while firing
                    cmd['moveInput'] = {"x": -nx * 0.3, "y": -0.5}
                    cmd['shoot'] = True
                    cmd['debugColor'] = {"x": 1.0, "y": 0.5, "z": 0.0}  # Orange = too close
                    if frame % 60 == 0:
                        print(f"[NavalBrain] TOO CLOSE! Dist: {nearest_dist:.0f}")

                else:
                    # ── IDEAL BROADSIDE RANGE ──
                    # Orbit perpendicular to the enemy (broadside!)
                    # Perpendicular = (-nz, nx)
                    perp_x = -nz
                    perp_z = nx

                    # Slight correction toward ideal distance
                    dist_error = (nearest_dist - ENGAGE_DISTANCE) / ENGAGE_DISTANCE
                    approach_factor = max(-0.3, min(0.3, dist_error))

                    cmd['moveInput'] = {
                        "x": perp_x * 0.5 + nx * approach_factor,
                        "y": 0.6 + approach_factor  # Maintain moderate speed
                    }
                    cmd['shoot'] = True  # FIRE BROADSIDE! 💥
                    cmd['lookDirection'] = epos
                    cmd['debugColor'] = {"x": 1.0, "y": 0.0, "z": 0.0}  # Red = combat

                    if frame % 60 == 0:
                        print(f"[NavalBrain] BROADSIDE! Dist: {nearest_dist:.0f} | Targets: {alive_count}")

            # ─── ACT ───
            msg = json.dumps(cmd) + "\n"
            sock.sendall(msg.encode('utf-8'))
            frame += 1

        except json.JSONDecodeError as e:
            print(f"[NavalBrain] JSON decode error: {e}")
        except (BrokenPipeError, ConnectionResetError):
            print("[NavalBrain] Connection lost.")
            break
        except Exception as e:
            print(f"[NavalBrain] Error: {e}")
            break


# ─── Entry Point ─────────────────────────────────────────────
if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Naval AI Brain Client")
    parser.add_argument("--side", default="RED", choices=["RED", "BLUE"],
                       help="Which fleet to control (RED=Client 0, BLUE=Client 1)")
    parser.add_argument("--host", default=HOST)
    parser.add_argument("--port", type=int, default=PORT)
    args = parser.parse_args()

    HOST = args.host
    PORT = args.port

    print(f"╔═══════════════════════════════════════╗")
    print(f"║   NAVAL AI BRAIN — Fleet {args.side:<5}       ║")
    print(f"║   Target: {HOST}:{PORT:<18}  ║")
    print(f"╚═══════════════════════════════════════╝")

    s = connect(args.side)
    try:
        run_brain(s, args.side)
    finally:
        s.close()
        print("[NavalBrain] Disconnected.")
