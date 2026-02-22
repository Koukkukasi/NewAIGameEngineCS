namespace Shared.Components;

public enum FactionType
{
    Neutral,
    Player,
    Enemy,
    AI_Generated,
    Red,
    Blue,
    Axis,
    Allies
}

public struct Faction
{
    public FactionType Type;

    public Faction(FactionType type)
    {
        Type = type;
    }
}
