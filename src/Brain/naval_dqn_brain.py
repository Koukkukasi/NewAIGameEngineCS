#!/usr/bin/env python3
"""
Naval DQN Brain — Unified RL + Heuristic brain for maritime combat.

Combines DQN learning (dqn_brain.py) with rule-based tactics (naval_brain.py)
into a single hybrid agent.

Architecture:
  - State Vector: 36D normalized observation from EngineState
  - Action Space: 18 raw (9 movement × 2 fire) OR 7 macro (admiral-level)
  - Hybrid Mode: DQN selects action, heuristic fallback when confidence < threshold
  - Action Masking: Engine-provided mask prevents illegal actions
  - Training: Experience replay with periodic checkpoint saves

Usage:
  python naval_dqn_brain.py --side RED --mode train
  python naval_dqn_brain.py --side RED --mode train --action-mode macro
  python naval_dqn_brain.py --side BLUE --mode eval
"""

import socket
import json
import math
import time
import sys
import argparse
import os
import random
from collections import deque

# ─── Optional: PyTorch (graceful fallback to heuristic-only) ───
try:
    import torch
    import torch.nn as nn
    import torch.optim as optim
    import numpy as np
    HAS_TORCH = True
except ImportError:
    HAS_TORCH = False
    print("[NavalDQN] ⚠ PyTorch not found — running heuristic-only mode")

# ─── Configuration ───
HOST = '127.0.0.1'
PORT = 5005

# Action space: 9 movement × 2 fire = 18 discrete actions
MOVEMENT_ACTIONS = [
    {"x":  0.0, "y":  1.0},   # 0: Full Ahead
    {"x":  0.0, "y":  0.5},   # 1: Half Ahead
    {"x":  0.0, "y":  0.0},   # 2: Stop
    {"x":  0.0, "y": -0.5},   # 3: Reverse
    {"x": -1.0, "y":  0.6},   # 4: Hard Port
    {"x": -0.4, "y":  0.6},   # 5: Port
    {"x":  0.0, "y":  0.6},   # 6: Neutral (moving)
    {"x":  0.4, "y":  0.6},   # 7: Starboard
    {"x":  1.0, "y":  0.6},   # 8: Hard Starboard
]
NUM_MOVEMENT = len(MOVEMENT_ACTIONS)
NUM_FIRE = 2  # 0=Hold, 1=Fire
NUM_RAW_ACTIONS = NUM_MOVEMENT * NUM_FIRE  # 18
NUM_MACRO_ACTIONS = 7  # Admiral-level strategic actions
STATE_DIM = 36  # Extended from 32

# Macro-action definitions (admiral-level)
MACRO_ACTIONS = [
    "Advance",          # 0: Full fleet push
    "HoldPosition",     # 1: Maintain formation
    "Retreat",          # 2: Fall back
    "Flank",            # 3: Fast ships outflank
    "EscortCarrier",    # 4: Rally to protect CV
    "AggressivePush",   # 5: Close range + fire all
    "DefensiveCircle",  # 6: Tighten formation
]

# Heuristic parameters (from naval_brain.py)
ENGAGE_DISTANCE = 1500.0
WEAPON_RANGE = 4000.0
CLOSE_RANGE = 800.0

# Training hyperparameters
LEARNING_RATE = 0.001
GAMMA = 0.99
EPSILON_START = 1.0
EPSILON_MIN = 0.05
EPSILON_DECAY = 0.9995
BATCH_SIZE = 64
MEMORY_SIZE = 50000
TARGET_UPDATE = 100  # Steps between target network sync
SAVE_INTERVAL = 1000  # Save checkpoint every N ticks
HYBRID_THRESHOLD = 0.3  # DQN confidence threshold for heuristic fallback


# ═══════════════════════════════════════════════════════════
#   🧠 DQN NETWORK
# ═══════════════════════════════════════════════════════════

if HAS_TORCH:
    class DQN(nn.Module):
        """Deep Q-Network for naval tactical decisions."""
        def __init__(self, input_dim=STATE_DIM, output_dim=NUM_RAW_ACTIONS):
            super().__init__()
            self.net = nn.Sequential(
                nn.Linear(input_dim, 256),
                nn.ReLU(),
                nn.Linear(256, 256),
                nn.ReLU(),
                nn.Linear(256, 128),
                nn.ReLU(),
                nn.Linear(128, output_dim)
            )

        def forward(self, x):
            return self.net(x)


