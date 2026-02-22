#!/usr/bin/env python3
"""
Tank Tactics ONNX Model Trainer (v2 — Per-Tank-Type)
=====================================================
Generates a trained neural network for tactical tank AI decisions.
Uses supervised learning from expert heuristic policies — no live game needed.

Actions (5):
  0 = Advance    — push toward enemy
  1 = Engage     — halt and fire from current position
  2 = Flank      — move laterally around enemy
  3 = Retreat    — fall back to preserve unit
  4 = HullDown   — find cover, go stationary and snipe

Input features (16):
  0: norm_x           — tank X position / 4000
  1: norm_z           — tank Z position / 4000
  2: hp_percent        — health 0..1
  3: has_target        — 0 or 1
  4: target_dist_norm  — distance to target / spotRange
  5: target_x_norm     — target X / 4000
  6: target_z_norm     — target Z / 4000
  7: friendly_ratio    — friendly alive / 20
  8: tac_state_norm    — current tactical state / 4
  9: is_axis            — 0 or 1
  10: gun_range_norm   — gun range / 1500
  11: reload_progress  — reload timer / reload time
  12: tank_type_code   — tank type 0..1 (encoded, 14 types)
  13: armor_front_norm — front armor / 152
  14: max_speed_norm   — max speed / 70
  15: is_heavy         — 0 or 1 (Tiger, Churchill, Panther)
"""

import os
import sys
import math
import random
import numpy as np

import torch
import torch.nn as nn
import torch.optim as optim
from torch.utils.data import DataLoader, TensorDataset

# ─── Config ───────────────────────────────────────────
NUM_SAMPLES   = 100_000
INPUT_SIZE    = 16
OUTPUT_SIZE   = 5   # Advance, Engage, Flank, Retreat, HullDown
HIDDEN_1      = 128
HIDDEN_2      = 64
HIDDEN_3      = 32
EPOCHS        = 250
BATCH_SIZE    = 512
LR            = 0.001
SEED          = 42

# Output paths
SCRIPT_DIR    = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT  = os.path.dirname(SCRIPT_DIR)
MODEL_DIR     = os.path.join(PROJECT_ROOT, "src", "Games", "TankGame", "Assets", "models")
MODEL_PATH    = os.path.join(MODEL_DIR, "tank_tactics.onnx")


# ─── Tank Type Profiles ──────────────────────────────
# Each tank type has different characteristics that influence behavior.
# Format: (name, type_code, speed, gun_range, armor_front, pen, is_heavy, role)
# Roles: heavy, medium, light, sniper, assault, scout
TANK_PROFILES = {
    "TigerI":    {"code": 0/13, "speed": 24/70, "range": 1400/1500, "armor": 100/152, "pen": 165/200, "heavy": 1, "role": "heavy"},
    "Panther":   {"code": 1/13, "speed": 36/70, "range": 1500/1500, "armor": 80/152,  "pen": 170/200, "heavy": 1, "role": "sniper"},
    "PanzerIV":  {"code": 2/13, "speed": 30/70, "range": 1100/1500, "armor": 50/152,  "pen": 110/200, "heavy": 0, "role": "medium"},
    "PanzerIII": {"code": 3/13, "speed": 39/70, "range": 900/1500,  "armor": 30/152,  "pen": 65/200,  "heavy": 0, "role": "light"},
    "StuGIII":   {"code": 4/13, "speed": 30/70, "range": 1200/1500, "armor": 80/152,  "pen": 140/200, "heavy": 0, "role": "assault"},
    "Kubelwagen":{"code": 5/13, "speed": 70/70, "range": 600/1500,  "armor": 5/152,   "pen": 2/200,   "heavy": 0, "role": "scout"},
    "Churchill": {"code": 6/13, "speed": 21/70, "range": 1100/1500, "armor": 152/152, "pen": 120/200, "heavy": 1, "role": "heavy"},
    "T34_85":    {"code": 7/13, "speed": 42/70, "range": 1200/1500, "armor": 60/152,  "pen": 140/200, "heavy": 0, "role": "medium"},
    "Sherman":   {"code": 8/13, "speed": 33/70, "range": 1100/1500, "armor": 64/152,  "pen": 110/200, "heavy": 0, "role": "medium"},
    "Firefly":   {"code": 9/13, "speed": 30/70, "range": 1500/1500, "armor": 64/152,  "pen": 200/200, "heavy": 0, "role": "sniper"},
    "Cromwell":  {"code":10/13, "speed": 45/70, "range": 1000/1500, "armor": 76/152,  "pen": 110/200, "heavy": 0, "role": "light"},
    "WillysJeep":{"code":11/13, "speed": 65/70, "range": 500/1500,  "armor": 5/152,   "pen": 2/200,   "heavy": 0, "role": "scout"},
    "InfMG42":   {"code":12/13, "speed": 0/70,  "range": 800/1500,  "armor": 2/152,   "pen": 3/200,   "heavy": 0, "role": "infantry"},
    "InfBren":   {"code":13/13, "speed": 0/70,  "range": 700/1500,  "armor": 2/152,   "pen": 3/200,   "heavy": 0, "role": "infantry"},
}


