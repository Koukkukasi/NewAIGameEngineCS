using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;
using Engine.Services;

namespace MaritimeGame.Systems
{
    public class ShipMovementSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        
        // Tuning Parameters
        private const float MAX_SPEED = 80.0f;          // Fast naval engagement — close within minutes
        private const float ACCELERATION = 80.0f;       // Responsive acceleration
        private const float TURN_SPEED = 0.5f;          // REDUCED from 1.2f for weight
        private const float DRAG = 0.8f; // Water resistance
        
        private const float MAP_MARGIN = 200.0f;
        private Random _rnd = new Random();
        private float _totalTime = 0;

        public ShipMovementSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        public void Update(float dt)
        {
            var query = new QueryDescription().WithAll<ShipComponent, Transform, RigidBody>();
            _totalTime += dt;
            
            float mapWidth = MapCreator.Width * MapCreator.TileSize;
            float mapHeight = MapCreator.Height * MapCreator.TileSize;
            float minX = MAP_MARGIN;
            float maxX = mapWidth - MAP_MARGIN;
            float minZ = MAP_MARGIN;
            float maxZ = mapHeight - MAP_MARGIN;

            // === ANTI-COLLISION: Collect all ship positions first ===
            const float MIN_SEPARATION = 400.0f;  // Ships must stay 400m apart (was 150)
            const float HARD_PUSH_DIST = 80.0f;   // Below this, teleport apart
            const float REPULSION_FORCE = 5000000.0f; // Very strong push-apart force (was 500K)
            var shipPositions = new System.Collections.Generic.List<(int id, Vector3 pos, float mass, BepuPhysics.BodyHandle handle, int fleetId)>();
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref RigidBody rb) =>
            {
                if (!rb.IsCreated || ship.IsSinking) return;
                shipPositions.Add((e.Id, t.Position, rb.Mass, rb.Handle, ship.FleetId));
            });

            // Apply repulsion forces between nearby ships
            for (int i = 0; i < shipPositions.Count; i++)
            {
                for (int j = i + 1; j < shipPositions.Count; j++)
                {
                    Vector3 diff = shipPositions[i].pos - shipPositions[j].pos;
                    diff.Y = 0;
                    float dist = diff.Length();
                    if (dist < MIN_SEPARATION && dist > 0.1f)
                    {
                        Vector3 pushDir = Vector3.Normalize(diff);
                        float overlap = 1.0f - (dist / MIN_SEPARATION);
                        float strength = overlap * overlap * REPULSION_FORCE * dt; // Quadratic falloff
                        _physics.ApplyImpulse(shipPositions[i].handle, pushDir * strength);
                        _physics.ApplyImpulse(shipPositions[j].handle, -pushDir * strength);
                    }
                }
            }
            
            // HARD CORRECTION: Directly move overlapping ships apart
            // Use a second query to modify transforms for ships that are dangerously close
            var hardFixQuery = new QueryDescription().WithAll<ShipComponent, Transform, RigidBody>();
            foreach (var sp in shipPositions)
            {
                _world.Query(in hardFixQuery, (Entity e2, ref ShipComponent s2, ref Transform t2, ref RigidBody rb2) =>
                {
                    if (e2.Id == sp.id || !rb2.IsCreated || s2.IsSinking) return;
                    Vector3 diff = sp.pos - t2.Position;
                    diff.Y = 0;
                    float dist = diff.Length();
                    if (dist < HARD_PUSH_DIST && dist > 0.01f)
                    {
                        // Push the OTHER ship away (we can't modify sp.pos here)
                        Vector3 pushDir = Vector3.Normalize(diff);
                        float correction = (HARD_PUSH_DIST - dist) * 0.5f;
                        t2.Position -= pushDir * correction;
                    }
                });
            }
            
            int debugCount = 0;
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref RigidBody rb) =>
            {
                if (!rb.IsCreated) return; 
                if (!_world.Has<AIBehavior>(e)) return;
                ref var ai = ref _world.Get<AIBehavior>(e);

                debugCount++;

                // 1. Determine Target
                if (!ai.HasFormationTarget && !ai.IsInFormation) return;
                Vector3 targetPos = ai.FormationTarget;
                
                // Clamp target to map bounds
                targetPos.X = Math.Clamp(targetPos.X, minX, maxX);
                targetPos.Z = Math.Clamp(targetPos.Z, minZ, maxZ);
                ai.FormationTarget = targetPos;

                // 2. Navigation Logic
                Vector3 currentPos = t.Position;
                Vector3 toTarget = targetPos - currentPos;
                toTarget.Y = 0; 
                float dist = toTarget.Length();

                if (dist < 5.0f) return; 

                Vector3 desiredDir = Vector3.Normalize(toTarget);

                // 🔄 EVASIVE MANEUVERS — ships below 30% HP zigzag!
                if (_world.Has<Health>(e))
                {
                    ref var h = ref _world.Get<Health>(e);
                    float hpRatio = h.Current / h.Max;
                    if (hpRatio < 0.30f && hpRatio > 0 && !ship.IsSinking)
                    {
                        // Zigzag perpendicular to heading
                        float zigSpeed = ship.Type switch
                        {
                            ShipType.Destroyer => 4.0f,
                            ShipType.TorpedoBoat => 5.0f,
                            ShipType.Cruiser => 2.5f,
                            _ => 1.5f
                        };
                        float zigAmplitude = 200.0f; // meters side-to-side
                        float zigOffset = MathF.Sin(_totalTime * zigSpeed) * zigAmplitude;
                        Vector3 sideDir = Vector3.Cross(desiredDir, Vector3.UnitY);
                        targetPos += sideDir * zigOffset;
                        
                        // Clamp zigzag to map bounds (correction #7)
                        targetPos.X = Math.Clamp(targetPos.X, minX, maxX);
                        targetPos.Z = Math.Clamp(targetPos.Z, minZ, maxZ);
                        
                        toTarget = targetPos - currentPos;
                        toTarget.Y = 0;
                        dist = toTarget.Length();
                        if (dist > 1.0f) desiredDir = Vector3.Normalize(toTarget);
                    }
                }

                Vector3 currentForward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                Vector3 currentVelocity = _physics.GetLinearVelocity(rb.Handle);

                // 3. Torque (Turning) — heavy ships turn slower, light ships nimble
                float dot = Vector3.Dot(currentForward, desiredDir);
                Vector3 cross = Vector3.Cross(currentForward, desiredDir);
                
                // Turn rate based on ship class — big = slow, small = fast
                float turnMult = ship.Type switch
                {
                    ShipType.Battleship  => 0.4f,   // Massive, sluggish turns
                    ShipType.Cruiser     => 1.0f,   // Medium agility
                    ShipType.Destroyer   => 1.6f,   // Quick, nimble
                    ShipType.TorpedoBoat => 2.0f,   // Very fast 🚤
                    ShipType.Submarine   => 0.5f,   // Slow turn underwater 🌊
                    ShipType.Carrier     => 0.3f,   // Very sluggish ✈️
                    _ => 1.0f
                };
                // Caps in Radians per Frame (approx 16ms)
                // 0.01 rad/frame ~= 35 deg/sec
                // 0.002 rad/frame ~= 7 deg/sec
                float maxTurnCap = ship.Type switch
                {
                    ShipType.Battleship  => 0.0015f,  // ~5 deg/s
                    ShipType.Cruiser     => 0.0050f,  // ~17 deg/s
                    ShipType.Destroyer   => 0.0100f,  // ~35 deg/s
                    ShipType.TorpedoBoat => 0.0150f,  // ~50 deg/s
                    ShipType.Submarine   => 0.0020f,  // ~7 deg/s
                    ShipType.Carrier     => 0.0012f,  // ~4 deg/s ✈️
                    _ => 0.0050f
                };
                
                float turnPower = TURN_SPEED * turnMult * dt;

                float turnSign = cross.Y > 0 ? 1 : -1;
                float turnAmount = Math.Min(MathF.Abs(1 - dot) * turnPower, maxTurnCap);
                
                if (MathF.Abs(1 - dot) > 0.01f)
                {
                    Quaternion turnDelta = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turnSign * turnAmount);
                    t.Rotation = Quaternion.Normalize(t.Rotation * turnDelta);
                    _physics.SetPose(rb.Handle, t.Position, t.Rotation);
                }

                // 4. Thrust (Smart Throttle) 🚂
                float throttle = 0.0f;
                // Forward cone ( +/- 60 degrees)
                if (dot > 0.5f) 
                {
                    throttle = 1.0f;
                    if (dist < 30.0f) throttle = dist / 30.0f; 
                }
                // Turning circle (maintain some speed to turn)
                else if (dot > -0.5f)
                {
                    throttle = 0.2f; // Low speed turn
                }
                else // Target is behind -> REVERSE/BRAKE
                {
                    throttle = -0.3f; // Reverse engines
                }

                Vector3 engineForce = currentForward * throttle * ACCELERATION * rb.Mass;
                Vector3 dragForce = -currentVelocity * DRAG * rb.Mass;

                // CRITICAL: Force wake-up and initial kick for flagship to prevent simulation stalls ⚓⚡
                _physics.ApplyImpulse(rb.Handle, (engineForce + dragForce) * dt);
                _physics.WakeUp(rb.Handle); 
                
                // Velocity Check
                Vector3 finalVel = _physics.GetLinearVelocity(rb.Handle);
                float speed = finalVel.Length();

                if (ship.Role == ShipRole.Flagship && speed < 1.0f && throttle > 0.5f)
                {
                    // Emergency Nudge 🚀
                    _physics.SetLinearVelocity(rb.Handle, currentForward * 5.0f);
                    speed = 5.0f;
                }

                if (speed > MAX_SPEED)
                {
                    _physics.SetLinearVelocity(rb.Handle, Vector3.Normalize(finalVel) * MAX_SPEED);
                    speed = MAX_SPEED;
                }

                // 🛑 TELEMETRY: Continuous Flagship Logging for verification
                if (ship.Role == ShipRole.Flagship && Environment.TickCount % 5000 < 50)
                {
                    Console.WriteLine($"[SHIP {ship.FleetId}] VEL: {speed:F2} | POS: {currentPos:F1} | TARGET_Z: {targetPos.Z:F0} | DIST: {dist:F0}");
                }

                // 🌊 SHIP WAKE TRAILS — white foam behind moving ships
                if (speed > 5.0f && _rnd.NextDouble() < 0.3) // 30% chance per frame to avoid spam
                {
                    // Wake spawns at stern (behind ship)
                    Vector3 sternPos = currentPos - currentForward * 8.0f;
                    sternPos.Y = -2.5f; // Waterline
                    
                    // Scale with ship class
                    float wakeScale = ship.Type switch
                    {
                        ShipType.Battleship  => 4.0f,
                        ShipType.Carrier     => 3.5f,
                        ShipType.Cruiser     => 2.5f,
                        ShipType.Destroyer   => 1.5f,
                        ShipType.TorpedoBoat => 1.0f,
                        ShipType.Submarine   => ship.IsSubmerged ? 0.5f : 1.2f,
                        _ => 2.0f
                    };
                    
                    // Wake fades outward and backward
                    float sideSpread = ((float)_rnd.NextDouble() - 0.5f) * wakeScale * 2.0f;
                    Vector3 sideDir = Vector3.Cross(currentForward, Vector3.UnitY);
                    Vector3 wakeVel = -currentForward * 3.0f + sideDir * sideSpread + Vector3.UnitY * 0.3f;
                    
                    _world.Create(
                        new Transform(sternPos + sideDir * sideSpread) { Scale = new Vector3(wakeScale * 0.8f) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.4f), ShaderId = "unlit" },
                        new Particle(wakeVel, new Vector4(0, 0, 0, -0.25f), 2.0f, 0f),
                        new Lifetime(2.0f)
                    );
                }

                // 5. Stabilize Y (Buoyancy)
                Vector3 vel = _physics.GetLinearVelocity(rb.Handle);
                float desiredY = ship.IsSubmerged ? -5.0f : -3.0f; // Surface ships sit with hull partially submerged
                float yDiff = desiredY - currentPos.Y;
                float lift = yDiff * 15.0f * rb.Mass; 
                float damp = -vel.Y * 3.0f * rb.Mass; 
                _physics.ApplyImpulse(rb.Handle, new Vector3(0, (lift + damp) * dt, 0));

                // 6. 🌊 SUBMARINE STEALTH STATE MACHINE
                if (ship.Type == ShipType.Submarine)
                {
                    if (ship.SubmergeTimer > 0)
                    {
                        // Surfaced — counting down to re-submerge
                        ship.SubmergeTimer -= dt;
                        ship.IsSubmerged = false;
                        ship.SubmergedAlpha = MathF.Min(ship.SubmergedAlpha + dt * 2.0f, 1.0f); // Fade in
                        
                        if (ship.SubmergeTimer <= 0)
                        {
                            ship.IsSubmerged = true;
                            ship.SubmergeTimer = 0;
                        }
                    }
                    else
                    {
                        // Submerged — ghost mode
                        ship.IsSubmerged = true;
                        ship.SubmergedAlpha = MathF.Max(ship.SubmergedAlpha - dt * 1.5f, 0.15f); // Fade out

                        // 30% speed penalty underwater
                        if (speed > MAX_SPEED * 0.7f)
                        {
                            _physics.SetLinearVelocity(rb.Handle, Vector3.Normalize(finalVel) * MAX_SPEED * 0.7f);
                        }
                    }

                    // Apply ghost opacity to renderer
                    if (_world.Has<MeshRenderer>(e))
                    {
                        ref var mr = ref _world.Get<MeshRenderer>(e);
                        var c = mr.Color;
                        c.W = ship.SubmergedAlpha;
                        mr.Color = c;
                    }
                }
            });

            if (Environment.TickCount % 2000 < 50) Console.WriteLine($"[SHIP_MOVE] Entities matched: {debugCount}");
            
            // === RAMMING ATTACKS 💥 ===
            ProcessRammingAttacks(dt);
        }

        // ============================================================
        // 💥 RAMMING ATTACK — desperate low-HP ships ram enemies
        // ============================================================
        private HashSet<int> _hasRammed = new();
        
        private void ProcessRammingAttacks(float dt)
        {
            var shipData = new System.Collections.Generic.List<(int id, Vector3 pos, int fleetId, float hpRatio, ShipType type, bool sinking)>();
            var query = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (ship.IsSinking || h.IsDead) return;
                shipData.Add((e.Id, t.Position, ship.FleetId, h.Current / h.Max, ship.Type, ship.IsSinking));
            });
            
            for (int i = 0; i < shipData.Count; i++)
            {
                if (shipData[i].hpRatio > 0.15f) continue; // Only below 15% HP
                if (_hasRammed.Contains(shipData[i].id)) continue;
                if (shipData[i].sinking) continue;
                
                for (int j = 0; j < shipData.Count; j++)
                {
                    if (i == j) continue;
                    if (FleetHelper.IsAllied(shipData[i].fleetId, shipData[j].fleetId)) continue;
                    
                    float dist = Vector3.Distance(shipData[i].pos, shipData[j].pos);
                    if (dist < 60.0f) // Close enough to ram!
                    {
                        _hasRammed.Add(shipData[i].id);
                        
                        float ramDmg = shipData[i].type switch
                        {
                            ShipType.Battleship => 800.0f,
                            ShipType.Cruiser => 400.0f,
                            ShipType.Destroyer => 200.0f,
                            _ => 150.0f
                        };
                        
                        // Apply damage to target via query
                        int targetId = shipData[j].id;
                        int rammerFleet = shipData[i].fleetId;
                        ShipType rammerType = shipData[i].type;
                        Vector3 impactPos = (shipData[i].pos + shipData[j].pos) * 0.5f;
                        
                        var dmgQuery = new QueryDescription().WithAll<ShipComponent, Health>();
                        _world.Query(in dmgQuery, (Entity te, ref ShipComponent ts, ref Health th) =>
                        {
                            if (te.Id == targetId)
                            {
                                th.Current -= ramDmg;
                                BattleLog.Add($"💥 {FleetHelper.GetFleetLabel(rammerFleet)} {rammerType} RAMS {FleetHelper.GetFleetLabel(ts.FleetId)} {ts.Type}! (-{(int)ramDmg})", BattleLogType.Critical);
                            }
                        });
                        
                        // Self-damage (rammer takes 50% of ram damage)
                        int rammerId = shipData[i].id;
                        _world.Query(in dmgQuery, (Entity re, ref ShipComponent rs, ref Health rh) =>
                        {
                            if (re.Id == rammerId) rh.Current -= ramDmg * 0.5f;
                        });
                        
                        // Massive impact VFX
                        for (int p = 0; p < 15; p++)
                        {
                            Vector3 dir = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 2f,
                                0.3f + Random.Shared.NextSingle(),
                                (Random.Shared.NextSingle() - 0.5f) * 2f);
                            _world.Create(
                                new Transform(impactPos + dir * 5f) { Scale = new Vector3(3.0f + Random.Shared.NextSingle() * 5.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(0.8f, 0.9f, 1.0f, 0.7f), ShaderId = "unlit" },
                                new Particle(dir * 30f, new Vector4(0, 0, 0, -0.3f), 2.0f, -1.0f),
                                new Lifetime(2.0f)
                            );
                        }
                        break; // One ram per frame
                    }
                }
            }
        }
    }
}