# ═══════════════════════════════════════════════════════════
#   📊 STATE VECTOR BUILDER
# ═══════════════════════════════════════════════════════════

def build_state_vector(state):
    """
    Convert EngineState JSON → 32D normalized float vector.
    
    Layout:
      [0-2]   Own position (x, y, z) normalized to [-1, 1] over 200k map
      [3]     Own HP ratio (0-1)
      [4]     Bearing to nearest enemy (normalized -1 to 1)
      [5]     Distance to nearest enemy (0-1, clamped at 10km)
      [6]     Weapon cooldown (0-1, clamped at 5s)
      [7]     Allies alive (0-1, normalized over 20)
      [8]     Enemies alive (0-1, normalized over 20)
      [9-12]  Nearest enemy: dx, dz, hp_ratio, dist (normalized)
      [13-16] 2nd nearest enemy: dx, dz, hp_ratio, dist
      [17-20] 3rd nearest enemy: dx, dz, hp_ratio, dist
      [21-24] 4th nearest enemy: dx, dz, hp_ratio, dist
      [25-28] Nearest ally: dx, dz, hp_ratio, dist
      [29-31] Fleet stats: damage_dealt, damage_taken, ships_sunk (normalized)
    """
    vec = [0.0] * STATE_DIM
    MAP_SIZE = 200000.0
    MAX_DIST = 10000.0

    me = state.get("player") or state.get("Player")
    if not me:
        return vec

    my_pos = me.get("position") or me.get("Position") or {"X": 0, "Y": 0, "Z": 0}
    mx = _gf(my_pos, "X") / MAP_SIZE * 2 - 1
    my = _gf(my_pos, "Y") / 1000.0
    mz = _gf(my_pos, "Z") / MAP_SIZE * 2 - 1
    my_hp = _gf(me, "Health", "health") / max(_gf(me, "Health", "health"), 1.0)

    vec[0] = clamp(mx)
    vec[1] = clamp(my)
    vec[2] = clamp(mz)
    vec[3] = clamp(my_hp)

    # Bearing & distance from enriched state
    vec[4] = clamp(_gf(state, "BearingToNearest", "bearingToNearest") / math.pi)
    vec[5] = clamp(_gf(state, "DistanceToNearest", "distanceToNearest") / MAX_DIST)
    vec[6] = clamp(_gf(state, "WeaponCooldown", "weaponCooldown") / 5.0)
    vec[7] = clamp(_gf(state, "AlliesAlive", "alliesAlive") / 20.0)
    vec[8] = clamp(_gf(state, "EnemiesAlive", "enemiesAlive") / 20.0)

    # Sort enemies by distance
    enemies = state.get("enemies") or state.get("Enemies") or []
    enemy_list = []
    for e in enemies:
        alive = e.get("isAlive") or e.get("IsAlive")
        if not alive:
            continue
        ep = e.get("position") or e.get("Position") or {"X": 0, "Y": 0, "Z": 0}
        ex, ez = _gf(ep, "X"), _gf(ep, "Z")
        dist = math.sqrt((ex - _gf(my_pos, "X"))**2 + (ez - _gf(my_pos, "Z"))**2)
        hp = _gf(e, "Health", "health")
        enemy_list.append((dist, ex, ez, hp))
    enemy_list.sort(key=lambda x: x[0])

    # Fill 4 nearest enemies
    for i in range(min(4, len(enemy_list))):
        dist, ex, ez, hp = enemy_list[i]
        base = 9 + i * 4
        vec[base] = clamp((ex - _gf(my_pos, "X")) / MAX_DIST)
        vec[base + 1] = clamp((ez - _gf(my_pos, "Z")) / MAX_DIST)
        vec[base + 2] = clamp(hp / 6000.0)  # Normalize over BB max HP
        vec[base + 3] = clamp(dist / MAX_DIST)

    # Nearest ally
    allies = state.get("allies") or state.get("Allies") or []
    if allies:
        best_ally = None
        best_dist = float("inf")
        for a in allies:
            ap = a.get("position") or a.get("Position") or {"X": 0, "Y": 0, "Z": 0}
            d = math.sqrt((_gf(ap, "X") - _gf(my_pos, "X"))**2 + (_gf(ap, "Z") - _gf(my_pos, "Z"))**2)
            if d < best_dist:
                best_dist = d
                best_ally = a
        if best_ally:
            ap = best_ally.get("position") or best_ally.get("Position") or {"X": 0, "Y": 0, "Z": 0}
            vec[25] = clamp((_gf(ap, "X") - _gf(my_pos, "X")) / MAX_DIST)
            vec[26] = clamp((_gf(ap, "Z") - _gf(my_pos, "Z")) / MAX_DIST)
            vec[27] = clamp(_gf(best_ally, "Health", "health") / 6000.0)
            vec[28] = clamp(best_dist / MAX_DIST)

    # Fleet stats
    vec[29] = clamp(_gf(state, "DamageDealtThisFrame", "damageDealtThisFrame") / 500.0)
    vec[30] = clamp(_gf(state, "DamageTakenThisFrame", "damageTakenThisFrame") / 500.0)
    vec[31] = clamp(_gf(state, "ShipsSunkThisFrame", "shipsSunkThisFrame") / 3.0)

    # Extended state (36D) — curriculum + weapon status
    vec[32] = clamp(_gf(state, "CurriculumStage", "curriculumStage") / 4.0)  # Normalized over 5 stages
    vec[33] = 1.0 if state.get("hasAmmo", state.get("HasAmmo", True)) else 0.0
    vec[34] = 1.0 if state.get("weaponReady", state.get("WeaponReady", False)) else 0.0
    vec[35] = 0.0  # Current macro-action (filled by caller if needed)

    return vec


