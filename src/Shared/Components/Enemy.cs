namespace Shared.Components;

public enum EnemyType
{
    Stalker,
    Swarmer,
    Tank,
    Sniper,        // 🎯 Long-range specialist
    Bomber,        // 💣 Suicide unit - explodes on contact!
    ShieldBearer,  // 🛡️ Frontal shield — damage reduction from front
    Healer,        // 💚 Heals nearby enemies
    Teleporter,    // ✨ Blinks to random positions
    Splitter,      // 🔀 Spawns mini-enemies on death
    Charger,       // 🐂 Rush attack — charges at players
    Summoner,      // 👹 Spawns minions periodically
    Assassin       // 🗡️ Fast, deadly, fragile
}

public enum EliteAffix
{
    None,
    Molten,     // 🟠 Leaves fire trail, explodes on death
    Frozen,     // 🔵 Periodically shoots freeze pulse (slow 50%)
    Berserker,  // 🔴 Below 30% HP: 2x speed + 2x damage
    Vampiric,   // 🟢 Heals 20% of damage dealt
    Shielded,   // ⬜ Immune every 8s for 2s
    Arcane      // 🟣 Spawns rotating beam
}

public struct Enemy 
{
    public EnemyType Type;
    public float AttackRange;
    public float FireRate;
    public float LastAttackTime; 
    public float LastFireTime;
    public float LastHealth; 
    public float LastDamageTime;
    public float MoveSpeed;
    
    // Team assignment (DOTA-style soldiers) 🏴
    public int TeamId;  // 0 = RED soldiers, 1 = BLUE soldiers, -1 = neutral/hostile
    public string TeamName => TeamId == 0 ? "RED" : (TeamId == 1 ? "BLUE" : "NEUTRAL");
    
    // Boss properties 🏆
    public int Tier;     // Enemy difficulty tier (1 = normal, 2+ = elite/boss)
    public bool IsBoss;  // True for boss enemies
    
    // 💀 ELITE AFFIX — Diablo-style champion modifiers
    public EliteAffix Affix;  // Current elite affix (None = normal enemy)
    public bool IsElite => Affix != EliteAffix.None;
    
    // Tactical State 🛸
    public int StrafingDirection; // -1 or 1
    public float StrafingTimer;

    // Shield mechanics 🛡️
    public float ShieldHP;        // Current shield health (0 = broken)
    public float ShieldMaxHP;     // Maximum shield health
    public float ShieldAngle;     // Frontal shield arc (radians, default π/2 = 90°)
    public bool ShieldBroken;     // True when shield has been destroyed

    // Special ability timer ⏱️
    public float AbilityTimer;    // Cooldown for special abilities (heal, teleport, summon)
    public float AbilityCooldown; // How often ability triggers

    public Enemy(EnemyType type = EnemyType.Stalker)
    {
        Type = type;
        LastFireTime = 0;
        LastAttackTime = 0;
        ShieldHP = 0;
        ShieldMaxHP = 0;
        ShieldAngle = 0;
        ShieldBroken = false;
        AbilityTimer = 0;
        AbilityCooldown = 5.0f;

        switch (type)
        {
            case EnemyType.Swarmer:
                AttackRange = 40.0f;  // Was 5 — now can shoot from room! 🔫
                FireRate = 0.5f;
                MoveSpeed = 8.0f; // Fast! 🏎️
                break;
            case EnemyType.Tank:
                AttackRange = 40.0f;
                FireRate = 3.0f;
                MoveSpeed = 1.5f; // Slow but heavy 🛡️
                break;
            case EnemyType.Sniper:
                AttackRange = 60.0f;  // Long range specialist
                FireRate = 4.0f;
                MoveSpeed = 2.5f;
                break;
            case EnemyType.Bomber:
                AttackRange = 0.0f;   // Doesn't shoot!
                FireRate = 0.0f;      // No ranged attack
                MoveSpeed = 12.0f;    // VERY FAST! 💨💣
                break;
            case EnemyType.ShieldBearer:
                AttackRange = 40.0f;  // Was 8 — can shoot from behind shield
                FireRate = 0.8f;          // Faster shooting
                MoveSpeed = 3.0f;         // Moderate speed
                ShieldHP = 100.0f;        // Shield absorbs 100 damage
                ShieldMaxHP = 100.0f;
                ShieldAngle = MathF.PI / 2f; // 90° frontal arc
                break;
            case EnemyType.Healer:
                AttackRange = 40.0f;  // Was 15 — can support from distance
                FireRate = 1.2f;          // Shoots while healing
                MoveSpeed = 4.0f;
                AbilityCooldown = 2.0f;   // Heals every 2s!
                break;
            case EnemyType.Teleporter:
                AttackRange = 45.0f;  // Was 20
                FireRate = 0.8f;          // Quick shots between blinks
                MoveSpeed = 6.0f;
                AbilityCooldown = 3.0f;   // Blinks every 3s!
                break;
            case EnemyType.Splitter:
                AttackRange = 40.0f;  // Was 12
                FireRate = 1.0f;
                MoveSpeed = 4.0f;
                break;
            case EnemyType.Charger:
                AttackRange = 50.0f;  // Long range charge detect
                FireRate = 0.3f;          // Rapid fire during charge
                MoveSpeed = 18.0f;        // VERY fast charge! 🐂
                AbilityCooldown = 4.0f;   // Charges every 4s!
                break;
            case EnemyType.Summoner:
                AttackRange = 45.0f;  // Was 30
                FireRate = 1.5f;          // Can still shoot
                MoveSpeed = 3.0f;
                AbilityCooldown = 5.0f;   // Summons every 5s!
                break;
            case EnemyType.Assassin:
                AttackRange = 40.0f;  // Was 10
                FireRate = 0.3f;          // RAPID fire
                MoveSpeed = 10.0f;        // Very fast 🗡️
                break;
            default: // Stalker
                AttackRange = 40.0f;  // Was 25
                FireRate = 2.0f;
                MoveSpeed = 4.0f;
                break;
        }
    }
}
