# Arcade Arena Invariants 🛡️

This document defines the core rules and invariants that must **NEVER** be broken or regressed during engine development.

## 1. AI Strategic Divergence (Roles) 🎯
- **RED PLAYER** (PlayerId 1): 
    - **Role**: Hunter / Aggressor.
    - **Invariant**: Must always prioritize chasing and attacking generic enemies.
    - **Fallback**: Collects health/ammo packs only if low on health.
- **BLUE PLAYER** (PlayerId 2):
    - **Role**: Scavenger.
    - **Invariant**: Must always prioritize collecting Diamonds/Pickups.
    - **Fallback**: Attacks enemies only if they are in immediate proximity.

## 2. Combat Protocol (Surgical Hits) 🔫⚡
- **Hit Registration**: Must use Raycasted Catch-Up logic in `ProjectileSystem.cs`.
- **Entity Destruction**: `CombatSystem.cs` is the **SINGLE SOURCE OF TRUTH** for death processing.
- **Cinematic Death**: Every enemy death must trigger the Flash -> Shockwave -> Obsidian Shards -> Smoke sequence.

## 3. Movement & Boundaries (Anti-Glue) 🧱
- **Collision**: Boundaries must use "Hard Velocity Clamping" to prevent sticking.
- **Independence**: `PlayerSystem.cs` (WASD) must not clobber external rescue impulses from `GameLogicSystem.cs`.

## 4. Visual Stability 🕊️🛰️
- **Camera**: Must use "String-Damped" follow logic to eliminate movement jitter.
- **Kinematic Sync**: All kinematic bodies (Projectiles) must sync their physics-poses to transforms every frame.