# ═══════════════════════════════════════════════════════════
#   🎯 HEURISTIC FALLBACK (from naval_brain.py — Step 5)
# ═══════════════════════════════════════════════════════════

def heuristic_action(state):
    """Rule-based broadside tactics as fallback when DQN confidence is low."""
    me = state.get("player") or state.get("Player")
    if not me:
        return 0  # Full Ahead, Hold Fire

    my_pos = me.get("position") or me.get("Position") or {"X": 0, "Y": 0, "Z": 0}
    my_hp = _gf(me, "Health", "health")
    max_hp = my_hp if my_hp > 0 else 100.0

    enemies = state.get("enemies") or state.get("Enemies") or []
    nearest_dist = float("inf")
    nearest_pos = None

    for e in enemies:
        alive = e.get("isAlive") or e.get("IsAlive")
        if not alive:
            continue
        ep = e.get("position") or e.get("Position") or {"X": 0, "Y": 0, "Z": 0}
        dist = math.sqrt((_gf(ep, "X") - _gf(my_pos, "X"))**2 + (_gf(ep, "Z") - _gf(my_pos, "Z"))**2)
        if dist < nearest_dist:
            nearest_dist = dist
            nearest_pos = ep

    if nearest_pos is None:
        return 0  # Full Ahead

    hp_ratio = my_hp / max_hp

    # RETREAT if critical
    if hp_ratio < 0.2:
        return 3 + NUM_MOVEMENT  # Reverse + Fire (if in range)

    # TOO CLOSE — reverse while firing
    if nearest_dist < CLOSE_RANGE:
        return 3 + NUM_MOVEMENT  # Reverse + Fire

    # APPROACH if too far
    if nearest_dist > ENGAGE_DISTANCE * 1.5:
        return 0  # Full Ahead, Hold Fire

    # BROADSIDE — orbit perpendicular
    fire = 1 if nearest_dist < WEAPON_RANGE else 0
    return 7 + fire * NUM_MOVEMENT  # Starboard + Fire/Hold


def heuristic_macro_action(state):
    """Rule-based macro-action selection for admiral-level control."""
    me = state.get("player") or state.get("Player")
    if not me:
        return 0  # Advance

    my_hp = _gf(me, "Health", "health")
    max_hp = my_hp if my_hp > 0 else 100.0
    hp_ratio = my_hp / max_hp
    enemies_alive = _gf(state, "EnemiesAlive", "enemiesAlive")
    allies_alive = _gf(state, "AlliesAlive", "alliesAlive")
    dist = _gf(state, "DistanceToNearest", "distanceToNearest")

    # Critical HP → Retreat
    if hp_ratio < 0.2:
        return 2  # Retreat

    # Outnumbered → Defensive
    if enemies_alive > allies_alive * 1.5:
        return 6  # DefensiveCircle

    # Advantage → Aggressive push
    if allies_alive > enemies_alive * 1.3 and dist < 3000:
        return 5  # AggressivePush

    # Far from enemy → Advance
    if dist > 3000 or dist == 0:
        return 0  # Advance

    # In range → Hold and fire
    return 1  # HoldPosition


