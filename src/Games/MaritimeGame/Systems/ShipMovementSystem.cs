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
        private System.Collections.Generic.List<(int id, Vector3 pos, float mass, BepuPhysics.BodyHandle handle, int fleetId)> _shipPositions = new(); // Cached — no GC

        private readonly QueryDescription _moveQuery;
        private readonly QueryDescription _rammingQuery;
        private readonly QueryDescription _rammingDmgQuery;

        public ShipMovementSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
            _moveQuery = new QueryDescription().WithAll<ShipComponent, Transform, RigidBody>();
            _rammingQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _rammingDmgQuery = new QueryDescription().WithAll<ShipComponent, Health>();
        }

        public void Update(float dt)
        {
            var query = _moveQuery;
            _totalTime += dt;
            
            float mapWidth = MapCreator.Width * MapCreator.TileSize;
            float mapHeight = MapCreator.Height * MapCreator.TileSize;
            float minX = MAP_MARGIN;
            float maxX = mapWidth - MAP_MARGIN;
            float minZ = MAP_MARGIN;
            float maxZ = mapHeight - MAP_MARGIN;

            // === ANTI-COLLISION: Collect all ship positions first ===
            const float MIN_SEPARATION = 600.0f;  // Ships must stay 600m apart — user tuned
            const float HARD_PUSH_DIST = 60.0f;   // Below this, push apart directly
            const float REPULSION_FORCE = 2000000.0f; // 2M — reduced from 10M to stop fighting formation
            _shipPositions.Clear(); // Cached list — no per-frame allocation
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref RigidBody rb) =>
            {
                if (!rb.IsCreated || ship.IsSinking) return;
                if (ship.Type == ShipType.Submarine) return;
                _shipPositions.Add((e.Id, t.Position, rb.Mass, rb.Handle, ship.FleetId));
            });

            // Apply repulsion forces + hard correction between nearby same-fleet ships
            for (int i = 0; i < _shipPositions.Count; i++)
            {
                for (int j = i + 1; j < _shipPositions.Count; j++)
                {
                    if (_shipPositions[i].fleetId != _shipPositions[j].fleetId) continue;
                    Vector3 diff = _shipPositions[i].pos - _shipPositions[j].pos;
                    diff.Y = 0;
                    float dist = diff.Length();
                    if (dist < MIN_SEPARATION && dist > 0.1f)
                    {
                        Vector3 pushDir = Vector3.Normalize(diff);
                        float overlap = 1.0f - (dist / MIN_SEPARATION);
                        float strength = overlap * overlap * REPULSION_FORCE * dt;
                        _physics.ApplyImpulse(_shipPositions[i].handle, pushDir * strength);
                        _physics.ApplyImpulse(_shipPositions[j].handle, -pushDir * strength);
                    }
                }
            }
            
            int debugCount = 0;
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref RigidBody rb) =>
            {
                if (!rb.IsCreated) return; 
                if (!_world.Has<AIBehavior>(e)) return;
                // Submarines now processed here for movement + state machine (line 316+)
                ref var ai = ref _world.Get<AIBehavior>(e);

                debugCount++;

                // ⚓ WATERLINE CLAMP — ships NEVER sink below Y=0
                if (t.Position.Y < 0)
                    t.Position = new Vector3(t.Position.X, 0, t.Position.Z);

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

                // Friendly collision handled by physics repulsion (10M at 600m)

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

                // 🔧 SUBSYSTEM DAMAGE: Damaged steering reduces turn rate
                if (_world.Has<ShipSubsystems>(e))
                {
                    var subsys = _world.Get<ShipSubsystems>(e);
                    turnPower *= subsys.TurnFactor;
                }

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
                // Turning circle (maintain speed to power through turns)
                else if (dot > -0.8f)
                {
                    throttle = 0.4f; // Maintain 40% speed during turns (was 20% — too slow, caused stalling)
                }
                else // Target is directly behind -> REVERSE/BRAKE
                {
                    throttle = -0.1f; // Gentle reverse (was -0.3 — too aggressive)
                }

                Vector3 engineForce = currentForward * throttle * ACCELERATION * rb.Mass;

                // 🔧 SUBSYSTEM DAMAGE: Damaged engines reduce thrust
                if (_world.Has<ShipSubsystems>(e))
                {
                    var subsys = _world.Get<ShipSubsystems>(e);
                    engineForce *= subsys.SpeedFactor;
                }

                // 🚩 SIGNAL FLAG: SPEED_BOOST — +20% thrust for 30s
                if (ship.SpeedBoostTimer > 0)
                {
                    engineForce *= 1.2f;
                    ship.SpeedBoostTimer -= dt;
                }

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



                // 🌊 SHIP WAKE TRAILS — white foam behind moving ships
                if (speed > 5.0f && _rnd.NextDouble() < 0.10) // 10% per frame — visible but lightweight
                {
                    // Wake spawns at stern (behind ship)
                    Vector3 sternPos = currentPos - currentForward * 8.0f;
                    sternPos.Y = 0.5f; // Just above waterline for visibility
                    
                    // Scale with ship class
                    float wakeScale = ship.Type switch
                    {
                        ShipType.Battleship  => 8.0f,
                        ShipType.Carrier     => 7.0f,
                        ShipType.Cruiser     => 5.0f,
                        ShipType.Destroyer   => 3.0f,
                        ShipType.TorpedoBoat => 2.0f,
                        ShipType.Submarine   => ship.IsSubmerged ? 1.0f : 2.5f,
                        _ => 4.0f
                    };
                    
                    // Wake fades outward and backward
                    float sideSpread = ((float)_rnd.NextDouble() - 0.5f) * wakeScale * 2.0f;
                    Vector3 sideDir = Vector3.Cross(currentForward, Vector3.UnitY);
                    
                    // Render in OPAQUE pass (no Particle component) to avoid ocean depth buffer occlusion
                    _world.Create(
                        new Transform(sternPos + sideDir * sideSpread) { Scale = new Vector3(wakeScale) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.95f, 0.97f, 1.0f, 0.9f), ShaderId = "unlit" },
                        new Lifetime(1.5f)
                    );
                }

                // 5. WATERLINE CLAMP — force Y position EVERY frame (unconditional)
                float desiredY = ship.IsSubmerged ? -5.0f : 0.0f;
                currentPos.Y = desiredY;
                t.Position = currentPos;
                
                // 5b. ROTATION CORRECTION — strip pitch/roll from physics, keep only yaw
                // Prevents ships from tilting wildly from collisions
                if (!ship.IsSinking)
                {
                    Vector3 fwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                    fwd.Y = 0;
                    if (fwd.LengthSquared() > 0.001f)
                    {
                        fwd = Vector3.Normalize(fwd);
                        float yaw = MathF.Atan2(fwd.X, fwd.Z);
                        t.Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0);
                    }
                }

                // Sync clamped position back to physics body — prevents gravity drift
                _physics.SetPose(rb.Handle, t.Position, t.Rotation);
                // Also kill any vertical velocity to stop gravity accumulation
                Vector3 vel = _physics.GetLinearVelocity(rb.Handle);
                if (MathF.Abs(vel.Y) > 0.1f)
                    _physics.SetLinearVelocity(rb.Handle, new Vector3(vel.X, 0, vel.Z));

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

            // Removed: Console output for entity match count (perf)
            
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
            var query = _rammingQuery;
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
                        
                        var dmgQuery = _rammingDmgQuery;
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
                        
                        // Massive impact VFX — reduced to 3 (was 15)
                        for (int p = 0; p < 3; p++)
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
