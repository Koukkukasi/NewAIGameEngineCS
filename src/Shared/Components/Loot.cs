namespace Shared.Components;

public enum LootType
{
    WeaponUpgrade,
    ExperienceBoost,
    HealthExpansion,
    PassiveOrb     // 🎲 Risk of Rain 2 — stackable passive buff!
}

public struct Loot
{
    public LootType Type;
    public float Value;
    
    public Loot(LootType type, float value = 1.0f)
    {
        Type = type;
        Value = value;
    }
}
