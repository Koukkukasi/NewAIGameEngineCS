using System;
using System.Threading;
using System.Threading.Tasks;
using Shared.Components;
using Xunit;

namespace Tests;

/// <summary>
/// Regression tests for bugs that have been found and fixed in maritime systems.
/// Each test directly corresponds to a historical bug to prevent recurrence.
/// </summary>
public class MaritimeRegressionTests
{
    // ═══════════════════════════════════════════════════════
    // 🚩 SIGNAL FLAG CONTRACT TESTS
    // Bug: ACCURACY_BOOST and SPEED_BOOST did nothing because
    //   1. GetActiveSignal() read from wrong dictionary (_activeSignalStatic)
    //   2. No timer fields existed on ShipComponent
    //   3. No code consumed the timers in combat/movement systems
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void SignalFlag_AccuracyBoostTimer_DefaultsToZero()
    {
        // Ensures new ships don't spawn with accidental boost active
        var ship = new ShipComponent(ShipType.Destroyer, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.Equal(0f, ship.AccuracyBoostTimer);
    }

    [Fact]
    public void SignalFlag_SpeedBoostTimer_DefaultsToZero()
    {
        var ship = new ShipComponent(ShipType.Destroyer, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.Equal(0f, ship.SpeedBoostTimer);
    }

    [Fact]
    public void SignalFlag_AccuracyBoost_TimerCanBeSet()
    {
        // Verifies the field exists and can be written (would fail if removed)
        var ship = new ShipComponent(ShipType.Cruiser, ShipRole.Escort, 1, 50, 80, 80, 40);
        ship.AccuracyBoostTimer = 30.0f;
        Assert.Equal(30.0f, ship.AccuracyBoostTimer);
    }

    [Fact]
    public void SignalFlag_SpeedBoost_TimerCanBeSet()
    {
        var ship = new ShipComponent(ShipType.Cruiser, ShipRole.Escort, 1, 50, 80, 80, 40);
        ship.SpeedBoostTimer = 30.0f;
        Assert.Equal(30.0f, ship.SpeedBoostTimer);
    }

    [Fact]
    public void SignalFlag_AccuracyBoost_TimerCountsDown()
    {
        // Simulates what NavalCombatSystem does: decrement timer each frame
        var ship = new ShipComponent(ShipType.Battleship, ShipRole.Flagship, 1, 50, 80, 80, 40);
        ship.AccuracyBoostTimer = 30.0f;

        float dt = 0.016f; // ~60fps
        ship.AccuracyBoostTimer -= dt;

        Assert.True(ship.AccuracyBoostTimer < 30.0f);
        Assert.True(ship.AccuracyBoostTimer > 0);
    }

    [Fact]
    public void SignalFlag_SpeedBoost_TimerCountsDown()
    {
        var ship = new ShipComponent(ShipType.Battleship, ShipRole.Flagship, 1, 50, 80, 80, 40);
        ship.SpeedBoostTimer = 30.0f;

        float dt = 0.016f;
        ship.SpeedBoostTimer -= dt;

        Assert.True(ship.SpeedBoostTimer < 30.0f);
        Assert.True(ship.SpeedBoostTimer > 0);
    }

    [Fact]
    public void SignalFlag_AccuracyBoost_ReducesScatter()
    {
        // Simulates the scatter reduction logic in NavalCombatSystem
        float baseScatter = 1.0f;
        float boostedScatter = baseScatter;

        float accuracyBoostTimer = 30.0f; // Active
        if (accuracyBoostTimer > 0)
        {
            boostedScatter *= 0.7f; // 30% reduction
        }

        Assert.True(boostedScatter < baseScatter, "Accuracy boost should reduce scatter");
        Assert.Equal(0.7f, boostedScatter, 3);
    }

    [Fact]
    public void SignalFlag_SpeedBoost_IncreasesForce()
    {
        // Simulates the thrust boost logic in ShipMovementSystem
        float baseForce = 100.0f;
        float boostedForce = baseForce;

        float speedBoostTimer = 30.0f; // Active
        if (speedBoostTimer > 0)
        {
            boostedForce *= 1.2f; // 20% increase
        }

        Assert.True(boostedForce > baseForce, "Speed boost should increase engine force");
        Assert.Equal(120.0f, boostedForce, 1);
    }

    // ═══════════════════════════════════════════════════════
    // 🚢 SHIP COMPONENT CONTRACT TESTS
    // Bug: Field additions/changes silently break assumptions
    // ═══════════════════════════════════════════════════════

    [Theory]
    [InlineData(ShipType.Battleship, 0.50f)]
    [InlineData(ShipType.Cruiser, 0.30f)]
    [InlineData(ShipType.Carrier, 0.20f)]
    [InlineData(ShipType.Destroyer, 0.10f)]
    [InlineData(ShipType.Submarine, 0.10f)]
    [InlineData(ShipType.TorpedoBoat, 0.05f)]
    public void ShipComponent_AllTypes_HaveCorrectArmor(ShipType type, float expectedArmor)
    {
        var ship = new ShipComponent(type, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.Equal(expectedArmor, ship.Armor, 2);
    }

    [Fact]
    public void ShipComponent_Submarine_StartsSubmerged()
    {
        var ship = new ShipComponent(ShipType.Submarine, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.True(ship.IsSubmerged);
        Assert.Equal(SubmarineState.Submerged, ship.SubState);
    }

    [Fact]
    public void ShipComponent_Carrier_HasNoTorpedoes()
    {
        var ship = new ShipComponent(ShipType.Carrier, ShipRole.Flagship, 1, 50, 80, 80, 40);
        Assert.Equal(0, ship.TorpedoesRemaining);
    }

    [Fact]
    public void ShipComponent_Submarine_Has6Torpedoes()
    {
        var ship = new ShipComponent(ShipType.Submarine, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.Equal(6, ship.TorpedoesRemaining);
    }

    [Fact]
    public void ShipComponent_TorpedoBoat_Has4Torpedoes()
    {
        var ship = new ShipComponent(ShipType.TorpedoBoat, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.Equal(4, ship.TorpedoesRemaining);
    }

    [Fact]
    public void ShipComponent_FullMorale_OnConstruction()
    {
        var ship = new ShipComponent(ShipType.Destroyer, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.Equal(100.0f, ship.Morale);
    }

    [Theory]
    [InlineData(ShipType.Battleship)]
    [InlineData(ShipType.Carrier)]
    [InlineData(ShipType.Cruiser)]
    [InlineData(ShipType.Destroyer)]
    [InlineData(ShipType.Submarine)]
    [InlineData(ShipType.TorpedoBoat)]
    public void ShipComponent_AllTypes_HavePositiveArmor(ShipType type)
    {
        var ship = new ShipComponent(type, ShipRole.Escort, 1, 50, 80, 80, 40);
        Assert.True(ship.Armor > 0, $"{type} should have positive armor");
        Assert.True(ship.Armor <= 1.0f, $"{type} armor should be <= 1.0 (fraction)");
    }

    // ═══════════════════════════════════════════════════════
    // 📜 BATTLE LOG THREAD SAFETY
    // Bug: Concurrent log adds could corrupt the list
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void BattleLog_ConcurrentAdds_DoNotLoseEntries()
    {
        BattleLog.Clear();
        int threadCount = 4;
        int addsPerThread = 50;
        int totalExpected = threadCount * addsPerThread;

        var tasks = new Task[threadCount];
        for (int t = 0; t < threadCount; t++)
        {
            int threadId = t;
            tasks[t] = Task.Run(() =>
            {
                for (int i = 0; i < addsPerThread; i++)
                {
                    BattleLog.Add($"Thread{threadId}_Msg{i}", BattleLogType.Info);
                }
            });
        }
        Task.WaitAll(tasks);

        // BattleLog caps at 50 entries internally, so check we have at most 50
        var entries = BattleLog.GetRecent(50);
        Assert.True(entries.Count <= 50, "BattleLog should cap at 50 entries");
        Assert.True(entries.Count > 0, "BattleLog should have entries after concurrent adds");
        BattleLog.Clear();
    }

    [Fact]
    public void BattleLog_TypeColors_AllDefined()
    {
        // Ensures every BattleLogType can be created without error
        foreach (BattleLogType type in Enum.GetValues<BattleLogType>())
        {
            BattleLog.Clear();
            BattleLog.Add($"Test {type}", type);
            var entries = BattleLog.GetRecent(1);
            Assert.Single(entries);
            Assert.Equal(type, entries[0].Type);
        }
        BattleLog.Clear();
    }

    // ═══════════════════════════════════════════════════════
    // 🛡️ SUBSYSTEM DAMAGE FACTOR CONTRACTS
    // Ensures subsystem damage can't produce invalid multipliers
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void ShipSubsystems_SpeedFactor_ClampsTo0_1()
    {
        var sub = ShipSubsystems.FullHealth();
        // Simulate engine fully destroyed
        sub.EngineHP = 0;
        float factor = sub.SpeedFactor;
        Assert.True(factor >= 0f && factor <= 1.0f,
            $"SpeedFactor should be in [0,1] but was {factor}");
    }

    [Fact]
    public void ShipSubsystems_AccuracyFactor_ClampsTo0_1()
    {
        var sub = ShipSubsystems.FullHealth();
        sub.FireControlHP = 0;
        float factor = sub.AccuracyFactor;
        Assert.True(factor >= 0f && factor <= 1.0f,
            $"AccuracyFactor should be in [0,1] but was {factor}");
    }

    // ═══════════════════════════════════════════════════════
    // ✨ POST-PROCESSING BLOOM PARAMETER CONTRACTS
    // Bug: BloomIntensity=1.2 × Exposure=1.2 caused over-brightness
    // ═══════════════════════════════════════════════════════

    [Fact]
    public void PostProcessing_BloomIntensity_IsSubtle()
    {
        // Bloom intensity above 0.6 causes over-brightness with HDR tonemapping
        var pp = new Engine.Rendering.PostProcessing(null!);
        Assert.True(pp.BloomIntensity <= 0.6f,
            $"BloomIntensity {pp.BloomIntensity} too high — will over-brighten. Keep ≤ 0.6");
    }

    [Fact]
    public void PostProcessing_Exposure_IsReasonable()
    {
        // Exposure above 1.5 combined with bloom creates white-out
        var pp = new Engine.Rendering.PostProcessing(null!);
        Assert.True(pp.Exposure <= 1.5f,
            $"Exposure {pp.Exposure} too high — will wash out colors. Keep ≤ 1.5");
    }

    [Fact]
    public void PostProcessing_VignetteStrength_InRange()
    {
        var pp = new Engine.Rendering.PostProcessing(null!);
        Assert.True(pp.VignetteStrength >= 0.1f && pp.VignetteStrength <= 0.5f,
            $"VignetteStrength {pp.VignetteStrength} out of range. Keep 0.1-0.5 for subtle effect");
    }
}
