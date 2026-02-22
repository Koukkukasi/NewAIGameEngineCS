namespace Shared.Components;

public enum LootType
{
    WeaponUpgrade,
    ExperienceBoost,
    HealthExpansion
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
