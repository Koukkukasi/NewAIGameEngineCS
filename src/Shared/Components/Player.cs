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
}
