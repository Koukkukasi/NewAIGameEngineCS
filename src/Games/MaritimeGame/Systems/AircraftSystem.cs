using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// AircraftSystem — Manages bomber aircraft launched from Aircraft Carriers.
    /// Lifecycle: Launch → Fly to target → Drop bombs → Return to carrier → Despawn
    /// </summary>
    public class AircraftSystem : ISystem
    {
        private World _world;
        private Random _rnd = new Random();

        private const float LAUNCH_INTERVAL = 4.0f;  // Rapid launches
        private const int MAX_AIRCRAFT_PER_CARRIER = 4;
        private const float FLIGHT_ALTITUDE = 80.0f; // Above ships but close to the action
        private const float BOMB_COOLDOWN = 3.0f;
        private const float RETURN_RADIUS = 80.0f;
        private const float LAUNCH_CLIMB_SPEED = 60.0f; // Faster climb

        // Track launch timers per carrier entity ID
        private Dictionary<int, float> _launchTimers = new();

        public AircraftSystem(World world)
        {
            _world = world;
        }

        private float _debugTimer = 0;

        public void Update(float dt)
        {
            // Debug print every 5 seconds
            _debugTimer += dt;
            if (_debugTimer >= 5.0f)
            {
                _debugTimer = 0;
                int carriers = 0;
                int aircraft = 0;
                _world.Query(new QueryDescription().WithAll<ShipComponent, Health>(), (ref ShipComponent s, ref Health h) =>
                {
                    if (s.Type == ShipType.Carrier && !h.IsDead) carriers++;
                });
                _world.Query(new QueryDescription().WithAll<AircraftComponent, Health>(), (ref AircraftComponent ac, ref Health h) =>
                {
                    if (!h.IsDead) aircraft++;
                });
                var msg = $"[{DateTime.Now:HH:mm:ss}] Carriers: {carriers}, Aircraft: {aircraft}, Timers: {_launchTimers.Count}\n";
                System.IO.File.AppendAllText("aircraft_debug.txt", msg);
            }

            // === PHASE 1: CARRIER LAUNCH LOGIC ===
            LaunchAircraft(dt);

            // === PHASE 2: AIRCRAFT STATE MACHINE ===
            UpdateAircraft(dt);
        }

        private void LaunchAircraft(float dt)
        {
            var carrierQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health, Faction>();
            
            // Debug: count carriers found
            int carrierCount = 0;
            _world.Query(in carrierQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref Faction f) =>
            {
                if (ship.Type != ShipType.Carrier) return;
                if (h.IsDead) return;
                carrierCount++;

                // 🔭 FOG OF WAR: Don't launch bombers until scouts have found the enemy!
                int shipFleetId = ship.FleetId;
                bool enemyFound = FleetCommandSystem.EnemyDetected.TryGetValue(shipFleetId, out bool det) && det;
                if (!enemyFound) return; // Wait for scouts to locate the enemy

                int carrierId = e.Id;

                // Initialize timer
                if (!_launchTimers.ContainsKey(carrierId))
                    _launchTimers[carrierId] = 1.0f; // First launch after 1s

                _launchTimers[carrierId] -= dt;
                if (_launchTimers[carrierId] > 0) return;

                // Count active aircraft for this carrier
                int activeCount = 0;
                var acQuery = new QueryDescription().WithAll<AircraftComponent>();
                _world.Query(in acQuery, (ref AircraftComponent ac) =>
                {
                    if (ac.CarrierEntityId == carrierId) activeCount++;
                });

                if (activeCount >= MAX_AIRCRAFT_PER_CARRIER)
                {
                    _launchTimers[carrierId] = 2.0f; // Check again soon
                    return;
                }

                // LAUNCH! ✈️
                // Get carrier's forward direction from its rotation
                Vector3 carrierForward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                carrierForward = Vector3.Normalize(new Vector3(carrierForward.X, 0, carrierForward.Z)); // Keep horizontal
                if (carrierForward.LengthSquared() < 0.01f) carrierForward = Vector3.UnitZ;

                // Spawn at the AFT end of the flight deck — aircraft rolls forward along the runway
                // Carrier is ~265u long, aft deck is ~100u behind center, deck surface at ~15u above waterline
                Vector3 launchPos = t.Position - carrierForward * 80.0f + Vector3.UnitY * 15.0f;
                
                // Alternate aircraft type based on carrier entity ID and launch count
                bool isFighterLaunch = (_launchTimers.Count + carrierId) % 3 == 0; // Every 3rd launch is a fighter
                bool isTorpedoCarrier = !isFighterLaunch && (carrierId % 2 != 0);
                
                if (isFighterLaunch)
                {
                    // FIGHTER ESCORT LAUNCH 🛩️
                    Vector4 fighterColor = f.Type == FactionType.Red
                        ? new Vector4(1.0f, 0.5f, 0.4f, 1.0f)
                        : new Vector4(0.4f, 0.5f, 1.0f, 1.0f);
                    
                    int aircraftFleetId = (f.Type == FactionType.Red) ? 2 : 4;
                    var fighterAc = AircraftComponent.CreateFighter(aircraftFleetId, f.Type, t.Position);
                    fighterAc.CarrierEntityId = carrierId;
                    fighterAc.State = AircraftState.Launching;
                    fighterAc.LaunchDir = carrierForward;
                    fighterAc.CarrierLastPos = t.Position;
                    fighterAc.FlightAltitude = 300.0f; // Lower CAP altitude for carrier fighters
                    
                    _world.Create(
                        new Transform(launchPos) { Scale = new Vector3(2.0f),
                            Rotation = Quaternion.CreateFromRotationMatrix(
                                Matrix4x4.CreateWorld(Vector3.Zero, carrierForward, Vector3.UnitY)) },
                        new MeshRenderer("Assets/Models/aircraft_bomber_v7.glb") { Color = fighterColor, ShaderId = "lit" },
                        fighterAc,
                        new Health(40.0f) // Fighters are tougher
                    );
                    
                    _launchTimers[carrierId] = LAUNCH_INTERVAL;
                    BattleLog.Add($"🛩️ {(f.Type == FactionType.Red ? "RED" : "BLU")} Carrier launched fighter escort!", BattleLogType.Launch);
                    Console.WriteLine($"[AIRCRAFT] 🛩️ Carrier {carrierId} launched FIGHTER! Active: {activeCount + 1}");
                }
                else
                {
                    // BOMBER LAUNCH ✈️
                    string modelPath = isTorpedoCarrier
                        ? "Assets/Models/aircraft_torpedo_bomber_v7.glb"
                        : "Assets/Models/aircraft_bomber_v7.glb";
                    float bomberScale = isTorpedoCarrier ? 3.0f : 2.0f; // Torpedo bomber model is smaller
                    string aircraftName = isTorpedoCarrier ? "torpedo bomber" : "dive bomber";
                    string symbol = isTorpedoCarrier ? "🐟" : "✈️";

                    // Distinct colors: dive bombers = faction color, torpedo bombers = olive-green tint
                    Vector4 aircraftColor;
                    if (isTorpedoCarrier)
                    {
                        aircraftColor = f.Type == FactionType.Red
                            ? new Vector4(0.9f, 0.7f, 0.3f, 1.0f)
                            : new Vector4(0.3f, 0.7f, 0.6f, 1.0f);
                    }
                    else
                    {
                        aircraftColor = f.Type == FactionType.Red
                            ? new Vector4(1.0f, 0.5f, 0.3f, 1.0f)
                            : new Vector4(0.3f, 0.5f, 1.0f, 1.0f);
                    }

                    // Aircraft go on separate fleet: Red aircraft=2, Blue aircraft=4
                    int aircraftFleetId = (f.Type == FactionType.Red) ? 2 : 4;

                    _world.Create(
                        new Transform(launchPos) { Scale = new Vector3(bomberScale),
                            Rotation = Quaternion.CreateFromRotationMatrix(
                                Matrix4x4.CreateWorld(Vector3.Zero, carrierForward, Vector3.UnitY)) },
                        new MeshRenderer(modelPath) { Color = aircraftColor, ShaderId = "lit" },
                        new AircraftComponent(carrierId, aircraftFleetId, f.Type, t.Position, carrierForward, isTorpedoCarrier),
                        new Health(30.0f)
                    );

                    _launchTimers[carrierId] = LAUNCH_INTERVAL;
                    BattleLog.Add($"{symbol} {(f.Type == FactionType.Red ? "RED" : "BLU")} Carrier launched {aircraftName}!", BattleLogType.Launch);
                    Console.WriteLine($"[AIRCRAFT] {symbol} Carrier {carrierId} (Fleet {ship.FleetId}) launched {aircraftName}! Active: {activeCount + 1}");
                }
            });
        }

        private void UpdateAircraft(float dt)
        {
            var destroyList = new List<Entity>();

            var query = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();
            _world.Query(in query, (Entity e, ref AircraftComponent ac, ref Transform t, ref Health h) =>
            {
                if (h.IsDead && ac.State != AircraftState.Crashing)
                {
                    ac.State = AircraftState.Crashing;
                    ac.LaunchTimer = 0; // Reuse as crash timer
                    string acType = ac.IsFighter ? "Fighter" : (ac.IsTorpedoBomber ? "TorpedoBomber" : "DiveBomber");
                    Console.WriteLine($"[AIRCRAFT] CRASH INITIATED: {acType} Entity {e.Id} HP={h.Current}/{h.Max} -> Crashing state!");
                    return;
                }

                switch (ac.State)
                {
                    case AircraftState.Launching:
                        UpdateLaunching(ref ac, ref t, dt);
                        break;
                    case AircraftState.Flying:
                        if (ac.IsFighter)
                            UpdateFighterCAP(e, ref ac, ref t, dt);
                        else
                            UpdateFlying(e, ref ac, ref t, dt);
                        break;
                    case AircraftState.Scouting:
                        UpdateScouting(e, ref ac, ref t, dt);
                        break;
                    case AircraftState.Diving:
                        UpdateDiving(e, ref ac, ref t, dt);
                        break;
                    case AircraftState.PullingUp:
                        UpdatePullingUp(ref ac, ref t, dt);
                        break;
                    case AircraftState.Attacking:
                        UpdateAttacking(e, ref ac, ref t, ref h, dt);
                        break;
                    case AircraftState.Returning:
                        UpdateReturning(e, ref ac, ref t, dt, destroyList);
                        break;
                    case AircraftState.Crashing:
                        UpdateCrashing(e, ref ac, ref t, dt, destroyList);
                        break;
                }
                
                // 🔫 Rear gunner fires at fighters pursuing from behind
                if (!ac.IsFighter && ac.State != AircraftState.Crashing && ac.State != AircraftState.Launching)
                    RearGunnerDefense(e, ref ac, ref t, dt);
            });

            // Cleanup destroyed/landed aircraft
            foreach (var e in destroyList)
            {
                if (_world.IsAlive(e)) _world.Destroy(e);
            }
        }

        private void UpdateLaunching(ref AircraftComponent ac, ref Transform t, float dt)
        {
            ac.LaunchTimer += dt;
            
            // Phase 1 (0–3.0s): Catapult roll — accelerate forward along FULL flight deck, stay at deck level
            // Phase 2 (3.0–4.5s): Rotation — nose lifts off bow, begin climbing
            // Phase 3 (4.5s+): Full climb — steep climb to cruise altitude

            float deckRollTime = 3.0f;   // 3 seconds rolling along the runway (~200 units)
            float rotationTime = 4.5f;   // Nose rotation and initial climb

            Vector3 launchDir = ac.LaunchDir;
            float deckY = ac.CarrierLastPos.Y + 15.0f; // Flight deck surface height

            if (ac.LaunchTimer < deckRollTime)
            {
                // PHASE 1: Catapult deck roll — accelerate forward, stay ON the runway
                float accelFactor = ac.LaunchTimer / deckRollTime; // 0→1 ramp up
                float forwardSpeed = ac.Speed * 0.8f * accelFactor;
                t.Position += launchDir * forwardSpeed * dt;

                // CLAMP to deck height — aircraft must stay on the runway
                t.Position = new Vector3(t.Position.X, deckY, t.Position.Z);

                // Orient flat along deck
                t.Rotation = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, launchDir, Vector3.UnitY));
            }
            else if (ac.LaunchTimer < rotationTime)
            {
                // PHASE 2: Rotation — nose lifts, begin climbing
                float liftFraction = (ac.LaunchTimer - deckRollTime) / (rotationTime - deckRollTime); // 0→1
                float forwardSpeed = ac.Speed * 0.7f;
                float climbRate = LAUNCH_CLIMB_SPEED * liftFraction; // Gradually increase climb

                t.Position += launchDir * forwardSpeed * dt;
                t.Position += Vector3.UnitY * climbRate * dt;

                // Pitch nose up gradually
                Vector3 pitchedDir = Vector3.Normalize(launchDir + Vector3.UnitY * liftFraction * 0.6f);
                Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, pitchedDir));
                if (right.LengthSquared() < 0.01f) right = Vector3.UnitX;
                Vector3 up = Vector3.Cross(pitchedDir, right);
                t.Rotation = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, pitchedDir, up));
            }
            else
            {
                // PHASE 3: Full climb — forward + climb to cruise altitude
                float forwardSpeed = ac.Speed * 0.5f;
                t.Position += launchDir * forwardSpeed * dt;
                t.Position += Vector3.UnitY * LAUNCH_CLIMB_SPEED * dt;

                // Orient nosed-up
                Vector3 climbDir = Vector3.Normalize(launchDir + Vector3.UnitY * 0.7f);
                Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, climbDir));
                if (right.LengthSquared() < 0.01f) right = Vector3.UnitX;
                Vector3 up = Vector3.Cross(climbDir, right);
                t.Rotation = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, climbDir, up));
            }

            // Transition to Flying once at cruise altitude
            if (t.Position.Y >= ac.FlightAltitude)
            {
                t.Position = new Vector3(t.Position.X, ac.FlightAltitude, t.Position.Z);
                ac.State = AircraftState.Flying;
            }
        }

        private void UpdateFlying(Entity e, ref AircraftComponent ac, ref Transform t, float dt)
        {
            // ══════════════════════════════════════════════════════════
            //  FIGHTER (Corsair) — CAP orbit + intercept enemy aircraft
            // ══════════════════════════════════════════════════════════
            if (ac.IsFighter)
            {
                UpdateFighterCAP(e, ref ac, ref t, dt);
                return;
            }

            // ══════════════════════════════════════════════════════════
            //  BOMBER / TORPEDO BOMBER — attack enemy ships
            // ══════════════════════════════════════════════════════════
            // Find nearest enemy ship
            if (ac.TargetEntity == Entity.Null || !_world.IsAlive(ac.TargetEntity))
            {
                ac.TargetEntity = FindNearestEnemy(ac.FleetId, t.Position);
                if (ac.TargetEntity == Entity.Null)
                {
                    ac.State = AircraftState.Returning;
                    return;
                }
            }

            if (!_world.IsAlive(ac.TargetEntity) || !_world.Has<Transform>(ac.TargetEntity))
            {
                ac.TargetEntity = Entity.Null;
                return;
            }

            Vector3 targetPos = _world.Get<Transform>(ac.TargetEntity).Position;
            float horizDist = new Vector2(targetPos.X - t.Position.X, targetPos.Z - t.Position.Z).Length();

            // When within attack run distance, begin dive/torpedo run!
            float attackDist = ac.IsTorpedoBomber ? 500.0f : 350.0f;
            if (horizDist < attackDist)
            {
                ac.State = AircraftState.Diving;
                ac.DiveStartAltitude = t.Position.Y;
                string attackType = ac.IsTorpedoBomber ? "torpedo run" : "dive bomb attack";
                BattleLog.Add($"✈️ {(ac.Faction == FactionType.Red ? "RED" : "BLU")} bomber starting {attackType}!", BattleLogType.Launch);
                return;
            }

            // === FLANKING NAVIGATION ===
            Vector3 toTarget = new Vector3(targetPos.X - t.Position.X, 0, targetPos.Z - t.Position.Z);
            Vector3 toTargetDir = Vector3.Normalize(toTarget);
            
            Vector3 flankDir = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toTargetDir));
            if (flankDir.LengthSquared() < 0.01f) flankDir = Vector3.UnitX;
            
            float flankSide = (ac.CarrierEntityId % 2 == 0) ? 1.0f : -1.0f;
            float flankStartDist = ac.IsTorpedoBomber ? 1200.0f : 800.0f;
            float flankOffset = ac.IsTorpedoBomber ? 1200.0f : 600.0f;
            float offsetFactor = 0.0f;
            
            if (horizDist > flankStartDist)
                offsetFactor = 1.0f;
            else if (horizDist > attackDist)
                offsetFactor = (horizDist - attackDist) / (flankStartDist - attackDist);
            
            Vector3 waypoint = new Vector3(targetPos.X, ac.FlightAltitude, targetPos.Z)
                             + flankDir * flankSide * flankOffset * offsetFactor;
            
            Vector3 toWaypoint = waypoint - t.Position;
            Vector3 dir = Vector3.Normalize(toWaypoint);
            
            t.Position += dir * ac.Speed * dt;
            t.Position = new Vector3(t.Position.X, ac.FlightAltitude, t.Position.Z);

            Vector3 horizDir = new Vector3(dir.X, 0, dir.Z);
            if (horizDir.LengthSquared() > 0.01f)
            {
                Vector3 fwd = Vector3.Normalize(horizDir);
                // Calculate bank angle based on cross product of forward vs target direction
                Vector3 cross = Vector3.Cross(Vector3.UnitY, fwd);
                float bankDot = Vector3.Dot(cross, Vector3.Normalize(toTarget));
                float bankAngle = Math.Clamp(bankDot * 0.5f, -MathF.PI / 6f, MathF.PI / 6f); // Max 30° bank
                
                Quaternion facing = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, fwd, Vector3.UnitY));
                Quaternion roll = Quaternion.CreateFromAxisAngle(fwd, bankAngle);
                t.Rotation = facing * roll;
            }

            // ✈️ CONTRAIL SMOKE
            if (_rnd.NextDouble() < 0.3)
            {
                Vector4 trailColor = new Vector4(0.8f, 0.8f, 0.85f, 0.4f);
                _world.Create(
                    new Transform(t.Position - dir * 8f) { Scale = new Vector3(3.0f) },
                    new MeshRenderer("sphere") { Color = trailColor, ShaderId = "unlit" },
                    new Lifetime(1.5f)
                );
            }
        }

        /// <summary>
        /// 🛩️ Fighter CAP — orbit home atoll, intercept enemy aircraft
        /// Uses ac.LaunchTimer as stored HEADING ANGLE (radians) — no quaternion extraction!
        /// </summary>
        private void UpdateFighterCAP(Entity e, ref AircraftComponent ac, ref Transform t, float dt)
        {
            const float INTERCEPT_RANGE = 200000.0f;
            const float STRAFE_RANGE = 200.0f;
            const float ORBIT_RADIUS = 2000.0f;
            const float ORBIT_SPEED_FACTOR = 0.6f;
            const float TURN_RATE = 2.5f; // radians/second (~143°/s)

            // ac.LaunchTimer = current heading angle (radians, 0 = +Z, increases CW)
            // This is NEVER extracted from quaternion — purely numeric, immune to feedback!

            // --- HUNT: Prioritize fleet defense, then any enemy aircraft ---
            if (ac.TargetEntity == Entity.Null || !_world.IsAlive(ac.TargetEntity))
            {
                // PRIORITY 1: Defend the fleet! Check if friendly ships are under attack
                ac.TargetEntity = FindEnemyAircraftAttackingFleet(ac.FleetId, t.Position, INTERCEPT_RANGE);
                
                // PRIORITY 2: Hunt any enemy aircraft in range
                if (ac.TargetEntity == Entity.Null)
                    ac.TargetEntity = FindNearestEnemyAircraft(ac.FleetId, t.Position, INTERCEPT_RANGE);
            }

            if (ac.TargetEntity != Entity.Null && _world.IsAlive(ac.TargetEntity) && _world.Has<Transform>(ac.TargetEntity))
            {
                // === PURSUIT MODE ===
                Vector3 enemyPos = _world.Get<Transform>(ac.TargetEntity).Position;
                float dist = Vector3.Distance(t.Position, enemyPos);

                // Desired heading toward enemy
                float dx = enemyPos.X - t.Position.X;
                float dz = enemyPos.Z - t.Position.Z;
                float desiredHeading = MathF.Atan2(dx, dz); // Atan2(x,z) = angle from +Z axis

                // Smoothly turn toward desired heading (shortest arc)
                float diff = desiredHeading - ac.LaunchTimer;
                // Wrap to [-PI, PI]
                while (diff > MathF.PI) diff -= 2f * MathF.PI;
                while (diff < -MathF.PI) diff += 2f * MathF.PI;

                float maxTurn = TURN_RATE * dt;
                if (MathF.Abs(diff) < maxTurn)
                    ac.LaunchTimer = desiredHeading;
                else
                    ac.LaunchTimer += MathF.Sign(diff) * maxTurn;

                // Keep heading in [-PI, PI]
                while (ac.LaunchTimer > MathF.PI) ac.LaunchTimer -= 2f * MathF.PI;
                while (ac.LaunchTimer < -MathF.PI) ac.LaunchTimer += 2f * MathF.PI;

                // Move along current heading
                Vector3 moveDir = new Vector3(MathF.Sin(ac.LaunchTimer), 0, MathF.Cos(ac.LaunchTimer));
                t.Position += moveDir * ac.Speed * dt;

                // Match altitude
                float targetAlt = Math.Max(enemyPos.Y, 50.0f);
                t.Position = new Vector3(t.Position.X,
                    t.Position.Y + (targetAlt - t.Position.Y) * 2.0f * dt,
                    t.Position.Z);

                // Set rotation from heading (Y-axis) + banking tilt (Z-axis)
                float bankAngle = Math.Clamp(diff * 1.5f, -MathF.PI / 4f, MathF.PI / 4f); // Max 45° bank
                Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, ac.LaunchTimer + MathF.PI);
                Quaternion roll = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, bankAngle);
                t.Rotation = yaw * roll;

                // STRAFE when close AND facing target
                float facingDot = MathF.Cos(diff); // 1.0 = dead on, -1.0 = backwards
                if (dist < STRAFE_RANGE && facingDot > 0.8f)
                {
                    if (_world.Has<Health>(ac.TargetEntity))
                    {
                        ref var enemyHealth = ref _world.Get<Health>(ac.TargetEntity);
                        enemyHealth.Current -= 25.0f * dt;

                        // 🔥 Fighter TRACER ROUNDS — bright, visible bursts
                        if (_rnd.NextDouble() < 0.4)
                        {
                            Vector3 tracerDir = Vector3.Normalize(enemyPos - t.Position);
                            for (int i = 0; i < 5; i++)
                            {
                                Vector3 tracerPos = t.Position + tracerDir * (10 + i * 25) +
                                    new Vector3((_rnd.NextSingle() - 0.5f) * 4f, (_rnd.NextSingle() - 0.5f) * 3f, (_rnd.NextSingle() - 0.5f) * 4f);
                                Vector4 tracerColor = ac.Faction == FactionType.Red
                                    ? new Vector4(1.0f, 0.6f, 0.1f, 1.0f)  // Orange-hot
                                    : new Vector4(0.3f, 0.7f, 1.0f, 1.0f); // Blue-white
                                _world.Create(
                                    new Transform(tracerPos) { Scale = new Vector3(3.0f) },
                                    new MeshRenderer("sphere") { Color = tracerColor, ShaderId = "unlit" },
                                    new Lifetime(0.3f)
                                );
                            }
                        }
                    }
                }

                if (dist > INTERCEPT_RANGE * 1.5f)
                    ac.TargetEntity = Entity.Null;

                // ✈️ CONTRAIL — visible trail behind fighter during pursuit
                Vector3 pursuitMoveDir = new Vector3(MathF.Sin(ac.LaunchTimer), 0, MathF.Cos(ac.LaunchTimer));
                if (_rnd.NextDouble() < 0.15)
                {
                    _world.Create(
                        new Transform(t.Position - pursuitMoveDir * 8f) { Scale = new Vector3(5.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.9f, 0.95f, 0.5f), ShaderId = "unlit" },
                        new Lifetime(2.0f)
                    );
                }

                return;
            }

            // === CAP ORBIT — Circle home atoll ===
            ac.TargetEntity = Entity.Null;

            ac.BombCooldown += dt;
            float orbitAngle = ac.BombCooldown * (ac.Speed * ORBIT_SPEED_FACTOR / ORBIT_RADIUS);
            orbitAngle += e.Id * 1.57f;

            Vector3 orbitTarget = ac.HomeBasePos + new Vector3(
                MathF.Cos(orbitAngle) * ORBIT_RADIUS,
                ac.FlightAltitude,
                MathF.Sin(orbitAngle) * ORBIT_RADIUS
            );

            // Desired heading to orbit point
            float odx = orbitTarget.X - t.Position.X;
            float odz = orbitTarget.Z - t.Position.Z;
            float orbitDesired = MathF.Atan2(odx, odz);

            // Smooth turn
            float oDiff = orbitDesired - ac.LaunchTimer;
            while (oDiff > MathF.PI) oDiff -= 2f * MathF.PI;
            while (oDiff < -MathF.PI) oDiff += 2f * MathF.PI;
            float oMaxTurn = TURN_RATE * dt;
            if (MathF.Abs(oDiff) < oMaxTurn)
                ac.LaunchTimer = orbitDesired;
            else
                ac.LaunchTimer += MathF.Sign(oDiff) * oMaxTurn;
            while (ac.LaunchTimer > MathF.PI) ac.LaunchTimer -= 2f * MathF.PI;
            while (ac.LaunchTimer < -MathF.PI) ac.LaunchTimer += 2f * MathF.PI;

            // Move along heading
            Vector3 orbitMoveDir = new Vector3(MathF.Sin(ac.LaunchTimer), 0, MathF.Cos(ac.LaunchTimer));
            t.Position += orbitMoveDir * ac.Speed * ORBIT_SPEED_FACTOR * dt;
            t.Position = new Vector3(t.Position.X, ac.FlightAltitude, t.Position.Z);

            // Set rotation from heading
            t.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, ac.LaunchTimer + MathF.PI);

            // ✈️ CONTRAIL — visible white vapor trail behind fighter
            if (_rnd.NextDouble() < 0.15)
            {
                _world.Create(
                    new Transform(t.Position - orbitMoveDir * 8f) { Scale = new Vector3(5.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.9f, 0.95f, 0.5f), ShaderId = "unlit" },
                    new Lifetime(2.0f)
                );
            }
        }

        /// <summary>
        /// 🔭 PBY CATALINA SCOUT — Wide search pattern ahead of fleet.
        /// Flies a racetrack orbit searching for the enemy fleet.
        /// When close enough to enemy ships → triggers fleet detection!
        /// </summary>
        private void UpdateScouting(Entity e, ref AircraftComponent ac, ref Transform t, float dt)
        {
            // Use LaunchTimer as orbit heading angle (same pattern as fighters)
            ac.LaunchTimer += dt * 0.15f; // Slow orbit — covering wide area
            float angle = ac.LaunchTimer;

            // Search pattern: wide racetrack centered ahead of home base
            Vector3 searchDir = ac.Faction == FactionType.Red ? Vector3.UnitZ : -Vector3.UnitZ;
            float searchDist = 10000.0f; // 10km ahead of home
            float patrolWidth = 8000.0f; // 8km wide sweep

            Vector3 patrolCenter = ac.HomeBasePos + searchDir * searchDist;
            Vector3 patrolOffset = new Vector3(
                MathF.Cos(angle) * patrolWidth * 0.5f,
                0,
                MathF.Sin(angle) * patrolWidth * 0.3f
            );

            Vector3 targetPos = patrolCenter + patrolOffset;
            targetPos.Y = ac.FlightAltitude; // Maintain altitude

            // Fly toward patrol waypoint
            Vector3 toTarget = targetPos - t.Position;
            if (toTarget.LengthSquared() > 1.0f)
            {
                Vector3 dir = Vector3.Normalize(toTarget);
                t.Position += dir * ac.Speed * dt;

                // Face movement direction (same method as other flight states)
                Vector3 horizDir = new Vector3(dir.X, 0, dir.Z);
                if (horizDir.LengthSquared() > 0.01f)
                {
                    Vector3 fwd = Vector3.Normalize(horizDir);
                    t.Rotation = Quaternion.CreateFromRotationMatrix(
                        Matrix4x4.CreateWorld(Vector3.Zero, fwd, Vector3.UnitY));
                }
            }

            // Maintain altitude
            t.Position = new Vector3(t.Position.X, ac.FlightAltitude, t.Position.Z);

            // --- CHECK FOR ENEMY DETECTION ---
            // Catalina has massive visual detection range (25km)
            int myShipFleetId = (ac.FleetId == 2) ? 1 : 3; // Aircraft fleet → ship fleet
            float catalinaDetectRange = 25000.0f;
            bool foundEnemy = false;
            Vector3 myPos = t.Position; // Capture for lambda (can't use ref in closure)

            var shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in shipQuery, (ref ShipComponent ship, ref Transform st, ref Health sh) =>
            {
                if (foundEnemy) return;
                int enemyShipFleet = (myShipFleetId == 1) ? 3 : 1;
                if (ship.FleetId == enemyShipFleet && !sh.IsDead)
                {
                    float dist = Vector3.Distance(myPos, st.Position);
                    if (dist < catalinaDetectRange)
                    {
                        foundEnemy = true;
                    }
                }
            });

            if (foundEnemy)
            {
                // CONTACT! Trigger fleet-wide detection
                if (!FleetCommandSystem.EnemyDetected.ContainsKey(myShipFleetId) || 
                    !FleetCommandSystem.EnemyDetected[myShipFleetId])
                {
                    FleetCommandSystem.EnemyDetected[myShipFleetId] = true;
                    BattleLog.Add($"🔭 CATALINA SCOUT: Enemy fleet sighted! {FleetHelper.GetFleetLabel(myShipFleetId)} now has contact!", BattleLogType.Info);
                    Console.WriteLine($"\n  🔭🔭🔭 CATALINA SCOUT CONTACT! Fleet {myShipFleetId} has eyes on the enemy! 🔭🔭🔭\n");
                }
                // Continue scouting (maintain eyes on enemy)
            }
        }

        private void UpdateDiving(Entity e, ref AircraftComponent ac, ref Transform t, float dt)
        {
            if (!_world.IsAlive(ac.TargetEntity) || !_world.Has<Transform>(ac.TargetEntity))
            {
                ac.State = AircraftState.PullingUp;
                return;
            }

            Vector3 targetPos = _world.Get<Transform>(ac.TargetEntity).Position;
            float horizDist = new Vector2(targetPos.X - t.Position.X, targetPos.Z - t.Position.Z).Length();
            Vector3 horizDir = Vector3.Normalize(new Vector3(targetPos.X - t.Position.X, 0, targetPos.Z - t.Position.Z));

            if (ac.IsTorpedoBomber)
            {
                // === TORPEDO BOMBER: Fly low, level approach, release torpedo at water level ===
                float torpedoReleaseAlt = 8.0f;   // Just above water
                float torpedoReleaseDist = 150.0f; // Release torpedo this far from target

                // Descend to sea level
                if (t.Position.Y > torpedoReleaseAlt)
                {
                    float descentRate = (t.Position.Y - torpedoReleaseAlt) * 0.5f;
                    descentRate = Math.Max(descentRate, 5.0f);
                    t.Position = new Vector3(t.Position.X, t.Position.Y - descentRate * dt, t.Position.Z);
                    if (t.Position.Y < torpedoReleaseAlt)
                        t.Position = new Vector3(t.Position.X, torpedoReleaseAlt, t.Position.Z);
                }

                // Fly level toward target
                t.Position += horizDir * ac.Speed * 1.1f * dt;

                // Release torpedo when close enough AND low enough
                if (horizDist < torpedoReleaseDist && t.Position.Y <= torpedoReleaseAlt + 2.0f)
                {
                    ac.State = AircraftState.Attacking;
                    ac.BombCooldown = 0.1f;
                    return;
                }

                // Safety: overshot target
                if (horizDist < 30.0f)
                {
                    ac.State = AircraftState.Attacking;
                    ac.BombCooldown = 0.05f;
                    return;
                }

                // Orient level — slight nose-down if descending
                float pitch = t.Position.Y > torpedoReleaseAlt + 2.0f ? -0.1f : 0.0f;
                Vector3 fwd = Vector3.Normalize(new Vector3(horizDir.X, pitch, horizDir.Z));
                Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, fwd));
                if (right.LengthSquared() < 0.01f) right = Vector3.UnitX;
                Vector3 up = Vector3.Cross(fwd, right);
                t.Rotation = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, fwd, up));
            }
            else
            {
                // === DIVE BOMBER: Steep dive from high altitude ===
                float bombReleaseAlt = 40.0f;

                // SAFETY: Too low, emergency release
                if (t.Position.Y <= 15.0f)
                {
                    ac.State = AircraftState.Attacking;
                    ac.BombCooldown = 0.05f;
                    return;
                }

                // Release bomb at proper altitude
                if (t.Position.Y <= bombReleaseAlt + 3.0f && horizDist < 200.0f)
                {
                    ac.State = AircraftState.Attacking;
                    ac.BombCooldown = 0.1f;
                    return;
                }

                if (horizDist < 30.0f)
                {
                    ac.State = AircraftState.Attacking;
                    ac.BombCooldown = 0.05f;
                    return;
                }

                // STEEP DIVE — descend aggressively from 200 alt
                float altAboveRelease = t.Position.Y - bombReleaseAlt;
                float descentRate = Math.Min(altAboveRelease * 1.2f, 80.0f); // Steeper than before
                float diveSpeed = ac.Speed * 1.4f; // Faster in dive

                t.Position += horizDir * diveSpeed * dt;
                t.Position = new Vector3(t.Position.X, t.Position.Y - descentRate * dt, t.Position.Z);

                if (t.Position.Y < bombReleaseAlt)
                    t.Position = new Vector3(t.Position.X, bombReleaseAlt, t.Position.Z);

                // Orient with steep nose-down pitch
                float divePitch = -0.5f - (altAboveRelease / ac.DiveStartAltitude) * 0.4f; // Steeper dive angle
                Vector3 pitchedFwd = Vector3.Normalize(new Vector3(horizDir.X, divePitch, horizDir.Z));
                Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, pitchedFwd));
                if (right.LengthSquared() < 0.01f) right = Vector3.UnitX;
                Vector3 up = Vector3.Cross(pitchedFwd, right);
                t.Rotation = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, pitchedFwd, up));
            }

            // Attack run smoke trail
            if (_rnd.NextDouble() < 0.5)
            {
                _world.Create(
                    new Transform(t.Position) { Scale = new Vector3(4.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.9f, 0.95f, 0.5f), ShaderId = "unlit" },
                    new Lifetime(1.0f)
                );
            }
        }

        private void UpdatePullingUp(ref AircraftComponent ac, ref Transform t, float dt)
        {
            // Climb back to flight altitude after dive
            t.Position += Vector3.UnitY * LAUNCH_CLIMB_SPEED * 1.5f * dt;

            // Also move forward while climbing
            Vector3 forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
            t.Position += new Vector3(forward.X, 0, forward.Z) * ac.Speed * 0.5f * dt;

            // Gradually level out rotation
            Vector3 fwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
            Vector3 levelFwd = Vector3.Normalize(new Vector3(fwd.X, 0, fwd.Z));
            if (levelFwd.LengthSquared() > 0.01f)
            {
                Quaternion levelRot = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, levelFwd, Vector3.UnitY));
                t.Rotation = Quaternion.Slerp(t.Rotation, levelRot, dt * 3.0f);
            }

            if (t.Position.Y >= ac.FlightAltitude)
            {
                t.Position = new Vector3(t.Position.X, ac.FlightAltitude, t.Position.Z);
                ac.State = AircraftState.Returning;
                UpdateCarrierPosition(ref ac);
            }
        }

        private void UpdateAttacking(Entity e, ref AircraftComponent ac, ref Transform t, ref Health h, float dt)
        {
            ac.BombCooldown -= dt;
            if (ac.BombCooldown > 0) return;

            if (ac.TargetEntity != Entity.Null && _world.IsAlive(ac.TargetEntity) && _world.Has<Transform>(ac.TargetEntity))
            {
                Vector3 targetPos = _world.Get<Transform>(ac.TargetEntity).Position;
                Vector3 releasePos = t.Position;

                if (ac.IsTorpedoBomber)
                {
                    // TORPEDO RELEASE! 💥 — torpedo travels horizontally through water toward target
                    Vector3 toTarget = Vector3.Normalize(new Vector3(targetPos.X - releasePos.X, 0, targetPos.Z - releasePos.Z));
                    Vector3 torpVelocity = toTarget * 120.0f; // Torpedo speed through water
                    torpVelocity.Y = -5.0f; // Slight drop into water

                    Vector4 torpColor = ac.Faction == FactionType.Red
                        ? new Vector4(1, 0.3f, 0.1f, 1)
                        : new Vector4(0.2f, 0.4f, 1, 1);

                    _world.Create(
                        new Transform(new Vector3(releasePos.X, 3.0f, releasePos.Z)) { Scale = new Vector3(6.0f) },
                        new MeshRenderer("sphere") { Color = torpColor, ShaderId = "unlit" },
                        new Projectile(ac.FleetId, e.Id, ac.Faction, ac.BombDamage,
                            isBallistic: false, velocity: torpVelocity, targetHeight: 3.0f),
                        new Lifetime(8.0f) // Longer life for torpedo travel
                    );

                    // Torpedo splash effect
                    _world.Create(
                        new Transform(new Vector3(releasePos.X, 3.0f, releasePos.Z)) { Scale = new Vector3(15.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.7f, 0.8f, 0.9f, 0.6f), ShaderId = "unlit" },
                        new Lifetime(0.5f)
                    );

                    Console.WriteLine($"[AIRCRAFT] 💥 Torpedo bomber {e.Id} released torpedo at alt {t.Position.Y:F0}!");
                }
                else
                {
                    // BOMB DROP! 💣 — bomb falls vertically
                    Vector3 bombVelocity = new Vector3(0, -80.0f, 0); // Fast drop from height

                    Vector4 bombColor = ac.Faction == FactionType.Red
                        ? new Vector4(1, 0.4f, 0.1f, 1)
                        : new Vector4(0.3f, 0.5f, 1, 1);

                    _world.Create(
                        new Transform(releasePos) { Scale = new Vector3(5.0f) },
                        new MeshRenderer("sphere") { Color = bombColor, ShaderId = "unlit" },
                        new Projectile(ac.FleetId, e.Id, ac.Faction, ac.BombDamage,
                            isBallistic: true, velocity: bombVelocity, targetHeight: 1.0f),
                        new Lifetime(5.0f)
                    );

                    // 💥 BOMB DROP FLASH
                    _world.Create(
                        new Transform(releasePos) { Scale = new Vector3(12.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.8f, 0.2f, 0.8f), ShaderId = "unlit" },
                        new Lifetime(0.4f)
                    );

                    Console.WriteLine($"[AIRCRAFT] 💣 Dive bomber {e.Id} released bomb at alt {t.Position.Y:F0}!");
                }
            }

            // After release, pull up!
            ac.State = AircraftState.PullingUp;
        }

        private void UpdateReturning(Entity e, ref AircraftComponent ac, ref Transform t, float dt, List<Entity> destroyList)
        {
            UpdateCarrierPosition(ref ac);

            Vector3 returnTarget = new Vector3(ac.CarrierLastPos.X, ac.FlightAltitude, ac.CarrierLastPos.Z);
            Vector3 toCarrier = returnTarget - t.Position;
            float dist = toCarrier.Length();

            if (dist < RETURN_RADIUS)
            {
                // Landed — remove aircraft
                destroyList.Add(e);
                return;
            }

            Vector3 dir = Vector3.Normalize(toCarrier);
            t.Position += dir * ac.Speed * dt;
            t.Position = new Vector3(t.Position.X, ac.FlightAltitude, t.Position.Z);

            if (dir.LengthSquared() > 0.01f)
            {
                t.Rotation = Quaternion.CreateFromRotationMatrix(
                    Matrix4x4.CreateWorld(Vector3.Zero, new Vector3(dir.X, 0, dir.Z), Vector3.UnitY));
            }
        }

        /// <summary>
        /// 🔥 Shot down! Aircraft spirals toward the sea, trailing smoke + fire.
        /// On water impact → explosion particle burst → entity destroyed.
        /// </summary>
        private void UpdateCrashing(Entity e, ref AircraftComponent ac, ref Transform t, float dt, List<Entity> destroyList)
        {
            ac.LaunchTimer += dt; // Reused as crash timer

            // --- SPIRAL DESCENT ---
            float crashSpeed = 60.0f; // Slower fall for longer, more dramatic crash
            float spinRate = 3.0f;     // Radians/sec roll
            float noseDiveAngle = -40.0f * (MathF.PI / 180f); // 40 deg nose down

            // Move downward and slightly forward
            float spinAngle = ac.LaunchTimer * spinRate;
            float lateralDrift = MathF.Sin(spinAngle) * 30.0f * dt; // Spiral wobble
            
            t.Position += new Vector3(
                lateralDrift,
                -crashSpeed * dt,  // Falling
                MathF.Cos(spinAngle) * 15.0f * dt // Forward drift
            );

            // Rotation: nosedive + roll
            float roll = spinAngle;
            t.Rotation = Quaternion.CreateFromYawPitchRoll(0, noseDiveAngle, roll);

            // Scale shrinks slightly as it breaks apart
            float scaleFactor = MathF.Max(0.5f, 1.0f - ac.LaunchTimer * 0.1f);
            t.Scale = new Vector3(3.0f * scaleFactor);

            // --- SMOKE & FIRE TRAIL --- (almost every frame for thick trail)
            if (_rnd.NextSingle() < 0.9f)
            {
                // Smoke (dark gray, rising slowly) - BIG for visibility at distance
                var smokeVel = new Vector3(
                    (_rnd.NextSingle() - 0.5f) * 30f,
                    _rnd.NextSingle() * 20f + 10f,  // Rises
                    (_rnd.NextSingle() - 0.5f) * 30f
                );
                float smokeLife = 3.0f + _rnd.NextSingle() * 2.0f;
                _world.Create(
                    new Transform(t.Position) { Scale = new Vector3(15.0f + _rnd.NextSingle() * 15.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.15f, 0.15f, 0.15f, 0.8f), ShaderId = "unlit" },
                    new Particle(smokeVel, new Vector4(0.2f, 0.2f, 0.2f, 0.6f), smokeLife, 0f),
                    new Lifetime(smokeLife)
                );

                // Fire (orange/red, trails behind) - BIG for visibility
                var fireVel = new Vector3(
                    (_rnd.NextSingle() - 0.5f) * 15f,
                    _rnd.NextSingle() * 8f,
                    (_rnd.NextSingle() - 0.5f) * 15f
                );
                float fireLife = 1.2f + _rnd.NextSingle() * 0.8f;
                _world.Create(
                    new Transform(t.Position) { Scale = new Vector3(10.0f + _rnd.NextSingle() * 10.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.5f, 0.1f, 1.0f), ShaderId = "unlit" },
                    new Particle(fireVel, new Vector4(1.0f, 0.3f, 0.05f, 1.0f), fireLife, 0f),
                    new Lifetime(fireLife)
                );
            }

            // --- WATER IMPACT → EXPLOSION ---
            if (t.Position.Y <= 2.0f)
            {
                SpawnCrashExplosion(t.Position, ac.FleetId);
                destroyList.Add(e);
                
                string fleet = FleetHelper.IsRedSide(ac.FleetId) ? "RED" : "BLU";
                string acType = ac.IsFighter ? "Corsair Fighter" : (ac.IsTorpedoBomber ? "Torpedo Bomber" : "Dive Bomber");
                Console.WriteLine($"[AIRCRAFT] 💥 {fleet} {acType} crashed into the sea!");
            }

            // Failsafe: destroy after 8 seconds even if somehow stuck
            if (ac.LaunchTimer > 8.0f)
            {
                SpawnCrashExplosion(t.Position, ac.FleetId);
                destroyList.Add(e);
            }
        }

        /// <summary>
        /// 💥 Spawn a burst of explosion particles at crash site
        /// </summary>
        private void SpawnCrashExplosion(Vector3 pos, int fleetId)
        {
            // Fireball burst — 20 particles
            for (int i = 0; i < 20; i++)
            {
                var vel = new Vector3(
                    (_rnd.NextSingle() - 0.5f) * 80f,
                    _rnd.NextSingle() * 60f + 10f,   // Upward blast
                    (_rnd.NextSingle() - 0.5f) * 80f
                );
                float size = 15.0f + _rnd.NextSingle() * 15.0f;
                
                // Mix of orange fire and dark smoke
                Vector4 color;
                if (i < 12) // Fire
                    color = new Vector4(1.0f, 0.3f + _rnd.NextSingle() * 0.4f, 0.05f, 1.0f);
                else // Smoke
                    color = new Vector4(0.15f, 0.15f, 0.15f, 0.9f);

                float life = 1.5f + _rnd.NextSingle() * 1.5f;
                _world.Create(
                    new Transform(pos + new Vector3(0, 2, 0)) { Scale = new Vector3(size) },
                    new MeshRenderer("sphere") { Color = color, ShaderId = "unlit" },
                    new Particle(vel, color, life, 5.0f),
                    new Lifetime(life)
                );
            }

            // Water splash ring — white foam particles
            for (int i = 0; i < 10; i++)
            {
                float angle = i * (MathF.PI * 2f / 10f);
                var splashVel = new Vector3(
                    MathF.Cos(angle) * 40f,
                    _rnd.NextSingle() * 25f + 10f,
                    MathF.Sin(angle) * 40f
                );
                float splashLife = 1.0f + _rnd.NextSingle();
                _world.Create(
                    new Transform(pos) { Scale = new Vector3(8.0f + _rnd.NextSingle() * 7.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.8f, 0.9f, 1.0f, 0.9f), ShaderId = "unlit" },
                    new Particle(splashVel, new Vector4(0.9f, 0.95f, 1.0f, 0.9f), splashLife, 9.8f),
                    new Lifetime(splashLife)
                );
            }
        }

        /// <summary>
        /// 🔫 Rear Gunner Defense — bombers fire at enemy fighters pursuing from behind.
        /// Tail gunner detects fighters within 250m in rear hemisphere and fires back.
        /// </summary>
        private void RearGunnerDefense(Entity bomberEntity, ref AircraftComponent ac, ref Transform t, float dt)
        {
            if (ac.IsFighter) return; // Fighters don't have rear gunners
            
            const float REAR_GUN_RANGE = 250.0f;
            const float REAR_GUN_DPS = 15.0f; // Lower DPS than fighter guns
            
            // Get bomber's forward direction
            Vector3 bomberForward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
            bomberForward = Vector3.Normalize(new Vector3(bomberForward.X, 0, bomberForward.Z));
            if (bomberForward.LengthSquared() < 0.01f) return;
            
            // Copy ref fields for lambda capture (can't capture ref params in closures)
            Vector3 bomberPos = t.Position;
            int myFleetId = ac.FleetId;
            FactionType myFaction = ac.Faction;
            Entity bestTarget = Entity.Null;
            float bestDist = REAR_GUN_RANGE;
            Vector3 bestEnemyPos = Vector3.Zero;
            
            var query = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();
            _world.Query(in query, (Entity fe, ref AircraftComponent fac, ref Transform ft, ref Health fh) =>
            {
                if (!fac.IsFighter) return; // Only target fighters
                if (FleetHelper.IsAllied(fac.FleetId, myFleetId)) return;
                if (fh.IsDead || fac.State == AircraftState.Crashing) return;
                
                float dist = Vector3.Distance(bomberPos, ft.Position);
                if (dist > REAR_GUN_RANGE) return;
                
                // Check if fighter is behind us (negative dot product with forward)
                Vector3 toEnemy = Vector3.Normalize(ft.Position - bomberPos);
                float dot = Vector3.Dot(bomberForward, toEnemy);
                
                // Rear hemisphere: dot < 0.2 (roughly behind or to the side-rear)
                if (dot < 0.2f && dist < bestDist)
                {
                    bestDist = dist;
                    bestTarget = fe;
                    bestEnemyPos = ft.Position;
                }
            });
            
            if (bestTarget != Entity.Null && _world.IsAlive(bestTarget) && _world.Has<Health>(bestTarget))
            {
                // Fire rear gun!
                ref var enemyHealth = ref _world.Get<Health>(bestTarget);
                enemyHealth.Current -= REAR_GUN_DPS * dt;
                
                // Rear gun tracer VFX (fire backwards toward pursuing fighter)
                if (_rnd.NextDouble() < 0.2)
                {
                    Vector3 toEnemy = Vector3.Normalize(bestEnemyPos - bomberPos);
                    Vector4 tracerColor = myFaction == FactionType.Red
                        ? new Vector4(1.0f, 0.8f, 0.2f, 1.0f)  // Yellow-orange tracers
                        : new Vector4(0.2f, 1.0f, 0.5f, 1.0f);  // Green tracers
                    
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 tracerPos = bomberPos + toEnemy * (15 + i * 30) + 
                            new Vector3((_rnd.NextSingle() - 0.5f) * 5f, (_rnd.NextSingle() - 0.5f) * 3f, (_rnd.NextSingle() - 0.5f) * 5f);
                        _world.Create(
                            new Transform(tracerPos) { Scale = new Vector3(0.6f) },
                            new MeshRenderer("sphere") { Color = tracerColor, ShaderId = "unlit" },
                            new Lifetime(0.15f)
                        );
                    }
                }
            }
        }

        private void UpdateCarrierPosition(ref AircraftComponent ac)
        {
            // Copy ref fields for lambda capture
            int carrierId = ac.CarrierEntityId;
            Vector3 lastPos = ac.CarrierLastPos;
            bool found = false;

            // Try to find carrier and update its current position
            var carrierQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in carrierQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (e.Id == carrierId && !h.IsDead)
                {
                    lastPos = t.Position;
                    found = true;
                }
            });

            if (found) ac.CarrierLastPos = lastPos;
        }

        private Entity FindNearestEnemy(int myFleetId, Vector3 myPos)
        {
            int enemyFleetId = FleetHelper.GetEnemyShipFleetId(myFleetId);
            Entity nearest = Entity.Null;
            float nearestDist = float.MaxValue;

            var query = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (FleetHelper.IsAllied(ship.FleetId, myFleetId)) return;
                if (h.IsDead) return;

                float dist = Vector3.Distance(myPos, t.Position);
                // Prioritize high-value targets
                float priority = ship.Type switch
                {
                    ShipType.Carrier => 0.3f,      // Priority target!
                    ShipType.Battleship => 0.5f,
                    _ => 1.0f
                };
                float effectiveDist = dist * priority;

                if (effectiveDist < nearestDist)
                {
                    nearestDist = effectiveDist;
                    nearest = e;
                }
            });

            return nearest;
        }

        /// <summary>
        /// Find nearest enemy aircraft within range (for fighter intercept)
        /// </summary>
        private Entity FindNearestEnemyAircraft(int myFleetId, Vector3 myPos, float maxRange)
        {
            Entity nearest = Entity.Null;
            float nearestDist = float.MaxValue;

            var query = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();
            _world.Query(in query, (Entity e, ref AircraftComponent ac, ref Transform t, ref Health h) =>
            {
                if (FleetHelper.IsAllied(ac.FleetId, myFleetId)) return;
                if (h.IsDead) return;
                if (ac.State == AircraftState.Crashing) return;

                float dist = Vector3.Distance(myPos, t.Position);
                if (dist > maxRange) return;

                // Prioritize bombers over fighters (protect the fleet!)
                float priority = ac.IsFighter ? 1.5f : 1.0f;
                float effectiveDist = dist * priority;

                if (effectiveDist < nearestDist)
                {
                    nearestDist = effectiveDist;
                    nearest = e;
                }
            });

            return nearest;
        }

        /// <summary>
        /// 🆘 Find enemy aircraft near friendly ships that are under attack (distress call)
        /// Searches for enemy bombers/torpedo planes near recently-damaged allied ships
        /// </summary>
        private Entity FindEnemyAircraftAttackingFleet(int myFleetId, Vector3 myPos, float maxRange)
        {
            // Step 1: Find friendly ships that were hit recently (within 10 seconds)
            var distressPositions = new List<Vector3>();
            int myShipFleetId = FleetHelper.IsRedSide(myFleetId) ? 1 : 3; // Aircraft fleet 2/4 -> ship fleet 1/3
            
            var shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (!FleetHelper.IsAllied(ship.FleetId, myFleetId)) return;
                if (h.IsDead) return;
                // Ship was hit recently (LastHitTime tracks game time of last damage)
                if (h.LastHitTime > 0 && h.Current < h.Max * 0.95f)
                {
                    distressPositions.Add(t.Position);
                }
            });

            if (distressPositions.Count == 0) return Entity.Null;

            // Step 2: Find enemy aircraft nearest to any distressed ship
            Entity bestTarget = Entity.Null;
            float bestScore = float.MaxValue;

            var acQuery = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();
            _world.Query(in acQuery, (Entity e, ref AircraftComponent ac, ref Transform t, ref Health h) =>
            {
                if (FleetHelper.IsAllied(ac.FleetId, myFleetId)) return;
                if (h.IsDead || ac.State == AircraftState.Crashing) return;

                // Check if this enemy aircraft is near any distressed friendly ship
                foreach (var shipPos in distressPositions)
                {
                    float distToShip = Vector3.Distance(t.Position, shipPos);
                    if (distToShip < 5000f) // Within 5km of a distressed ship
                    {
                        float distToMe = Vector3.Distance(t.Position, myPos);
                        if (distToMe > maxRange) continue;
                        
                        // Bombers are higher priority threats than fighters
                        float priority = ac.IsFighter ? 2.0f : 0.5f;
                        float score = distToMe * priority;
                        
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestTarget = e;
                        }
                        break; // Only need one ship match
                    }
                }
            });

            return bestTarget;
        }
    }
}