# ═══════════════════════════════════════════════════════════
#   🧠 AGENT — DQN + Hybrid Logic
# ═══════════════════════════════════════════════════════════

class NavalAgent:
    """Hybrid DQN + Heuristic agent for naval combat."""

    def __init__(self, side, mode="train", action_mode="raw"):
        self.side = side
        self.mode = mode
        self.action_mode = action_mode
        self.num_actions = NUM_MACRO_ACTIONS if action_mode == "macro" else NUM_RAW_ACTIONS
        self.device = "cpu"
        self.epsilon = EPSILON_START if mode == "train" else 0.05
        self.step_count = 0
        self.brain_file = f"brain_{side.lower()}_{action_mode}.pth"

        if HAS_TORCH:
            self.device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
            self.policy_net = DQN(output_dim=self.num_actions).to(self.device)
            self.target_net = DQN(output_dim=self.num_actions).to(self.device)
            self.optimizer = optim.Adam(self.policy_net.parameters(), lr=LEARNING_RATE)
            self.memory = deque(maxlen=MEMORY_SIZE)

            # Load existing weights
            if os.path.exists(self.brain_file):
                try:
                    self.policy_net.load_state_dict(torch.load(self.brain_file, map_location=self.device))
                    self.target_net.load_state_dict(self.policy_net.state_dict())
                    self.epsilon = 0.3 if mode == "train" else 0.05
                    print(f"[NavalDQN] ✅ Loaded '{self.brain_file}'")
                except Exception as e:
                    print(f"[NavalDQN] ⚠ Failed to load weights: {e}")

            self.target_net.load_state_dict(self.policy_net.state_dict())
            self.target_net.eval()

    def select_action(self, state_vec, raw_state):
        """Select action using ε-greedy DQN with action masking and heuristic fallback."""

        # Parse action mask from engine state
        action_mask = raw_state.get("actionMask") or raw_state.get("ActionMask")

        # Determine valid actions from mask
        if action_mask and len(action_mask) > 0:
            if self.action_mode == "macro":
                # Macro mask is indices 18-24 in the full 25-entry mask
                macro_mask = action_mask[18:25] if len(action_mask) >= 25 else [True] * self.num_actions
                valid_actions = [i for i in range(self.num_actions) if i < len(macro_mask) and macro_mask[i]]
            else:
                valid_actions = [i for i in range(self.num_actions) if i < len(action_mask) and action_mask[i]]
        else:
            valid_actions = list(range(self.num_actions))

        if not valid_actions:
            valid_actions = list(range(self.num_actions))  # Fallback: all actions valid

        # Exploration: random or heuristic
        if random.random() < self.epsilon:
            if random.random() < 0.5:
                if self.action_mode == "macro":
                    h = heuristic_macro_action(raw_state)
                    return h if h in valid_actions else random.choice(valid_actions)
                else:
                    h = heuristic_action(raw_state)
                    return h if h in valid_actions else random.choice(valid_actions)
            return random.choice(valid_actions)

        if not HAS_TORCH:
            if self.action_mode == "macro":
                h = heuristic_macro_action(raw_state)
                return h if h in valid_actions else random.choice(valid_actions)
            h = heuristic_action(raw_state)
            return h if h in valid_actions else random.choice(valid_actions)

        # Exploitation: DQN with action masking
        with torch.no_grad():
            state_t = torch.tensor([state_vec], dtype=torch.float32, device=self.device)
            q_values = self.policy_net(state_t).clone()

            # 🎭 ACTION MASKING: set masked Q-values to -∞
            for i in range(self.num_actions):
                if i not in valid_actions:
                    q_values[0][i] = -1e9

            q_range = q_values.max().item() - q_values.min().item()
            if q_range < HYBRID_THRESHOLD:
                if self.action_mode == "macro":
                    h = heuristic_macro_action(raw_state)
                    return h if h in valid_actions else random.choice(valid_actions)
                h = heuristic_action(raw_state)
                return h if h in valid_actions else random.choice(valid_actions)

            return q_values.argmax().item()

    def remember(self, state, action, reward, next_state, done):
        """Store transition in replay buffer."""
        if HAS_TORCH:
            self.memory.append((state, action, reward, next_state, done))

    def replay(self):
        """Train on a batch from replay buffer."""
        if not HAS_TORCH or len(self.memory) < BATCH_SIZE:
            return

        batch = random.sample(self.memory, BATCH_SIZE)
        states, actions, rewards, next_states, dones = zip(*batch)

        states = torch.tensor(np.array(states), dtype=torch.float32, device=self.device)
        actions = torch.tensor(actions, dtype=torch.long, device=self.device).unsqueeze(1)
        rewards = torch.tensor(rewards, dtype=torch.float32, device=self.device).unsqueeze(1)
        next_states = torch.tensor(np.array(next_states), dtype=torch.float32, device=self.device)
        dones = torch.tensor(dones, dtype=torch.float32, device=self.device).unsqueeze(1)

        # Current Q-values
        curr_q = self.policy_net(states).gather(1, actions)

        # Target Q-values (Double DQN)
        with torch.no_grad():
            next_actions = self.policy_net(next_states).argmax(1, keepdim=True)
            next_q = self.target_net(next_states).gather(1, next_actions)
            expected_q = rewards + (GAMMA * next_q * (1 - dones))

        loss = nn.functional.smooth_l1_loss(curr_q, expected_q)
        self.optimizer.zero_grad()
        loss.backward()
        torch.nn.utils.clip_grad_norm_(self.policy_net.parameters(), 1.0)
        self.optimizer.step()

        # Decay epsilon
        if self.epsilon > EPSILON_MIN:
            self.epsilon *= EPSILON_DECAY

        # Sync target network
        self.step_count += 1
        if self.step_count % TARGET_UPDATE == 0:
            self.target_net.load_state_dict(self.policy_net.state_dict())

    def save(self, suffix=""):
        """Save model weights."""
        if HAS_TORCH:
            fname = self.brain_file if not suffix else f"brain_{self.side.lower()}{suffix}.pth"
            torch.save(self.policy_net.state_dict(), fname)
            print(f"[NavalDQN] 💾 Saved '{fname}' (ε={self.epsilon:.4f})")


