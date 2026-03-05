using System;
using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Tracks individual ship subsystem health — hit from weapons can knock out specific systems.
/// Attached alongside ShipComponent on combat ships.
/// </summary>
public struct ShipSubsystems
{
    public float EngineHP;       // 100=full, 0=dead in water → speed halved
    public float WeaponsHP;      // 100=full, 0=can't fire
    public float SteeringHP;     // 100=full, 0=can't turn → turn rate halved
    public float FireControlHP;  // 100=full, 0=random accuracy penalty

    public bool EngineDisabled   => EngineHP <= 0;
    public bool WeaponsDisabled  => WeaponsHP <= 0;
    public bool SteeringDisabled => SteeringHP <= 0;
    public bool FireControlLost  => FireControlHP <= 0;

    /// <summary>Speed multiplier based on engine health (0.5-1.0)</summary>
    public float SpeedFactor => EngineDisabled ? 0.5f : 1.0f - (1.0f - EngineHP / 100f) * 0.3f;

    /// <summary>Turn rate multiplier based on steering health (0.5-1.0)</summary>
    public float TurnFactor => SteeringDisabled ? 0.5f : 1.0f - (1.0f - SteeringHP / 100f) * 0.3f;

    /// <summary>Fire rate multiplier based on weapons health (0.0-1.0)</summary>
    public float FireRateFactor => WeaponsDisabled ? 0.0f : WeaponsHP / 100f;

    /// <summary>Accuracy multiplier based on fire control (0.3-1.0)</summary>
    public float AccuracyFactor => FireControlLost ? 0.3f : 1.0f - (1.0f - FireControlHP / 100f) * 0.5f;

    public static ShipSubsystems FullHealth() => new()
    {
        EngineHP = 100f,
        WeaponsHP = 100f,
        SteeringHP = 100f,
        FireControlHP = 100f
    };

    /// <summary>
    /// Apply damage to a random subsystem. Returns which subsystem was hit.
    /// </summary>
    public string DamageRandomSubsystem(float damage)
    {
        int roll = Random.Shared.Next(4);
        switch (roll)
        {
            case 0:
                EngineHP = MathF.Max(0, EngineHP - damage);
                return "ENGINE";
            case 1:
                WeaponsHP = MathF.Max(0, WeaponsHP - damage);
                return "WEAPONS";
            case 2:
                SteeringHP = MathF.Max(0, SteeringHP - damage);
                return "STEERING";
            default:
                FireControlHP = MathF.Max(0, FireControlHP - damage);
                return "FIRE CONTROL";
        }
    }
}
