namespace Shared.Components;

/// <summary>
/// TreasureChest: A lootable container that provides rewards when opened by a player.
/// 🎁 Treasure chests spawn in the arena and grant powerups!
/// </summary>
public enum ChestRewardType
{
    Health,         // Restore HP
    XP,             // Bonus experience
    Shotgun,        // Grant Shotgun weapon
    SpeedBoost,     // ⚡ Fast movement
    DamageBoost,    // ⚔️ Double damage
    Invulnerability // 🛡️ Shield
}

public struct TreasureChest
{
    public bool IsOpen;           // Has this chest been looted?
    public ChestRewardType RewardType;
    public float RewardAmount;    // Amount of reward (HP, XP, duration, etc.)

    public TreasureChest(ChestRewardType rewardType = ChestRewardType.XP, float rewardAmount = 50.0f)
    {
        IsOpen = false;
        RewardType = rewardType;
        RewardAmount = rewardAmount;
    }
}