# ═══════════════════════════════════════════════════════════
#   🔌 TCP CONNECTION
# ═══════════════════════════════════════════════════════════

def connect(host, port, identity):
    """Connect to engine TCP and send IDENTITY handshake."""
    print(f"[NavalDQN] Connecting to {host}:{port} as {identity}...")
    while True:
        try:
            s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
            s.connect((host, port))
            s.sendall(f"IDENTITY {identity}\n".encode("utf-8"))
            print(f"[NavalDQN] ✅ Connected! Handshake: IDENTITY {identity}")
            return s
        except ConnectionRefusedError:
            print("[NavalDQN] Connection refused. Retrying in 2s...")
            time.sleep(2)


def action_to_command(action_idx, action_mode="raw"):
    """Convert discrete action index → AICommand JSON."""
    if action_mode == "macro":
        return macro_action_to_command(action_idx)

    move_idx = action_idx % NUM_MOVEMENT
    fire_idx = action_idx // NUM_MOVEMENT

    move = MOVEMENT_ACTIONS[move_idx]
    return {
        "moveInput": {"x": move["x"], "y": move["y"]},
        "lookDirection": {"x": 0, "y": 0, "z": 0},
        "shoot": bool(fire_idx),
        "fleetMacroAction": -1,  # Raw mode: no macro
        "debugColor": {
            "x": 0.8 if fire_idx else 0.2,
            "y": 0.2,
            "z": 0.8 if not fire_idx else 0.2
        }
    }


def macro_action_to_command(macro_idx):
    """Convert macro-action index → AICommand JSON with FleetMacroAction."""
    return {
        "moveInput": {"x": 0, "y": 0},
        "lookDirection": {"x": 0, "y": 0, "z": 0},
        "shoot": False,
        "fleetMacroAction": macro_idx,
        "debugColor": {
            "x": 0.0,
            "y": 0.9,  # Green = macro mode
            "z": macro_idx / 6.0  # Shade indicates which macro
        }
    }


