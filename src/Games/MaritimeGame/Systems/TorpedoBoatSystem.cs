using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// TorpedoBoatSystem — Controls high-speed torpedo boat attack runs.
    /// Phase-based AI: Patrol → Approach → Launch → Retreat (with smoke screen).
    /// </summary>
    public class TorpedoBoatSystem : ISystem
    {
        private readonly World _world;
        private readonly QueryDescription _tbQuery;
        private readonly QueryDescription _targetQuery;

        private const float APPROACH_RANGE = 2000.0f;   // Start attack run when enemy in range
        private const float LAUNCH_RANGE = 800.0f;      // Fire torpedoes at this range
        private const float RETREAT_DISTANCE = 2500.0f;  // Retreat this far before returning to patrol
        private const float MAX_SPEED_BOOST = 1.5f;     // Speed multiplier during attack run
        private const float ATTACK_COOLDOWN = 30.0f;    // Seconds between attack runs
        private const float ZIGZAG_FREQ = 2.0f;         // Zigzag frequency during retreat
        private const float ZIGZAG_AMP = 300.0f;        // Zigzag amplitude

        public TorpedoBoatSystem(World world)
        {
            _world = world;
            _tbQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health, Weapon, AIBehavior, Faction>();
            _targetQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
        }

        public void Update(float dt)
        {
            var tbQuery = _tbQuery;
            _world.Query(in tbQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h,
                ref Weapon w, ref AIBehavior ai, ref Faction faction) =>
            {
                if (ship.Type != ShipType.TorpedoBoat) return;
                if (ship.IsSinking || h.IsDead) return;

                // Tick cooldown
                if (ship.AttackCooldown > 0) ship.AttackCooldown -= dt;

                switch (ship.TBState)
                {
                    case TorpedoBoatState.Patrolling:
                        UpdatePatrolling(ref ship, ref t, ref ai, dt);
                        break;
                    case TorpedoBoatState.Approaching:
                        UpdateApproaching(ref ship, ref t, ref h, ref ai, ref w, dt);
                        break;
                    case TorpedoBoatState.Launching:
                        UpdateLaunching(ref ship, ref t, ref ai, ref w, dt);
                        break;
                    case TorpedoBoatState.Retreating:
                        UpdateRetreating(ref ship, ref t, ref ai, dt);
                        break;
                }
            });
        }

        private void UpdatePatrolling(ref ShipComponent ship, ref Transform t, ref AIBehavior ai, float dt)
        {
            // Patrol near fleet, waiting for opportunity
            if (ship.AttackCooldown > 0 || ship.TorpedoesRemaining <= 0) return;

            // Scan for enemy targets
            (Vector3 targetPos, float dist, Entity targetEntity) = FindBestTarget(t.Position, ship.FleetId);
            if (dist < APPROACH_RANGE)
            {
                ship.TBState = TorpedoBoatState.Approaching;
                ship.TargetShipEntity = targetEntity;
                ai.IsInFormation = false; // Break formation for attack run

                // Removed: Console output for torpedo boat attack run (perf)
                BattleLog.Add($"🚤 {FleetHelper.GetFleetLabel(ship.FleetId)} Torpedo Boat: ATTACK RUN!", BattleLogType.Status);
            }
        }

        private void UpdateApproaching(ref ShipComponent ship, ref Transform t, ref Health h, ref AIBehavior ai, ref Weapon w, float dt)
        {
            // High-speed approach toward target
            if (!_world.IsAlive(ship.TargetShipEntity))
            {
                // Target destroyed — return to patrol
                ship.TBState = TorpedoBoatState.Patrolling;
                ai.IsInFormation = true;
                return;
            }

            // Get target position
            var targetT = _world.Get<Transform>(ship.TargetShipEntity);
            float dist = Vector3.Distance(t.Position, targetT.Position);

            // Set formation target toward the enemy (overrides normal formation)
            Vector3 dirToTarget = Vector3.Normalize(targetT.Position - t.Position);
            ai.FormationTarget = targetT.Position - dirToTarget * (LAUNCH_RANGE * 0.8f);
            ai.HasFormationTarget = true;

            // 💨 EARLY SMOKE: Deploy smoke during approach if taking damage
            if (!ship.IsDeployingSmoke && ship.SmokeCooldown <= 0 && h.Current < h.Max * 0.80f)
            {
                ship.IsDeployingSmoke = true;
                ship.SmokeDuration = 5.0f; // Shorter smoke during approach
            }

            if (dist <= LAUNCH_RANGE)
            {
                ship.TBState = TorpedoBoatState.Launching;
                // Removed: Console output for torpedo launch (perf)
            }
        }

        private void UpdateLaunching(ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Weapon w, float dt)
        {
            // Fire torpedo salvo (weapon cooldown handled by NavalCombatSystem)
            if (ship.TorpedoesRemaining > 0)
            {
                ship.TorpedoesRemaining--;
                w.Cooldown = 0; // Force immediate fire

                BattleLog.Add($"🐟 {FleetHelper.GetFleetLabel(ship.FleetId)} TB torpedo launched! ({ship.TorpedoesRemaining} remaining)", BattleLogType.Hit);
            }

            // Immediately begin retreat
            ship.TBState = TorpedoBoatState.Retreating;
            ship.IsDeployingSmoke = true;
            ship.SmokeDuration = 8.0f;
            ship.SmokeCooldown = ATTACK_COOLDOWN;

            // Removed: Console output for smoke retreat (perf)
        }

        private void UpdateRetreating(ref ShipComponent ship, ref Transform t, ref AIBehavior ai, float dt)
        {
            // Zigzag retreat toward own fleet origin
            Vector3 retreatDir = FleetHelper.IsRedSide(ship.FleetId) ? -Vector3.UnitZ : Vector3.UnitZ;

            // Add zigzag
            float zigzag = MathF.Sin(ship.AttackCooldown * ZIGZAG_FREQ) * ZIGZAG_AMP;
            Vector3 retreatTarget = t.Position + retreatDir * 1000.0f + Vector3.UnitX * zigzag;
            ai.FormationTarget = retreatTarget;
            ai.HasFormationTarget = true;

            // Smoke duration tick
            ship.SmokeDuration -= dt;
            if (ship.SmokeDuration <= 0)
            {
                ship.IsDeployingSmoke = false;
            }

            // Check if far enough away to return to patrol
            (_, float nearestEnemyDist, _) = FindBestTarget(t.Position, ship.FleetId);
            if (nearestEnemyDist > RETREAT_DISTANCE)
            {
                ship.TBState = TorpedoBoatState.Patrolling;
                ship.AttackCooldown = ATTACK_COOLDOWN;
                ai.IsInFormation = true;
                ai.HasFormationTarget = false;

                // Removed: Console output for return to fleet (perf)
            }
        }

        /// <summary>
        /// Find the best torpedo target — prefer large slow ships (carriers, battleships)
        /// </summary>
        private (Vector3 pos, float dist, Entity entity) FindBestTarget(Vector3 myPos, int myFleetId)
        {
            float bestScore = float.MaxValue;
            Vector3 bestPos = myPos;
            Entity bestEntity = Entity.Null;
            float bestDist = float.MaxValue;

            var query = _targetQuery;
            _world.Query(in query, (Entity e, ref ShipComponent enemy, ref Transform et, ref Health eh) =>
            {
                if (FleetHelper.IsAllied(myFleetId, enemy.FleetId)) return;
                if (enemy.IsSinking || eh.IsDead) return;
                if (enemy.IsSubmerged) return;

                float dist = Vector3.Distance(myPos, et.Position);

                // Priority: Carriers > Battleships > Cruisers > others
                float typePriority = enemy.Type switch
                {
                    ShipType.Carrier => 0.5f,    // High-value target
                    ShipType.Battleship => 0.7f,
                    ShipType.Cruiser => 1.0f,
                    _ => 1.5f
                };

                float score = dist * typePriority;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestPos = et.Position;
                    bestDist = dist;
                    bestEntity = e;
                }
            });

            return (bestPos, bestDist, bestEntity);
        }
    }
}
