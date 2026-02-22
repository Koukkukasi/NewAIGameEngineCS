namespace Shared.Components;

public enum EnemyType
{
    Stalker,
    Swarmer,
    Tank,
    Sniper, // 🎯 Long-range specialist
    Bomber  // 💣 Suicide unit - explodes on contact!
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
    
    // Tactical State 🛸
    public int StrafingDirection; // -1 or 1
    public float StrafingTimer;

    public Enemy(EnemyType type = EnemyType.Stalker)
    {
        Type = type;
        LastFireTime = 0;
        LastAttackTime = 0;

        switch (type)
        {
            case EnemyType.Swarmer:
                AttackRange = 5.0f;
                FireRate = 0.5f;
                MoveSpeed = 8.0f; // Fast! 🏎️
                break;
            case EnemyType.Tank:
                AttackRange = 25.0f;
                FireRate = 3.0f;
                MoveSpeed = 1.5f; // Slow but heavy 🛡️
                break;
            case EnemyType.Sniper:
                AttackRange = 60.0f;
                FireRate = 4.0f;
                MoveSpeed = 2.5f;
                break;
            case EnemyType.Bomber:
                AttackRange = 0.0f;   // Doesn't shoot!
                FireRate = 0.0f;      // No ranged attack
                MoveSpeed = 12.0f;    // VERY FAST! 💨💣
                break;
            default: // Stalker
                AttackRange = 25.0f;
                FireRate = 2.0f;
                MoveSpeed = 4.0f;
                break;
        }
    }
}
