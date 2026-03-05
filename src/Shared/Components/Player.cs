namespace Shared.Components;

public struct Player
{
    public string Name; // "RED" or "BLUE"
    public int PlayerId; // Could be network ID
    public float Speed;
    public float LastReward;
    public float CumulativeReward;
    public float DisplayReward; // 💎 For HUD persistent visibility (doesn't clear on network send)
    public float ShootCooldown;
    public float LastShootTime;
    public bool IsManualMoving;
    public float LastHealth; // For reward shaping 🩸
    public float LastDamageTime; // For passive regen logic 🛡️
    public float StuckTimer; // Anti-stuck logic 🛡️🚧
    public int Kills; // 🎯 HUNTER Stats
    public int DiamondsCollected; // 💎 SCAVENGER Stats
    public int Bricks; // 🧱 CONSTRUCTION Stats
    public float SpeedBoostTimer;   // ⚡ Speed Power-up
    public float DamageBoostTimer;  // ⚔️ Damage Power-up
    public float DashCooldown; // 🏃 Dash ability cooldown (default 5s)
    public float DashTimer;    // 🏃 Time until dash is available again
    public float InvulnerabilityTimer; // 🛡️ Brief invulnerability after dash
    
    // 🛡️ BORDERLANDS-STYLE SHIELD
    public float ShieldCurrent;       // Current shield HP
    public float ShieldMax;           // Maximum shield capacity (50 base)
    public float ShieldRechargeRate;  // Shield HP/sec once recharging (10/s)
    public float ShieldRechargeDelay; // Seconds before recharge starts (3s)
    public float ShieldBrokenDelay;   // Longer delay when fully broken (5s)
    public float ShieldLastHitTime;   // Last time shield took damage
    public bool ShieldBroken;         // True when shield was fully depleted
    
    // 🔥 KILL COMBO SYSTEM
    public int ComboKills;            // Consecutive kills within combo window
    public float ComboTimer;          // Time remaining in combo window (5s)
    public float ComboMultiplier;     // Damage multiplier from combos (1.0 = none)
    
    // 📦 INVENTORY SCREEN
    public bool ShowInventory;        // Toggle with 'I' key
    
    // ⚡ ACTIVE SKILLS (auto-triggered by AI, cooldown-based)
    public float SkillFlameBurstCD;   // 🔥 AoE explosion cooldown (8s)
    public float SkillHealPulseCD;    // 💚 Self+ally heal cooldown (12s)
    public float SkillChainLightCD;   // ⚡ Chain lightning cooldown (10s)
    
    // 🎲 RISK OF RAIN 2 — PASSIVE STACKING (each: 0-10 stacks)
    public int PassiveSearingRounds;  // +5% fire rate per stack
    public int PassiveArmorPlating;   // +3% damage reduction per stack
    public int PassiveVampiricFangs;  // +2% lifesteal per stack
    public int PassiveMomentum;       // +4% move speed per stack
    public int PassiveCriticalEye;    // +3% crit chance per stack
    public int PassiveGlassCannon;    // +8% dmg, -3% max HP per stack
    
    // Computed passive bonuses (call in combat system)
    public float FireRateBonus  => 1.0f - PassiveSearingRounds * 0.05f; // Lower = faster
    public float DamageReduction => PassiveArmorPlating * 0.03f;        // % damage blocked
    public float Lifesteal      => PassiveVampiricFangs * 0.02f;        // % HP on hit
    public float SpeedBonus     => 1.0f + PassiveMomentum * 0.04f;      // Move speed multiplier
    public float CritChance     => PassiveCriticalEye * 0.03f;           // % crit chance
    public float GlassCannonDmg => 1.0f + PassiveGlassCannon * 0.08f;   // Damage multiplier
}
