using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Performance;

namespace Engine.ECS.Systems;

/// <summary>
/// Neural Swarm Intelligence — unified "Overmind" for all enemies.
/// Evaluates global battlefield state and issues high-level directives to squads.
/// Individual agents get bonus rewards for following Overmind orders. 🧠👻
/// </summary>
public class OvermindSystem : ISystem
{
    private readonly World _world;
    private readonly SimdSpatialHash _battlefieldHash = new SimdSpatialHash(50f);
    private float _evaluationTimer = 0;
    private const float EVALUATION_INTERVAL = 1.0f; // 1 Hz strategic evaluation
    
    // Global battlefield assessment
    public OvermindDirective CurrentDirective { get; private set; } = OvermindDirective.Balanced;
    public float EnemyStrengthRatio { get; private set; } = 0.5f;
    public Vector3 HighestThreatPosition { get; private set; }
    public Vector3 WeakestFlankPosition { get; private set; }

    public OvermindSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _evaluationTimer += dt;
        if (_evaluationTimer < EVALUATION_INTERVAL) return;
        _evaluationTimer = 0;

        // Assess battlefield
        int enemyCount = 0, allyCount = 0;
        float enemyTotalHP = 0, allyTotalHP = 0;
        Vector3 enemyCentroid = Vector3.Zero;
        Vector3 allyCentroid = Vector3.Zero;
        Vector3 highestDensityPos = Vector3.Zero;
        float highestDensity = 0;

        var assessQuery = new QueryDescription().WithAll<Transform, Health, Faction>();
        _world.Query(in assessQuery, (ref Transform t, ref Health h, ref Faction f) =>
        {
            if (h.IsDead) return;
            if (f.Type == FactionType.Enemy || f.Type == FactionType.Red)
            {
                enemyCount++;
                enemyTotalHP += h.Current;
                enemyCentroid += t.Position;
            }
            else
            {
                allyCount++;
                allyTotalHP += h.Current;
                allyCentroid += t.Position;
            }
        });

        if (enemyCount > 0) enemyCentroid /= enemyCount;
        if (allyCount > 0) allyCentroid /= allyCount;

        float totalHP = enemyTotalHP + allyTotalHP;
        EnemyStrengthRatio = totalHP > 0 ? enemyTotalHP / totalHP : 0.5f;
        HighestThreatPosition = allyCount > 0 ? allyCentroid : Vector3.Zero;

        // Determine strategic directive
        if (EnemyStrengthRatio > 0.6f)
        {
            // Enemies are strong — push aggressively
            CurrentDirective = OvermindDirective.AllOutAttack;
        }
        else if (EnemyStrengthRatio < 0.3f)
        {
            // Enemies are weakened — consolidate and defend
            CurrentDirective = OvermindDirective.Defensive;
        }
        else if (enemyCount > allyCount * 2)
        {
            // Outnumber allies — exploit with flanking
            CurrentDirective = OvermindDirective.Flank;
        }
        else
        {
            CurrentDirective = OvermindDirective.Balanced;
        }

        // Apply directives to squads
        ApplyDirectivesToSquads();
    }

    private void ApplyDirectivesToSquads()
    {
        var squadQuery = new QueryDescription().WithAll<SquadComponent, Enemy>();
        _world.Query(in squadQuery, (ref SquadComponent sq) =>
        {
            if (sq.SquadId < 0) return;

            switch (CurrentDirective)
            {
                case OvermindDirective.AllOutAttack:
                    sq.CurrentManeuver = SquadManeuver.Converge;
                    break;
                case OvermindDirective.Defensive:
                    sq.CurrentManeuver = SquadManeuver.OrbitalSurround;
                    break;
                case OvermindDirective.Flank:
                    sq.CurrentManeuver = sq.Role == SquadRole.Flanker 
                        ? SquadManeuver.Flanking 
                        : SquadManeuver.OrbitalSurround;
                    break;
                case OvermindDirective.Balanced:
                default:
                    // Let squads keep their current maneuver
                    break;
            }
        });
    }
}

public enum OvermindDirective
{
    Balanced,       // Standard tactics
    AllOutAttack,   // All squads converge on targets
    Defensive,      // Hold positions, orbital surround
    Flank,          // Flankers execute flanking, others orbit
    Retreat         // All squads fall back
}
