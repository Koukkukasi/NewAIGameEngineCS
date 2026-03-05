using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Performance;

namespace Engine.ECS.Systems;

/// <summary>
/// Squad coordination system for pack hunting AI.
/// Manages squad assignment, maneuver execution, and cooperative tactics.
/// Converts maritime formation concepts into land-based pack hunting. 🐺
/// </summary>
public class SquadSystem : ISystem
{
    private readonly World _world;
    private readonly SimdSpatialHash _squadSpatialHash = new SimdSpatialHash(30f);
    private float _assignmentTimer = 0;
    private const float ASSIGNMENT_INTERVAL = 2.0f;
    private const int MAX_SQUAD_SIZE = 4;
    private const float OPTIMAL_ORBIT_RADIUS = 15.0f;
    private const float ORBIT_SPEED = 1.2f;
    private int _nextSquadId = 1;

    public SquadSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _assignmentTimer += dt;

        // Periodic squad assignment — group nearby unassigned agents 🐺
        if (_assignmentTimer >= ASSIGNMENT_INTERVAL)
        {
            _assignmentTimer = 0;
            AssignSquads();
        }

        // Execute maneuvers for all squad members
        var squadQuery = new QueryDescription().WithAll<SquadComponent, Transform, AIPath, Health, Enemy>();
        _world.Query(in squadQuery, (Entity self, ref SquadComponent squad, ref Transform t, ref AIPath path, ref Health h, ref Enemy enemy) =>
        {
            if (squad.SquadId < 0) return;
            squad.ManeuverTimer += dt;

            // Find squad target
            Vector3 targetPos = Vector3.Zero;
            bool hasTarget = false;

            if (squad.SharedTargetId >= 0)
            {
                int sharedTargetId = squad.SharedTargetId; // Local copy for lambda capture
                var targetQuery = new QueryDescription().WithAll<Transform, Health, Faction>();
                _world.Query(in targetQuery, (Entity te, ref Transform tt, ref Health th, ref Faction tf) =>
                {
                    if (te.Id == sharedTargetId && !th.IsDead)
                    {
                        targetPos = tt.Position;
                        hasTarget = true;
                    }
                });
            }

            if (!hasTarget) return;

            // Check squad health for pack retreat
            float squadHealthRatio = GetSquadHealthRatio(squad.SquadId);
            if (squadHealthRatio < squad.RetreatThreshold)
            {
                squad.CurrentManeuver = SquadManeuver.PackRetreat;
            }

            switch (squad.CurrentManeuver)
            {
                case SquadManeuver.OrbitalSurround:
                    ExecuteOrbitalSurround(ref squad, ref t, ref path, targetPos, dt);
                    break;

                case SquadManeuver.Flanking:
                    ExecuteFlanking(ref squad, ref t, ref path, targetPos, dt);
                    break;

                case SquadManeuver.PackRetreat:
                    ExecutePackRetreat(ref squad, ref t, ref path, targetPos, dt);
                    break;

                case SquadManeuver.Converge:
                    path.TargetPosition = targetPos;
                    path.NeedsRecalculation = true;
                    break;
            }
        });
    }

    private void AssignSquads()
    {
        // Collect unassigned enemies
        var unassigned = new List<(Entity Ent, Vector3 Pos)>();
        var assignQuery = new QueryDescription().WithAll<SquadComponent, Transform, Enemy, Health>();
        _world.Query(in assignQuery, (Entity e, ref SquadComponent sq, ref Transform t, ref Health h) =>
        {
            if (sq.SquadId < 0 && !h.IsDead)
                unassigned.Add((e, t.Position));
        });

        // Group nearby unassigned into squads
        var assigned = new HashSet<int>();
        for (int i = 0; i < unassigned.Count; i++)
        {
            if (assigned.Contains(i)) continue;

            var leader = unassigned[i];
            int squadId = _nextSquadId++;
            var members = new List<int> { i };
            assigned.Add(i);

            for (int j = i + 1; j < unassigned.Count && members.Count < MAX_SQUAD_SIZE; j++)
            {
                if (assigned.Contains(j)) continue;
                if (Vector3.Distance(leader.Pos, unassigned[j].Pos) < 40.0f)
                {
                    members.Add(j);
                    assigned.Add(j);
                }
            }

            if (members.Count < 2) continue; // Need at least 2 for a squad

            // Assign roles
            for (int m = 0; m < members.Count; m++)
            {
                if (!_world.IsAlive(unassigned[members[m]].Ent)) continue;
                ref var sq = ref _world.Get<SquadComponent>(unassigned[members[m]].Ent);
                sq.SquadId = squadId;
                sq.SlotIndex = m;
                sq.OrbitAngle = (MathF.PI * 2f / members.Count) * m;
                sq.CurrentManeuver = SquadManeuver.OrbitalSurround; // Default maneuver

                if (m == 0) sq.Role = SquadRole.Leader;
                else if (m <= members.Count / 2) sq.Role = SquadRole.Flanker;
                else sq.Role = SquadRole.Support;
            }
        }
    }

    /// <summary>
    /// Orbital Surround: agents distribute around target at optimal range, circle-strafing. 🔄
    /// </summary>
    private void ExecuteOrbitalSurround(ref SquadComponent squad, ref Transform t, ref AIPath path, Vector3 target, float dt)
    {
        squad.OrbitAngle += ORBIT_SPEED * dt;
        if (squad.OrbitAngle > MathF.PI * 2f) squad.OrbitAngle -= MathF.PI * 2f;

        float radius = OPTIMAL_ORBIT_RADIUS + squad.SlotIndex * 3.0f;
        Vector3 orbitPos = target + new Vector3(
            MathF.Cos(squad.OrbitAngle) * radius,
            0,
            MathF.Sin(squad.OrbitAngle) * radius
        );

        path.TargetPosition = orbitPos;
        path.NeedsRecalculation = true;
    }

    /// <summary>
    /// Flanking: use cross-product to compute perpendicular escape vector, get behind target. 🗡️
    /// </summary>
    private void ExecuteFlanking(ref SquadComponent squad, ref Transform t, ref AIPath path, Vector3 target, float dt)
    {
        Vector3 toTarget = target - t.Position;
        if (toTarget.LengthSquared() < 0.01f) return;

        Vector3 dir = Vector3.Normalize(toTarget);
        Vector3 flankDir = Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));

        // Alternate sides based on slot index
        if (squad.SlotIndex % 2 == 1) flankDir = -flankDir;

        // Move to flank position (behind and to the side of target)
        Vector3 flankPos = target - dir * 8.0f + flankDir * 12.0f;
        path.TargetPosition = flankPos;
        path.NeedsRecalculation = true;
    }

    /// <summary>
    /// Pack Retreat: coordinated fallback when squad HP is too low. 🏃
    /// </summary>
    private void ExecutePackRetreat(ref SquadComponent squad, ref Transform t, ref AIPath path, Vector3 threat, float dt)
    {
        Vector3 awayFromThreat = t.Position - threat;
        if (awayFromThreat.LengthSquared() < 0.01f) awayFromThreat = Vector3.UnitZ;
        awayFromThreat = Vector3.Normalize(awayFromThreat);

        // Spread out during retreat to avoid being caught in AoE
        Vector3 spread = Vector3.Cross(awayFromThreat, Vector3.UnitY) * (squad.SlotIndex - 1) * 5.0f;
        path.TargetPosition = t.Position + awayFromThreat * 25.0f + spread;
        path.NeedsRecalculation = true;

        // Exit retreat after 5 seconds
        if (squad.ManeuverTimer > 5.0f)
        {
            squad.CurrentManeuver = SquadManeuver.OrbitalSurround;
            squad.ManeuverTimer = 0;
        }
    }

    private float GetSquadHealthRatio(int squadId)
    {
        float totalHealth = 0;
        float totalMaxHealth = 0;
        var query = new QueryDescription().WithAll<SquadComponent, Health>();
        _world.Query(in query, (ref SquadComponent sq, ref Health h) =>
        {
            if (sq.SquadId == squadId)
            {
                totalHealth += h.Current;
                totalMaxHealth += h.Max;
            }
        });
        return totalMaxHealth > 0 ? totalHealth / totalMaxHealth : 1.0f;
    }
}
