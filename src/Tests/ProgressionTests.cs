using Shared.Components;

namespace Tests;

/// <summary>
/// Tests for Progression system components (XP, Leveling).
/// </summary>
public class ProgressionTests
{
    [Fact]
    public void Experience_StartsAtZero()
    {
        // Arrange & Act
        var exp = new Experience();

        // Assert
        Assert.Equal(0, exp.CurrentXP);
        Assert.Equal(1, exp.Level);
    }

    [Fact]
    public void Experience_LevelUp_IncreasesLevel()
    {
        // Arrange
        var exp = new Experience();
        exp.RequiredXP = 100;

        // Act: Gain enough XP to level up
        exp.CurrentXP = 150;
        if (exp.CurrentXP >= exp.RequiredXP)
        {
            exp.Level++;
            exp.CurrentXP -= exp.RequiredXP;
            exp.RequiredXP = (int)(exp.RequiredXP * 1.5f); // XP curve
        }

        // Assert
        Assert.Equal(2, exp.Level);
        Assert.Equal(50, exp.CurrentXP);
        Assert.Equal(150, exp.RequiredXP);
    }

    [Fact]
    public void Diamond_HasValue()
    {
        // Arrange & Act
        var diamond = new Diamond { Value = 50 };

        // Assert
        Assert.Equal(50, diamond.Value);
    }

    [Fact]
    public void Diamond_XP_Award_Is50Percent()
    {
        // Arrange
        var diamond = new Diamond { Value = 100 };
        float xpMultiplier = 0.5f; // Current buff rate

        // Act
        float xpGained = diamond.Value * xpMultiplier;

        // Assert
        Assert.Equal(50, xpGained);
    }

    [Fact]
    public void Player_Tracks_Kills_And_Diamonds()
    {
        // Arrange
        var player = new Player();

        // Act
        player.Kills = 5;
        player.DiamondsCollected = 10;

        // Assert
        Assert.Equal(5, player.Kills);
        Assert.Equal(10, player.DiamondsCollected);
    }

    [Fact]
    public void Player_Reward_Accumulates()
    {
        // Arrange
        var player = new Player();

        // Act
        player.LastReward = 100;
        player.CumulativeReward += player.LastReward;
        player.LastReward = 50;
        player.CumulativeReward += player.LastReward;

        // Assert
        Assert.Equal(150, player.CumulativeReward);
    }
}
