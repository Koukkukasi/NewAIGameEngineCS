using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// SubmarineSystem — Controls submarine dive/surface cycles, stealth, and torpedo ambush AI.
    /// Drives ShipComponent.SubState, IsSubmerged, SubmergedAlpha, and integrates with rendering.
    /// </summary>
    public class SubmarineSystem : ISystem
    {
        private readonly World _world;
        private float _totalTime = 0;
        // Timing constants
        private const float DIVE_DURATION = 3.0f;       // Seconds to fully submerge
        private const float SURFACE_DURATION = 4.0f;    // Seconds to reach periscope depth
        private const float TORPEDO_RANGE = 1200.0f;    // Range to begin torpedo run
        private const float LAUNCH_RANGE = 800.0f;      // Fire torpedoes at this range
        private const float SONAR_RANGE = 2000.0f;       // Destroyer sonar detection radius (wide net)
        private const float PERISCOPE_ALPHA = 1.0f;    // Fully visible
        private const float SUBMERGED_ALPHA = 1.0f;    // Fully visible
        private const float SURFACED_ALPHA = 1.0f;      // Fully visible

        // 🐺 WOLF PACK — shared target coordinates per fleet
        // First sub to sight enemy broadcasts target; others converge
        private static Vector3 _redWolfPackTarget = Vector3.Zero;
        private static Vector3 _blueWolfPackTarget = Vector3.Zero;
        private static float _redWolfPackAge = 999f;  // Seconds since last target update
        private static float _blueWolfPackAge = 999f;
        private const float WOLFPACK_STALE_TIME = 30f; // Target becomes stale after 30s

        private readonly QueryDescription _subQuery;
        private readonly QueryDescription _enemyQuery;
        private readonly QueryDescription _sonarDDQuery;

        public SubmarineSystem(World world)
        {
            _world = world;
            _subQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health, Weapon, MeshRenderer, Faction>();
            _enemyQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _sonarDDQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
        }

        public void Update(float dt)
        {
            _totalTime += dt;
            // Age wolf pack target intel
            _redWolfPackAge += dt;
            _blueWolfPackAge += dt;

            var subQuery = _subQuery;
            _world.Query(in subQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h,
                ref Weapon w, ref MeshRenderer mr, ref Faction faction) =>
            {
                if (ship.Type != ShipType.Submarine) return;
                if (ship.IsSinking || h.IsDead) return;

                // === STATE MACHINE ===
                switch (ship.SubState)
                {
                    case SubmarineState.Submerged:
                        UpdateSubmerged(ref ship, ref t, ref w, ref mr, dt);
                        break;
                    case SubmarineState.Surfacing:
                        UpdateSurfacing(ref ship, ref mr, dt);
                        break;
                    case SubmarineState.PeriscopeDepth:
                        UpdatePeriscopeDepth(ref ship, ref t, ref w, ref mr, faction.Type, dt);
                        break;
                    case SubmarineState.CrashDiving:
                        UpdateCrashDiving(ref ship, ref mr, dt);
                        break;
                    case SubmarineState.Surfaced:
                        UpdateSurfaced(ref ship, ref t, ref mr, dt);
                        break;
                }

                // === RENDER ALPHA (fade effect) ===
                float targetAlpha = ship.SubState switch
                {
                    SubmarineState.Submerged => SUBMERGED_ALPHA,
                    SubmarineState.PeriscopeDepth => PERISCOPE_ALPHA,
                    SubmarineState.Surfaced => SURFACED_ALPHA,
                    SubmarineState.CrashDiving => MathF.Max(SUBMERGED_ALPHA, ship.SubmergedAlpha - dt * 0.5f),
                    SubmarineState.Surfacing => MathF.Min(PERISCOPE_ALPHA, ship.SubmergedAlpha + dt * 0.3f),
                    _ => SURFACED_ALPHA
                };
                ship.SubmergedAlpha = targetAlpha;
                ship.IsSubmerged = ship.SubState == SubmarineState.Submerged || ship.SubState == SubmarineState.CrashDiving;

                // Apply alpha to mesh renderer
                mr.Color = new Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, ship.SubmergedAlpha);
            });

            // === DESTROYER SONAR DETECTION ===
            ProcessSonarDetection(dt);
        }

        private void UpdateSubmerged(ref ShipComponent ship, ref Transform t, ref Weapon w, ref MeshRenderer mr, float dt)
        {
            // Keep sub just below surface
            t.Position = new Vector3(t.Position.X, 0f, t.Position.Z);

            // Find nearest enemy
            Vector3 nearestEnemyPos = FindNearestEnemyPosition(t.Position, ship.FleetId);
            float nearestEnemyDist = Vector3.Distance(t.Position, nearestEnemyPos);
            
            // If no enemy found (returned Zero), head toward enemy side of map
            bool hasTarget = nearestEnemyPos != Vector3.Zero;
            if (!hasTarget)
            {
                // Red fleets move +Z, Blue fleets move -Z (toward each other)
                float moveDir = FleetHelper.IsRedSide(ship.FleetId) ? 1.0f : -1.0f;
                nearestEnemyPos = t.Position + new Vector3(0, 0, moveDir * 5000.0f);
                nearestEnemyDist = 5000.0f;
            }

            // MOVE toward target
            Vector3 toEnemy = nearestEnemyPos - t.Position;
            toEnemy.Y = 0;
            if (toEnemy.LengthSquared() > 1.0f)
            {
                Vector3 dir = Vector3.Normalize(toEnemy);
                float subSpeed = 160.0f;
                t.Position += dir * subSpeed * dt;
                t.Position = new Vector3(t.Position.X, 0f, t.Position.Z);
                
                // Face movement direction
                if (dir.LengthSquared() > 0.01f)
                {
                    float yaw = MathF.Atan2(dir.X, dir.Z);
                    t.Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0);
                }
            }

            // Debug: log sub state every 5 seconds
            if (((int)(_totalTime * 10)) % 50 == 0)
            {
                BattleLog.Add($"🌊 {FleetHelper.GetFleetLabel(ship.FleetId)} SS: {(hasTarget ? $"tracking enemy {nearestEnemyDist:F0}m" : "searching...")} Torps:{ship.TorpedoesRemaining}", BattleLogType.Stealth);
            }

            // Surface to fire when enemy within torpedo range
            if (hasTarget && nearestEnemyDist < TORPEDO_RANGE && ship.TorpedoesRemaining > 0)
            {
                ship.SubState = SubmarineState.Surfacing;
                ship.SubmergeTimer = SURFACE_DURATION;
                BroadcastWolfPackTarget(ship.FleetId, nearestEnemyPos);
            }
        }

        /// <summary>
        /// Find position of nearest enemy ship (for approach movement)
        /// </summary>
        private Vector3 FindNearestEnemyPosition(Vector3 pos, int myFleetId)
        {
            float nearest = float.MaxValue;
            Vector3 nearestPos = Vector3.Zero; // Return Zero if no enemy found
            bool found = false;
            _world.Query(in _enemyQuery, (ref ShipComponent enemy, ref Transform et, ref Health eh) =>
            {
                if (FleetHelper.IsAllied(myFleetId, enemy.FleetId)) return;
                if (enemy.IsSinking || eh.IsDead) return;
                if (enemy.Type == ShipType.Submarine && enemy.IsSubmerged) return;

                float dist = Vector3.Distance(pos, et.Position);
                if (dist < nearest)
                {
                    nearest = dist;
                    nearestPos = et.Position;
                    found = true;
                }
            });
            // If no enemies found, return a position very far ahead (toward center) to keep sub moving
            if (!found)
            {
                return new Vector3(0, 0, 0); // Sub will use wolf pack or move toward map center
            }
            return nearestPos;
        }

        private void UpdateSurfacing(ref ShipComponent ship, ref MeshRenderer mr, float dt)
        {
            ship.SubmergeTimer -= dt;
            float progress = 1.0f - (ship.SubmergeTimer / SURFACE_DURATION);
            ship.SubmergedAlpha = MathF.Min(PERISCOPE_ALPHA, SUBMERGED_ALPHA + progress * (PERISCOPE_ALPHA - SUBMERGED_ALPHA));

            if (ship.SubmergeTimer <= 0)
            {
                ship.SubState = SubmarineState.PeriscopeDepth;
                // Removed: Console output for periscope depth (perf)
            }
        }

        private void UpdatePeriscopeDepth(ref ShipComponent ship, ref Transform t, ref Weapon w, ref MeshRenderer mr, FactionType faction, float dt)
        {
            // At periscope depth: can fire torpedoes
            t.Position = new Vector3(t.Position.X, -2.0f, t.Position.Z);

            // Check for targets in launch range
            float nearestDist = FindNearestEnemyDistance(t.Position, ship.FleetId);

            if (nearestDist < LAUNCH_RANGE && ship.TorpedoesRemaining > 0 && w.Cooldown <= 0)
            {
                // FIRE TORPEDOES
                ship.TorpedoesRemaining--;
                w.Cooldown = w.FireRate; // Reset weapon cooldown

                BattleLog.Add($"🐟 {FleetHelper.GetFleetLabel(ship.FleetId)} Submarine fires torpedo! ({ship.TorpedoesRemaining} remaining)", BattleLogType.Hit);
                // Removed: Console output for torpedo fire (perf)

                // After firing, crash dive if low on torpedoes or under threat
                if (ship.TorpedoesRemaining <= 0)
                {
                    ship.SubState = SubmarineState.CrashDiving;
                    ship.SubmergeTimer = DIVE_DURATION;
                    // Removed: Console output for crash diving (perf)
                }
            }
            else if (nearestDist > TORPEDO_RANGE * 1.5f)
            {
                // Target moved away — crash dive and reposition
                ship.SubState = SubmarineState.CrashDiving;
                ship.SubmergeTimer = DIVE_DURATION;
            }

            // Weapon cooldown tick
            if (w.Cooldown > 0) w.Cooldown -= dt;
        }

        private void UpdateCrashDiving(ref ShipComponent ship, ref MeshRenderer mr, float dt)
        {
            ship.SubmergeTimer -= dt;
            float progress = 1.0f - (ship.SubmergeTimer / DIVE_DURATION);
            ship.SubmergedAlpha = MathF.Max(SUBMERGED_ALPHA, PERISCOPE_ALPHA - progress * (PERISCOPE_ALPHA - SUBMERGED_ALPHA));

            if (ship.SubmergeTimer <= 0)
            {
                ship.SubState = SubmarineState.Submerged;
                ship.SubmergeTimer = 15.0f + Random.Shared.NextSingle() * 10.0f; // Stay submerged 15-25s
                // Removed: Console output for submerge complete (perf)
            }
        }

        private void UpdateSurfaced(ref ShipComponent ship, ref Transform t, ref MeshRenderer mr, float dt)
        {
            // Surfaced (unusual for subs — only when forced or no torpedoes)
            t.Position = new Vector3(t.Position.X, 0, t.Position.Z);

            // If has torpedoes, dive back down
            if (ship.TorpedoesRemaining > 0)
            {
                ship.SubState = SubmarineState.CrashDiving;
                ship.SubmergeTimer = DIVE_DURATION;
            }
        }

        /// <summary>
        /// Destroyers with Screening role detect submerged subs via sonar
        /// </summary>
        private void ProcessSonarDetection(float dt)
        {
            var ddQuery = _sonarDDQuery;
            var subQuery = _enemyQuery;

            _world.Query(in ddQuery, (Entity ddE, ref ShipComponent ddShip, ref Transform ddT, ref Health ddH) =>
            {
                if (ddShip.Type != ShipType.Destroyer || ddShip.IsSinking || ddH.IsDead) return;
                if (ddShip.Role != ShipRole.Screening) return;

                Vector3 ddPos = ddT.Position;
                int ddFleetId = ddShip.FleetId;

                _world.Query(in subQuery, (Entity subE, ref ShipComponent subShip, ref Transform subT, ref Health subH) =>
                {
                    if (subShip.Type != ShipType.Submarine) return;
                    if (!subShip.IsSubmerged) return;
                    if (FleetHelper.IsAllied(ddFleetId, subShip.FleetId)) return;

                    float dist = Vector3.Distance(ddPos, subT.Position);
                    if (dist < SONAR_RANGE)
                    {
                        // 💣 DEPTH CHARGE EVASION — sub performs emergency evasion instead of just surfacing
                        if (subShip.SubState == SubmarineState.Submerged)
                        {
                            // Evasion: crash dive deeper + random lateral dodge
                            PerformDepthChargeEvasion(ref subShip, ref subT, ddPos);
                        }
                        else
                        {
                            // Already at periscope/surface — force visible
                            subShip.SubState = SubmarineState.PeriscopeDepth;
                            subShip.IsSubmerged = false;
                            subShip.SubmergedAlpha = PERISCOPE_ALPHA;
                        }

                        // Sonar ping — only log occasionally to avoid spam
                        if (Random.Shared.NextDouble() < dt * 0.1)
                        {
                            BattleLog.Add($"📡 {FleetHelper.GetFleetLabel(ddFleetId)} Destroyer SONAR CONTACT! Enemy sub detected!", BattleLogType.Status);
                        }
                    }
                });
            });
        }

        /// <summary>
        /// Find distance to nearest enemy ship
        /// </summary>
        private float FindNearestEnemyDistance(Vector3 pos, int myFleetId)
        {
            float nearest = float.MaxValue;
            _world.Query(in _enemyQuery, (ref ShipComponent enemy, ref Transform et, ref Health eh) =>
            {
                if (FleetHelper.IsAllied(myFleetId, enemy.FleetId)) return;
                if (enemy.IsSinking || eh.IsDead) return;
                if (enemy.Type == ShipType.Submarine && enemy.IsSubmerged) return; // Can't target submerged subs

                float dist = Vector3.Distance(pos, et.Position);
                if (dist < nearest) nearest = dist;
            });
            return nearest;
        }


        // 🐺 WOLF PACK COORDINATION
        // ═══════════════════════════════════════════════

        /// <summary>Broadcast enemy position to all subs in same fleet</summary>
        private static void BroadcastWolfPackTarget(int fleetId, Vector3 targetPos)
        {
            if (FleetHelper.IsRedSide(fleetId))
            {
                _redWolfPackTarget = targetPos;
                _redWolfPackAge = 0;
            }
            else
            {
                _blueWolfPackTarget = targetPos;
                _blueWolfPackAge = 0;
            }
        }

        /// <summary>Get the current wolf pack target for a fleet (or Zero if stale)</summary>
        private static Vector3 GetWolfPackTarget(int fleetId)
        {
            if (FleetHelper.IsRedSide(fleetId))
                return _redWolfPackAge < WOLFPACK_STALE_TIME ? _redWolfPackTarget : Vector3.Zero;
            else
                return _blueWolfPackAge < WOLFPACK_STALE_TIME ? _blueWolfPackTarget : Vector3.Zero;
        }

        // ═══════════════════════════════════════════════
        // 💣 DEPTH CHARGE EVASION
        // ═══════════════════════════════════════════════

        /// <summary>Emergency evasion when pinged by sonar — lateral dodge + crash dive</summary>
        private static void PerformDepthChargeEvasion(ref ShipComponent sub, ref Transform t, Vector3 destroyerPos)
        {
            // Calculate escape direction: perpendicular to destroyer bearing
            Vector3 awayDir = Vector3.Normalize(t.Position - destroyerPos);
            awayDir.Y = 0;
            if (awayDir.LengthSquared() < 0.01f) awayDir = Vector3.UnitX;
            awayDir = Vector3.Normalize(awayDir);

            // Perpendicular dodge (port or starboard — random)
            Vector3 perpDir = Random.Shared.NextSingle() > 0.5f
                ? new Vector3(-awayDir.Z, 0, awayDir.X)   // Rotate 90° CW
                : new Vector3(awayDir.Z, 0, -awayDir.X);  // Rotate 90° CCW

            // Combined evasion: 60% perpendicular dodge + 40% away from destroyer
            Vector3 evasionDir = Vector3.Normalize(perpDir * 0.6f + awayDir * 0.4f);
            float dodgeDistance = 150f + Random.Shared.NextSingle() * 100f; // 150-250m lateral dodge

            t.Position += evasionDir * dodgeDistance;
            t.Position = new Vector3(t.Position.X, -8.0f, t.Position.Z); // Dive deeper than normal (-8 vs -5)

            // Crash dive to escape sonar
            sub.SubState = SubmarineState.CrashDiving;
            sub.SubmergeTimer = DIVE_DURATION * 0.6f; // Faster emergency dive

            // Removed: Console output for evasion (perf)
        }
    }
}
