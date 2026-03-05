#!/usr/bin/env python3
"""
Reward Shaper — Naval combat reward computation (Step 2).

Provides a standalone reward computation module that can be imported
by naval_dqn_brain.py or used server-side for offline analysis.

Reward Table:
  Signal                   | Value   | Rationale
  -------------------------+---------+--------------------------------------
  Damage dealt             | +0.01/pt| Proportional combat engagement
  Ship sunk                | +50.0   | Major milestone
  Broadside maintenance    | +0.5/tk | Reward optimal range (800-2000u)
  Damage taken             | -0.01/pt| Penalty for taking hits
  Own ship sunk            | -100.0  | Heavy death penalty
  Ally alive bonus         | +0.1/al | Fleet preservation incentive
  Battle won               | +200.0  | Terminal reward
  Battle lost              | -150.0  | Terminal penalty
"""


# ─── Engagement Range Constants ───
BROADSIDE_MIN = 800.0    # Minimum broadside range (units)
BROADSIDE_MAX = 2000.0   # Maximum broadside range (units)


class RewardShaper:
    """
    Stateful reward computer. Tracks frame-over-frame deltas
    for fleet HP, alive counts, and engagement metrics.
    """

    def __init__(self):
        self.prev_fleet_hp = 0.0
        self.prev_fleet_alive = 0
        self.prev_enemy_hp = 0.0
        self.prev_enemy_alive = 0
        self.cumulative = 0.0
        self.initialized = False

    def compute(self, fleet_hp, fleet_alive, enemy_hp, enemy_alive, nearest_dist):
        """
        Compute scalar reward from current fleet state.
        
        Args:
            fleet_hp: Total HP of all allied ships
            fleet_alive: Number of allied ships alive
            enemy_hp: Total HP of all enemy ships
            enemy_alive: Number of enemy ships alive
            nearest_dist: Distance to nearest enemy (float, or inf if none)
        
        Returns:
            float: Instantaneous reward for this tick
        """
        reward = 0.0

        # Skip first frame (no deltas yet)
        if not self.initialized:
            self.prev_fleet_hp = fleet_hp
            self.prev_fleet_alive = fleet_alive
            self.prev_enemy_hp = enemy_hp
            self.prev_enemy_alive = enemy_alive
            self.initialized = True
            return 0.0

        # ─── Damage dealt → positive reward ───
        damage_dealt = max(0.0, self.prev_enemy_hp - enemy_hp)
        reward += damage_dealt * 0.01

        # ─── Ship sunk → large bonus ───
        ships_sunk = max(0, self.prev_enemy_alive - enemy_alive)
        reward += ships_sunk * 50.0

        # ─── Damage taken → penalty ───
        damage_taken = max(0.0, self.prev_fleet_hp - fleet_hp)
        reward -= damage_taken * 0.01

        # ─── Own ship lost → heavy penalty ───
        ships_lost = max(0, self.prev_fleet_alive - fleet_alive)
        reward -= ships_lost * 100.0

        # ─── Broadside bonus: optimal engagement range ───
        if BROADSIDE_MIN < nearest_dist < BROADSIDE_MAX:
            reward += 0.5

        # ─── Fleet alive bonus ───
        reward += fleet_alive * 0.1

        # ─── Terminal conditions ───
        if enemy_alive <= 0 and self.prev_enemy_alive > 0:
            reward += 200.0  # Victory!

        if fleet_alive <= 0 and self.prev_fleet_alive > 0:
            reward -= 150.0  # Defeat

        # Update tracking
        self.prev_fleet_hp = fleet_hp
        self.prev_fleet_alive = fleet_alive
        self.prev_enemy_hp = enemy_hp
        self.prev_enemy_alive = enemy_alive
        self.cumulative += reward

        return reward

    def reset(self):
        """Reset state for a new battle."""
        self.prev_fleet_hp = 0.0
        self.prev_fleet_alive = 0
        self.prev_enemy_hp = 0.0
        self.prev_enemy_alive = 0
        self.cumulative = 0.0
        self.initialized = False

    def get_summary(self):
        """Get human-readable reward summary."""
        return (
            f"Cumulative: {self.cumulative:+.1f} | "
            f"Fleet HP: {self.prev_fleet_hp:.0f} | "
            f"Enemies: {self.prev_enemy_alive}"
        )


# ─── Standalone test ───
if __name__ == "__main__":
    shaper = RewardShaper()

    # Simulate a short battle
    test_frames = [
        # (fleet_hp, fleet_alive, enemy_hp, enemy_alive, nearest_dist)
        (10000, 5, 10000, 5, 3000),   # Opening — no delta
        (9800,  5, 9500,  5, 1500),   # Exchanging fire at broadside range
        (9500,  5, 8000,  5, 1200),   # Dealing more damage than taking
        (9000,  5, 5000,  4, 1000),   # Sunk an enemy!
        (7000,  4, 3000,  3, 900),    # Lost a ship, sunk another
        (6000,  4, 0,     0, 999999), # Victory!
    ]

    print("─── Reward Shaper Test ───")
    for i, (fhp, fa, ehp, ea, nd) in enumerate(test_frames):
        r = shaper.compute(fhp, fa, ehp, ea, nd)
        print(f"  Frame {i}: reward={r:+8.2f} | {shaper.get_summary()}")

    print(f"\n  TOTAL: {shaper.cumulative:+.1f}")
    print("─── Done ───")
