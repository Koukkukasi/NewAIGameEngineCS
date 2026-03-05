using System.Numerics;
using Shared.Components;

namespace Tests;

/// <summary>
/// Tests for Maritime-specific components: AircraftComponent, CarrierDeck, ShipComponent, BattleLog.
/// Validates Phase 1-3 feature additions (fuel, bombs, morale, weather properties).
/// </summary>
public class MaritimeTests
{
    // ═══════════════════════════════════════════════
    // AircraftComponent — Fuel & BombsRemaining
    // ═══════════════════════════════════════════════

    [Fact]
    public void AircraftComponent_DefaultBomber_HasFuelAndBombs()
    {
        var ac = new AircraftComponent(1, 2, FactionType.Red, Vector3.Zero, Vector3.UnitZ, isTorpedoBomber: false);
        Assert.Equal(100.0f, ac.Fuel);
        Assert.Equal(3, ac.BombsRemaining); // Dive bomber = 3
    }

    [Fact]
    public void AircraftComponent_TorpedoBomber_Has2Bombs()
    {
        var ac = new AircraftComponent(1, 2, FactionType.Red, Vector3.Zero, Vector3.UnitZ, isTorpedoBomber: true);
        Assert.Equal(100.0f, ac.Fuel);
        Assert.Equal(2, ac.BombsRemaining); // Torpedo bomber = 2
    }

    [Fact]
    public void AircraftComponent_Fighter_HasNoBombs()
    {
        var ac = AircraftComponent.CreateFighter(2, FactionType.Blue, Vector3.Zero);
        Assert.Equal(100.0f, ac.Fuel);
        Assert.Equal(0, ac.BombsRemaining);
        Assert.True(ac.IsFighter);
    }

    [Fact]
    public void AircraftComponent_Scout_HasNoBombs()
    {
        var ac = AircraftComponent.CreateScout(4, FactionType.Blue, Vector3.Zero);
        Assert.Equal(100.0f, ac.Fuel);
        Assert.Equal(0, ac.BombsRemaining);
        Assert.True(ac.IsScout);
    }

    [Fact]
    public void AircraftComponent_FuelDepletion_CanReachZero()
    {
        var ac = new AircraftComponent(1, 2, FactionType.Red, Vector3.Zero, Vector3.UnitZ, false);
        ac.Fuel -= 110.0f;
        ac.Fuel = MathF.Max(0, ac.Fuel);
        Assert.Equal(0, ac.Fuel);
    }

    [Fact]
    public void AircraftComponent_BombsDecrement_Works()
    {
        var ac = new AircraftComponent(1, 2, FactionType.Red, Vector3.Zero, Vector3.UnitZ, false);
        Assert.Equal(3, ac.BombsRemaining);
        ac.BombsRemaining--;
        Assert.Equal(2, ac.BombsRemaining);
        ac.BombsRemaining--;
        Assert.Equal(1, ac.BombsRemaining);
        ac.BombsRemaining--;
        Assert.Equal(0, ac.BombsRemaining);
    }

    // ═══════════════════════════════════════════════
    // CarrierDeck — DeckHP, Rearm, Launch checks
    // ═══════════════════════════════════════════════

    [Fact]
    public void CarrierDeck_Created_CanLaunch()
    {
        var deck = CarrierDeck.Create(6);
        Assert.True(deck.CanLaunch);
        Assert.False(deck.DeckDamaged);
        Assert.Equal(6, deck.AircraftOnDeck);
    }

    [Fact]
    public void CarrierDeck_DamagedDeck_BlocksLaunch()
    {
        var deck = new CarrierDeck { DeckDamaged = true };
        Assert.False(deck.CanLaunch);
    }

    [Fact]
    public void CarrierDeck_TryLaunch_DecrementsOnDeck()
    {
        var deck = CarrierDeck.Create(4);
        deck.TryLaunch();
        Assert.Equal(3, deck.AircraftOnDeck);
        Assert.Equal(1, deck.AircraftAirborne);
    }

    [Fact]
    public void CarrierDeck_AircraftLost_DecrementsAirborne()
    {
        var deck = new CarrierDeck { AircraftAirborne = 3 };
        deck.AircraftLost();
        Assert.Equal(2, deck.AircraftAirborne);
    }

    // ═══════════════════════════════════════════════
    // ShipComponent — Morale & Flagship Role
    // ═══════════════════════════════════════════════

    [Fact]
    public void ShipComponent_ConstructedShip_HasFullMorale()
    {
        var ship = ShipComponent.CreateBattleship(1, isFlagship: true);
        Assert.Equal(100.0f, ship.Morale);
    }

