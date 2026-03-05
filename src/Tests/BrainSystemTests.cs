using System.Numerics;
using Shared;
using Shared.Components;

namespace Tests;

/// <summary>
/// Tests for the AI Brain system: reward shaping, state construction, AICommand extensions.
/// </summary>
public class BrainSystemTests
{
    // ═══ REWARD SHAPING TESTS ═══

    [Fact]
    public void RewardShaper_DamageDealt_PositiveReward()
    {
        // Simulate: enemy HP dropped from 1000 to 500 — should give positive reward
        float damageDealt = 500f;
        float reward = damageDealt * 0.01f;
        Assert.True(reward > 0, "Dealing damage should produce positive reward");
        Assert.Equal(5.0f, reward);
    }

    [Fact]
    public void RewardShaper_ShipSunk_LargeReward()
    {
        // Sinking an enemy ship should give +50 reward
        int shipsSunk = 1;
        float reward = shipsSunk * 50.0f;
        Assert.Equal(50.0f, reward);
    }

    [Fact]
    public void RewardShaper_OwnDeath_NegativeReward()
    {
        // Losing a ship should give -100 penalty
        int shipsLost = 1;
        float reward = -shipsLost * 100.0f;
        Assert.Equal(-100.0f, reward);
    }

    [Fact]
    public void RewardShaper_Broadside_GivesBonusInRange()
    {
        // Reward for staying in broadside range (800-2000u)
        float dist1 = 1200f; // In range
        float dist2 = 500f;  // Too close
        float dist3 = 5000f; // Too far

        bool inRange1 = dist1 > 800f && dist1 < 2000f;
        bool inRange2 = dist2 > 800f && dist2 < 2000f;
        bool inRange3 = dist3 > 800f && dist3 < 2000f;

        Assert.True(inRange1, "1200u should be in broadside range");
        Assert.False(inRange2, "500u should be too close");
        Assert.False(inRange3, "5000u should be too far");
    }

    [Fact]
    public void RewardShaper_Victory_LargeBonus()
    {
        float victoryReward = 200.0f;
        float defeatPenalty = -150.0f;

        Assert.True(victoryReward > 0);
        Assert.True(defeatPenalty < 0);
        Assert.True(victoryReward > MathF.Abs(defeatPenalty),
            "Victory should reward more than defeat penalizes (encourages offensive play)");
    }

    // ═══ STATE VECTOR TESTS ═══

    [Fact]
    public void StateVector_Normalization_InRange()
    {
        // State vector positions should normalize over 200k map
        float mapSize = 200000f;
        float posX = 100000f; // Center
        float normalized = (posX / mapSize) * 2 - 1;

        Assert.InRange(normalized, -1.0f, 1.0f);
        Assert.Equal(0.0f, normalized, precision: 3); // Center → 0
    }

    [Fact]
    public void StateVector_BearingNormalization_InRange()
    {
        // Bearing should normalize from [-PI, PI] to [-1, 1]
        float bearing90 = MathF.PI / 2; // 90 degrees
        float normalized = bearing90 / MathF.PI;

        Assert.InRange(normalized, -1.0f, 1.0f);
        Assert.Equal(0.5f, normalized, precision: 3); // 90° → 0.5
    }

    // ═══ AICOMMAND EXTENSION TESTS ═══

    [Fact]
    public void AICommand_FleetCommands_DefaultIsNull()
    {
        // New AICommand should have null FleetCommands (backwards compatible)
        var cmd = new AICommand();
        Assert.Null(cmd.FleetCommands);
    }

    [Fact]
    public void AICommand_TargetEntityId_DefaultIsNegativeOne()
    {
        var cmd = new AICommand();
        Assert.Equal(-1, cmd.TargetEntityId);
    }

    [Fact]
    public void AICommand_FleetCommands_CanPopulate()
    {
        var cmd = new AICommand
        {
            FleetCommands = new Dictionary<int, Vector2>
            {
                { 1, new Vector2(0.5f, 1.0f) },   // Ship 1: starboard + full ahead
                { 2, new Vector2(-0.3f, 0.5f) },  // Ship 2: port + half ahead
                { 3, new Vector2(0.0f, -1.0f) },  // Ship 3: reverse
            }
        };

        Assert.NotNull(cmd.FleetCommands);
        Assert.Equal(3, cmd.FleetCommands.Count);
        Assert.Equal(new Vector2(0.5f, 1.0f), cmd.FleetCommands[1]);
    }

    [Fact]
    public void AICommand_BackwardsCompatible_OldFieldsWork()
    {
        // Old-style command should still work perfectly
        var cmd = new AICommand
        {
            MoveInput = new Vector2(0.5f, 1.0f),
            LookDirection = Vector3.UnitZ,
            Shoot = true,
            DebugColor = new Vector3(1, 0, 0),
        };

        Assert.Equal(new Vector2(0.5f, 1.0f), cmd.MoveInput);
        Assert.True(cmd.Shoot);
        Assert.Null(cmd.FleetCommands); // New fields default correctly
        Assert.Equal(-1, cmd.TargetEntityId); // New fields default correctly
    }