# ─── Expert Policy (per-tank-type label generation) ──

def expert_action(state: dict) -> int:
    """
    Expert policy that varies behavior by tank type/role.
    Heavy tanks hull-down/snipe, lights flank, scouts advance, infantry holds.
    """
    hp          = state["hp_percent"]
    has_target  = state["has_target"]
    dist_norm   = state["target_dist_norm"]
    friendly    = state["friendly_ratio"]
    gun_range_n = state["gun_range_norm"]
    reload_prog = state["reload_progress"]
    role        = state["role"]
    is_heavy    = state["is_heavy"]
    speed_norm  = state["max_speed_norm"]

    # ── Infantry always holds position ──
    if role == "infantry":
        if has_target and dist_norm < 0.6:
            return 1  # Engage
        return 4  # HullDown (stay in cover)

    # ── Scouts: advance aggressively, only retreat when damaged ──
    if role == "scout":
        if hp < 0.30:
            return 3  # Retreat
        if has_target and dist_norm < 0.4:
            return 2  # Flank (hit and run)
        return 0  # Advance (always pushing forward)

    # ── Retreat: low HP ──
    if hp < 0.20 and friendly > 0.15:
        return 3  # Retreat

    # ── No target: advance ──
    if not has_target:
        if is_heavy and hp < 0.5:
            return 4  # Damaged heavies hull-down while no target
        return 0  # Advance

    in_range = dist_norm < (gun_range_n / 1.0)

    if in_range:
        # ── Heavy tanks: hull-down sniping ──
        if role == "heavy":
            if hp > 0.4:
                return 4  # HullDown — heavies prefer static defense
            return 1  # Engage — too damaged to reposition

        # ── Snipers: hull-down at long range, engage at mid range ──
        if role == "sniper":
            if dist_norm > 0.5:
                return 4  # HullDown — long range advantage
            if reload_prog < 0.3:
                return 1  # Engage — ready to fire
            return 4  # HullDown — waiting for reload

        # ── Assault guns: engage from fixed position ──
        if role == "assault":
            if dist_norm < 0.3:
                return 1  # Engage — in kill zone
            if hp > 0.6:
                return 0  # Advance — close the gap
            return 4  # HullDown — damaged, hold position

        # ── Light/fast tanks: flank aggressively ──
        if role == "light":
            if dist_norm < 0.5 and random.random() < 0.7:
                return 2  # Flank — use speed
            if reload_prog < 0.3:
                return 1  # Engage — ready to fire
            return 0  # Advance while reloading

        # ── Medium tanks: balanced approach ──
        if reload_prog < 0.3:
            return 1  # Engage
        if dist_norm < 0.4 and random.random() < 0.4:
            return 2  # Flank occasionally
        if dist_norm > 0.3:
            return 0  # Advance while reloading
        return 1  # Engage

    else:
        # Out of range
        if is_heavy and hp < 0.40:
            return 4  # HullDown — damaged heavies play safe
        if role == "light" and hp > 0.5:
            return 0  # Fast advance
        return 0  # Advance


def generate_sample() -> tuple:
    """Generate one random state vector and its expert label with tank-type context."""
    # Pick a random tank profile
    tank_name = random.choice(list(TANK_PROFILES.keys()))
    profile = TANK_PROFILES[tank_name]

    state = {
        "norm_x":           random.uniform(-1, 1),
        "norm_z":           random.uniform(-1, 1),
        "hp_percent":       random.uniform(0, 1),
        "has_target":       random.random() > 0.2,
        "target_dist_norm": random.uniform(0, 1),
        "target_x_norm":    random.uniform(-1, 1),
        "target_z_norm":    random.uniform(-1, 1),
        "friendly_ratio":   random.uniform(0, 1),
        "tac_state_norm":   random.choice([0, 0.25, 0.5, 0.75, 1.0]),
        "is_axis":          1 if tank_name in ["TigerI","Panther","PanzerIV","PanzerIII","StuGIII","Kubelwagen","InfMG42"] else 0,
        "gun_range_norm":   profile["range"],
        "reload_progress":  random.uniform(0, 1),
        # New per-tank features
        "tank_type_code":   profile["code"],
        "armor_front_norm": profile["armor"],
        "max_speed_norm":   profile["speed"],
        "is_heavy":         profile["heavy"],
        "role":             profile["role"],
    }

    features = [
        state["norm_x"],
        state["norm_z"],
        state["hp_percent"],
        1.0 if state["has_target"] else 0.0,
        state["target_dist_norm"],
        state["target_x_norm"],
        state["target_z_norm"],
        state["friendly_ratio"],
        state["tac_state_norm"],
        float(state["is_axis"]),
        state["gun_range_norm"],
        state["reload_progress"],
        state["tank_type_code"],
        state["armor_front_norm"],
        state["max_speed_norm"],
        float(state["is_heavy"]),
    ]

    label = expert_action(state)
    return features, label