    [Fact]
    public void ShipComponent_MoraleDrop_CanReachFloor()
    {
        var ship = new ShipComponent();
        ship.Morale -= 95.0f;
        ship.Morale = Math.Max(10.0f, ship.Morale); // Simulating command disruption floor
        Assert.Equal(10.0f, ship.Morale);
    }

    [Fact]
    public void ShipComponent_FlagshipRole_IsDistinct()
    {
        var flagship = new ShipComponent { Role = ShipRole.Flagship };
        var escort = new ShipComponent { Role = ShipRole.Escort };
        Assert.NotEqual(flagship.Role, escort.Role);
        Assert.Equal(ShipRole.Flagship, flagship.Role);
    }

    [Theory]
    [InlineData(ShipType.Battleship)]
    [InlineData(ShipType.Carrier)]
    [InlineData(ShipType.Cruiser)]
    [InlineData(ShipType.Destroyer)]
    [InlineData(ShipType.TorpedoBoat)]
    [InlineData(ShipType.Submarine)]
    public void ShipComponent_AllTypes_AreValid(ShipType type)
    {
        var ship = new ShipComponent { Type = type };
        Assert.Equal(type, ship.Type);
    }

    // ═══════════════════════════════════════════════
    // BattleLog — Thread-safe logging
    // ═══════════════════════════════════════════════

    [Fact]
    public void BattleLog_Add_StoresEntry()
    {
        BattleLog.Clear();
        BattleLog.Add("Test message", BattleLogType.Info);
        var recent = BattleLog.GetRecent(1);
        Assert.Single(recent);
        Assert.Equal("Test message", recent[0].Message);
        Assert.Equal(BattleLogType.Info, recent[0].Type);
    }

    [Fact]
    public void BattleLog_Clear_RemovesAll()
    {
        BattleLog.Clear();
        BattleLog.Add("A", BattleLogType.Hit);
        BattleLog.Add("B", BattleLogType.Sunk);
        BattleLog.Clear();
        var recent = BattleLog.GetRecent();
        Assert.Empty(recent);
    }

    [Fact]
    public void BattleState_KillTracking_IncrementsBothSides()
    {
        BattleState.RedKills = 0;
        BattleState.BlueKills = 0;
        
        BattleState.RedKills++;
        BattleState.BlueKills += 2;
        
        Assert.Equal(1, BattleState.RedKills);
        Assert.Equal(2, BattleState.BlueKills);
    }

    // ═══════════════════════════════════════════════
    // ShipSubsystems — Subsystem Damage & Performance
    // ═══════════════════════════════════════════════

    [Fact]
    public void ShipSubsystems_FullHealth_AllAt100()
    {
        var sub = ShipSubsystems.FullHealth();
        Assert.Equal(100f, sub.EngineHP);
        Assert.Equal(100f, sub.WeaponsHP);
        Assert.Equal(100f, sub.SteeringHP);
        Assert.Equal(100f, sub.FireControlHP);
    }

    [Fact]
    public void ShipSubsystems_FullHealth_FactorsAreOne()
    {
        var sub = ShipSubsystems.FullHealth();
        Assert.Equal(1.0f, sub.SpeedFactor);
        Assert.Equal(1.0f, sub.TurnFactor);
        Assert.Equal(1.0f, sub.AccuracyFactor);
    }

    [Fact]
    public void ShipSubsystems_DamageRandomSubsystem_ReducesHP()
    {
        var sub = ShipSubsystems.FullHealth();
        string hitSys = sub.DamageRandomSubsystem(50f);

        // One subsystem should be damaged
        Assert.Contains(hitSys, new[] { "ENGINE", "WEAPONS", "STEERING", "FIRE CONTROL" });

        // Total HP across all subsystems should be 350 (one hit for 50)
        float totalHP = sub.EngineHP + sub.WeaponsHP + sub.SteeringHP + sub.FireControlHP;
        Assert.Equal(350f, totalHP);
    }

    [Fact]
    public void ShipSubsystems_EngineDamage_ReducesSpeedFactor()
    {
        var sub = ShipSubsystems.FullHealth();
        sub.EngineHP = 0; // Engine destroyed
        Assert.Equal(0.5f, sub.SpeedFactor); // Should be clamped to 50%
        Assert.False(sub.SpeedFactor > 0.5f);
    }

    [Fact]
    public void ShipSubsystems_SteeringDamage_ReducesTurnFactor()
    {
        var sub = ShipSubsystems.FullHealth();
        sub.SteeringHP = 0; // Steering destroyed
        Assert.Equal(0.5f, sub.TurnFactor); // Should be clamped to 50%
    }

    [Fact]
    public void ShipSubsystems_FireControlDamage_ReducesAccuracy()
    {
        var sub = ShipSubsystems.FullHealth();
        sub.FireControlHP = 0; // Fire control destroyed
        Assert.Equal(0.3f, sub.AccuracyFactor); // Should drop to 30%
    }
}