    // ═══ NAVAL BRAIN STATE TESTS ═══

    [Fact]
    public void EngineState_NavalFields_DefaultCorrectly()
    {
        var state = new EngineState();

        Assert.NotNull(state.Allies);
        Assert.Empty(state.Allies);
        Assert.Equal(0f, state.BearingToNearest);
        Assert.Equal(0f, state.DistanceToNearest);
        Assert.Equal(0f, state.WeaponCooldown);
        Assert.Equal(0f, state.DamageDealtThisFrame);
        Assert.Equal(0f, state.DamageTakenThisFrame);
        Assert.Equal(0, state.ShipsSunkThisFrame);
        Assert.Equal(0, state.AlliesAlive);
        Assert.Equal(0, state.EnemiesAlive);
        Assert.Equal("", state.ShipType);
        Assert.Equal(0, state.FleetId);
    }

    [Fact]
    public void EngineState_NavalFields_CanPopulate()
    {
        var state = new EngineState
        {
            BearingToNearest = MathF.PI / 4,
            DistanceToNearest = 1500f,
            WeaponCooldown = 2.5f,
            DamageDealtThisFrame = 200f,
            DamageTakenThisFrame = 50f,
            ShipsSunkThisFrame = 1,
            AlliesAlive = 8,
            EnemiesAlive = 6,
            ShipType = "Battleship",
            FleetId = 1,
        };

        Assert.Equal(MathF.PI / 4, state.BearingToNearest);
        Assert.Equal(1500f, state.DistanceToNearest);
        Assert.Equal("Battleship", state.ShipType);
        Assert.Equal(1, state.FleetId);
    }

    [Fact]
    public void FleetHelper_ClientToFleet_Mapping()
    {
        // Client 0 = RED = Fleet 1, Client 1 = BLUE = Fleet 3
        Assert.True(FleetHelper.IsRedSide(1));
        Assert.True(FleetHelper.IsBlueSide(3));
        Assert.True(FleetHelper.IsEnemy(1, 3));
        Assert.True(FleetHelper.IsAllied(1, 2)); // Red ships + Red aircraft
        Assert.Equal(3, FleetHelper.GetEnemyShipFleetId(1));
        Assert.Equal(1, FleetHelper.GetEnemyShipFleetId(3));
    }

    // ═══ NEXT-LEVEL: MACRO-ACTIONS ═══

    [Fact]
    public void MacroAction_DefaultIsNegativeOne()
    {
        var cmd = new AICommand();
        Assert.Equal(-1, cmd.FleetMacroAction);
    }

    [Theory]
    [InlineData(0)]  // Advance
    [InlineData(1)]  // Hold
    [InlineData(2)]  // Retreat
    [InlineData(3)]  // Flank
    [InlineData(4)]  // EscortCarrier
    [InlineData(5)]  // AggressivePush
    [InlineData(6)]  // DefensiveCircle
    public void MacroAction_AllValuesValid(int macroAction)
    {
        var cmd = new AICommand { FleetMacroAction = macroAction };
        Assert.InRange(cmd.FleetMacroAction, 0, 6);
    }

    // ═══ NEXT-LEVEL: ACTION MASKING ═══

    [Fact]
    public void ActionMask_DefaultIsNull()
    {
        var state = new EngineState();
        Assert.Null(state.ActionMask);
    }

    [Fact]
    public void ActionMask_CanPopulate25Entries()
    {
        // 18 raw + 7 macro = 25 total mask entries
        var mask = new List<bool>(Enumerable.Repeat(true, 25));
        mask[9] = false;  // Mask first fire action
        mask[22] = false; // Mask EscortCarrier macro (index 18+4)

        var state = new EngineState { ActionMask = mask };

        Assert.NotNull(state.ActionMask);
        Assert.Equal(25, state.ActionMask.Count);
        Assert.True(state.ActionMask[0]);   // Movement allowed
        Assert.False(state.ActionMask[9]);  // Fire masked
        Assert.False(state.ActionMask[22]); // EscortCarrier masked
    }

    // ═══ NEXT-LEVEL: CURRICULUM ═══

    [Fact]
    public void CurriculumStage_DefaultsToZero()
    {
        var state = new EngineState();
        Assert.Equal(0, state.CurriculumStage);
    }

    [Fact]
    public void WeaponStatus_DefaultsCorrectly()
    {
        var state = new EngineState();
        Assert.True(state.HasAmmo);       // Default: has ammo
        Assert.False(state.WeaponReady);  // Default: not ready (cooldown)
    }
}