# ─── Neural Network ──────────────────────────────────

class TankTacticsNet(nn.Module):
    def __init__(self):
        super().__init__()
        self.net = nn.Sequential(
            nn.Linear(INPUT_SIZE, HIDDEN_1),
            nn.ReLU(),
            nn.Dropout(0.1),
            nn.Linear(HIDDEN_1, HIDDEN_2),
            nn.ReLU(),
            nn.Dropout(0.1),
            nn.Linear(HIDDEN_2, HIDDEN_3),
            nn.ReLU(),
            nn.Linear(HIDDEN_3, OUTPUT_SIZE),
        )

    def forward(self, x):
        return self.net(x)


# ─── Training ────────────────────────────────────────

def main():
    random.seed(SEED)
    np.random.seed(SEED)
    torch.manual_seed(SEED)

    print(f"[Train] Generating {NUM_SAMPLES} synthetic training samples (per-tank-type)...")
    features_list, labels_list = [], []
    for _ in range(NUM_SAMPLES):
        f, l = generate_sample()
        features_list.append(f)
        labels_list.append(l)

    X = torch.tensor(features_list, dtype=torch.float32)
    Y = torch.tensor(labels_list, dtype=torch.long)

    # Print class distribution
    unique, counts = torch.unique(Y, return_counts=True)
    action_names = ["Advance", "Engage", "Flank", "Retreat", "HullDown"]
    print("[Train] Class distribution:")
    for u, c in zip(unique, counts):
        print(f"  {action_names[u.item()]}: {c.item()} ({100*c.item()/NUM_SAMPLES:.1f}%)")

    dataset = TensorDataset(X, Y)
    loader  = DataLoader(dataset, batch_size=BATCH_SIZE, shuffle=True)

    model     = TankTacticsNet()
    criterion = nn.CrossEntropyLoss()
    optimizer = optim.Adam(model.parameters(), lr=LR)
    scheduler = optim.lr_scheduler.StepLR(optimizer, step_size=60, gamma=0.5)

    print(f"[Train] Training for {EPOCHS} epochs (128->64->32 MLP, {INPUT_SIZE} inputs)...")
    for epoch in range(EPOCHS):
        total_loss = 0
        correct    = 0
        total      = 0

        model.train()
        for batch_x, batch_y in loader:
            optimizer.zero_grad()
            logits = model(batch_x)
            loss   = criterion(logits, batch_y)
            loss.backward()
            optimizer.step()

            total_loss += loss.item() * batch_x.size(0)
            correct    += (logits.argmax(dim=1) == batch_y).sum().item()
            total      += batch_x.size(0)

        scheduler.step()

        if (epoch + 1) % 25 == 0 or epoch == 0:
            acc = 100 * correct / total
            avg_loss = total_loss / total
            print(f"  Epoch {epoch+1:3d}/{EPOCHS}: loss={avg_loss:.4f}, acc={acc:.1f}%")

    # Final accuracy
    model.eval()
    with torch.no_grad():
        logits = model(X)
        final_acc = 100 * (logits.argmax(dim=1) == Y).sum().item() / len(Y)
    print(f"[Train] Final accuracy: {final_acc:.1f}%")

    # ─── Export to ONNX ──────────────────────────────
    os.makedirs(MODEL_DIR, exist_ok=True)

    dummy_input = torch.randn(1, INPUT_SIZE)
    torch.onnx.export(
        model,
        dummy_input,
        MODEL_PATH,
        input_names=["state"],
        output_names=["action_logits"],
        dynamic_axes={
            "state": {0: "batch"},
            "action_logits": {0: "batch"},
        },
        opset_version=17,
    )

    file_size = os.path.getsize(MODEL_PATH)
    print(f"[Train] ✅ Exported ONNX model: {MODEL_PATH}")
    print(f"[Train]    Size: {file_size / 1024:.1f} KB")
    print(f"[Train]    Input:  [batch, {INPUT_SIZE}] (state vector — with tank-type features)")
    print(f"[Train]    Output: [batch, {OUTPUT_SIZE}] (action logits)")
    print(f"[Train]    Actions: {action_names}")
    print(f"[Train]    Tank types: {list(TANK_PROFILES.keys())}")


if __name__ == "__main__":
    main()