# ═══════════════════════════════════════════════════════════
#   🏁 MAIN LOOP
# ═══════════════════════════════════════════════════════════

def run(args):
    sock = connect(args.host, args.port, args.side)
    f = sock.makefile("r", encoding="utf-8")
    agent = NavalAgent(args.side, args.mode, args.action_mode)

    prev_state_vec = None
    prev_action = None
    tick = 0

    print(f"[NavalDQN] 🧠 Brain active | Mode: {args.mode} | Torch: {HAS_TORCH}")

    try:
        while True:
            line = f.readline()
            if not line:
                print("[NavalDQN] Engine disconnected.")
                break

            try:
                state = json.loads(line)
            except json.JSONDecodeError:
                continue

            # Build state vector
            state_vec = build_state_vector(state)

            # Get reward from engine
            reward = _gf(state, "LastReward", "lastReward")

            # Store transition (if we have a previous state)
            if prev_state_vec is not None and args.mode == "train":
                done = (_gf(state, "EnemiesAlive", "enemiesAlive") <= 0 or
                        _gf(state, "AlliesAlive", "alliesAlive") <= 0)
                agent.remember(prev_state_vec, prev_action, reward, state_vec, done)
                agent.replay()

            # Select action
            action = agent.select_action(state_vec, state)
            cmd = action_to_command(action, args.action_mode)

            # Send command
            sock.sendall((json.dumps(cmd) + "\n").encode("utf-8"))

            # Track for next transition
            prev_state_vec = state_vec
            prev_action = action
            tick += 1

            # Periodic logging
            if tick % 100 == 0:
                hp = 0
                me = state.get("player") or state.get("Player")
                if me:
                    hp = _gf(me, "Health", "health")
                print(f"[NavalDQN] Tick {tick:>6} | ε={agent.epsilon:.4f} | HP={hp:.0f} | "
                      f"Reward={reward:+.2f} | Enemies={_gf(state, 'EnemiesAlive', 'enemiesAlive'):.0f}")

            # Periodic save
            if args.mode == "train" and tick % SAVE_INTERVAL == 0:
                agent.save(f"_epoch_{tick // SAVE_INTERVAL}")
                agent.save()  # Also save as latest

    except (BrokenPipeError, ConnectionResetError):
        print("[NavalDQN] Connection lost.")
    except KeyboardInterrupt:
        print("[NavalDQN] Interrupted.")
    finally:
        if args.mode == "train":
            agent.save()
        sock.close()
        print("[NavalDQN] Disconnected.")


# ═══════════════════════════════════════════════════════════
#   🔧 HELPERS
# ═══════════════════════════════════════════════════════════

def _gf(obj, *keys):
    """Get float from dict, trying multiple key variants (PascalCase, camelCase)."""
    for k in keys:
        v = obj.get(k)
        if v is not None:
            return float(v) if not isinstance(v, dict) else 0.0
    # Try lowercase version of first key
    if keys:
        v = obj.get(keys[0][0].lower() + keys[0][1:])
        if v is not None:
            return float(v) if not isinstance(v, dict) else 0.0
    return 0.0

def clamp(v, lo=-1.0, hi=1.0):
    return max(lo, min(hi, v))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Naval DQN Brain — Hybrid RL+Heuristic Agent")
    parser.add_argument("--side", default="RED", choices=["RED", "BLUE"])
    parser.add_argument("--mode", default="train", choices=["train", "eval"])
    parser.add_argument("--action-mode", default="raw", choices=["raw", "macro"],
                        help="raw=18 movement+fire actions, macro=7 admiral-level strategic actions")
    parser.add_argument("--host", default=HOST)
    parser.add_argument("--port", type=int, default=PORT)
    args = parser.parse_args()

    print("╔═══════════════════════════════════════════════╗")
    print(f"║   NAVAL DQN BRAIN — Fleet {args.side:<5}              ║")
    print(f"║   Mode: {args.mode:<6} | Actions: {args.action_mode:<5}         ║")
    print(f"║   Target: {args.host}:{args.port:<5}                   ║")
    print(f"║   PyTorch: {'✅' if HAS_TORCH else '❌ (heuristic only)':20}  ║")
    print("╚═══════════════════════════════════════════════╝")

    run(args)
