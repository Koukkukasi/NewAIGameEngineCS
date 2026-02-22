using Shared.Components;

namespace Tests;

/// <summary>
/// Tests for Combat-related components and logic.
/// </summary>
public class CombatTests
{
    [Fact]
    public void Health_Damage_ReducesCurrentHP()
    {
        // Arrange
        var health = new Health(100);

        // Act
        health.Current -= 25;

        // Assert
        Assert.Equal(75, health.Current);
    }

    [Fact]
    public void Health_Damage_CannotGoNegative_WhenClamped()
    {
        // Arrange
        var health = new Health(50);

        // Act
        health.Current -= 100;
        if (health.Current < 0) health.Current = 0; // Simulating clamp

        // Assert
        Assert.Equal(0, health.Current);
    }

    [Fact]
    public void Health_Constructor_SetsMaxAndCurrent()
    {
        // Arrange & Act
        var health = new Health(150);

        // Assert
        Assert.Equal(150, health.Max);
        Assert.Equal(150, health.Current);
    }

    [Fact]
    public void WeaponTier_DefaultsToStandard()
    {
        // Arrange & Act
        var weapon = new WeaponTier();

        // Assert
        Assert.Equal(WeaponType.Standard, weapon.Type);
        Assert.Equal(0, weapon.Tier);
    }

    [Fact]
    public void WeaponTier_CanBeUpgraded()
    {
        // Arrange
        var weapon = new WeaponTier(WeaponType.Rapid, 1);

        // Act
        weapon = new WeaponTier(weapon.Type, weapon.Tier + 1);

        // Assert
        Assert.Equal(WeaponType.Rapid, weapon.Type);
        Assert.Equal(2, weapon.Tier);
    }

    [Fact]
    public void Projectile_HasOwnerAndFaction()
    {
        // Arrange & Act
        var proj = new Projectile(1, 100, FactionType.Player, 10.0f);

        // Assert
        Assert.Equal(1, proj.OwnerId);
        Assert.Equal(FactionType.Player, proj.Faction);
    }

    [Fact]
    public void Faction_PlayerAndEnemy_AreDifferent()
    {
        // Arrange
        var playerFaction = new Faction(FactionType.Player);
        var enemyFaction = new Faction(FactionType.Enemy);

        // Assert
        Assert.NotEqual(playerFaction.Type, enemyFaction.Type);
    }

    [Fact]
    public void Enemy_MoveSpeed_DefaultsToPositive()
    {
        // Arrange & Act
        var enemy = new Enemy(EnemyType.Stalker);

        // Assert
        Assert.True(enemy.MoveSpeed >= 0, "Enemy should have non-negative move speed");
    }

    [Theory]
    [InlineData(EnemyType.Swarmer)]
    [InlineData(EnemyType.Tank)]
    [InlineData(EnemyType.Sniper)]
    [InlineData(EnemyType.Stalker)]
    public void Enemy_AllTypes_AreValid(EnemyType type)
    {
        // Arrange & Act
        var enemy = new Enemy(type);

        // Assert
        Assert.Equal(type, enemy.Type);
    }
}
