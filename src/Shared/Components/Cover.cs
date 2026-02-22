using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct Cover
{
    public float Durability;
    public bool IsIndestructible;
    public float DefenseBonus; // 0.0 to 1.0 (0.5 = 50% damage reduction)
    public float Height;

    public Cover(float durability = 100f, bool isIndestructible = true, float defenseBonus = 0.5f, float height = 2.5f)
    {
        Durability = durability;
        IsIndestructible = isIndestructible;
        DefenseBonus = defenseBonus;
        Height = height;
    }
}
