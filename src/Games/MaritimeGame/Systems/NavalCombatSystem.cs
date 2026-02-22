using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    public class NavalCombatSystem : ISystem
    {
        private World _world;
        private Random _rnd = new Random();
        private const float GRAVITY = 10.0f; // Matches PhysicsSystem

        public NavalCombatSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            // PRE-COLLECT turret data per ship (position + barrel count)
            var shipTurretMap = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(Vector3 pos, int barrels)>>();
            var turretQuery = new QueryDescription().WithAll<ShipDetail, Transform>();
            _world.Query(in turretQuery, (ref ShipDetail td, ref Transform tt) =>
            {
                if (!td.IsTurret) return;
                int parentId = td.ParentShip.Id;
                if (!shipTurretMap.ContainsKey(parentId))
                    shipTurretMap[parentId] = new System.Collections.Generic.List<(Vector3, int)>();
                shipTurretMap[parentId].Add((tt.Position, td.BarrelCount));
            });

            var query = new QueryDescription().WithAll<ShipComponent, Weapon, Transform, RigidBody, Faction>();
            
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Weapon weapon, ref Transform t, ref RigidBody rb, ref Faction faction) =>
            {
                // Cooldown
                if (weapon.Cooldown > 0)
                {
                    weapon.Cooldown -= dt;
                    return;
                }

                // Carriers don't fire guns — aircraft do the work ✈️
                if (ship.Type == ShipType.Carrier) return;

                // NOTE: Ships fire when they have targets in range — no scout detection needed!
                // EnemyDetected ONLY gates aircraft deployment (in FleetCommandSystem/AircraftSystem).

                // 📦 AMMO CHECK: Can't fire with empty magazine!
                if (weapon.AmmoCount == 0) return; // -1 = unlimited

                // Check Target
                if (ship.TargetShipEntity == Entity.Null || !_world.IsAlive(ship.TargetShipEntity)) return;

                // 🌊 STEALTH CHECK: Can't target submerged subs unless Destroyer at close range
                if (_world.Has<ShipComponent>(ship.TargetShipEntity))
                {
                    var tgtShip = _world.Get<ShipComponent>(ship.TargetShipEntity);
                    if (tgtShip.IsSubmerged && ship.Type != ShipType.Destroyer)
                    {
                        ship.TargetShipEntity = Entity.Null;
                        return;
                    }
                    if (tgtShip.IsSubmerged && ship.Type == ShipType.Destroyer)
                    {
                        var tgtPos2 = _world.Get<Transform>(ship.TargetShipEntity).Position;
                        if (Vector3.Distance(t.Position, tgtPos2) > 300.0f)
                        {
                            ship.TargetShipEntity = Entity.Null;
                            return;
                        }
                    }
                }

                // Get Target Position — with LEAD TARGETING 🎯
                // Aim where enemy WILL BE when shell arrives, not where it is now
                var targetTransform = _world.Get<Transform>(ship.TargetShipEntity);
                var targetPos = targetTransform.Position;
                var myPos = t.Position;
                var dist = Vector3.Distance(myPos, targetPos);

                // LEAD CALCULATION: estimate target velocity from facing direction + ship speed
                if (_world.Has<AIBehavior>(ship.TargetShipEntity))
                {
                    // Estimate target velocity: forward direction × ship class speed
                    var tgtTransform = _world.Get<Transform>(ship.TargetShipEntity);
                    Vector3 tgtForward = Vector3.Transform(Vector3.UnitZ, tgtTransform.Rotation);
                    tgtForward.Y = 0;
                    if (tgtForward.LengthSquared() > 0.01f) tgtForward = Vector3.Normalize(tgtForward);
                    
                    // Speed estimate by ship class (from ShipMovementSystem MAX_SPEED = 80)
                    float estimatedSpeed = 50.0f; // Average cruising speed
                    if (_world.Has<ShipComponent>(ship.TargetShipEntity))
                    {
                        var tgtShip = _world.Get<ShipComponent>(ship.TargetShipEntity);
                        estimatedSpeed = tgtShip.Type switch
                        {
                            ShipType.Battleship  => 35.0f,
                            ShipType.Carrier     => 30.0f,
                            ShipType.Cruiser     => 50.0f,
                            ShipType.Destroyer   => 65.0f,
                            ShipType.TorpedoBoat => 70.0f,
                            ShipType.Submarine   => 25.0f,
                            _ => 50.0f
                        };
                    }
                    
                    Vector3 estimatedVelocity = tgtForward * estimatedSpeed;
                    float timeToImpact = Math.Min(dist / weapon.ProjectileSpeed, 8.0f);
                    Vector3 leadOffset = estimatedVelocity * timeToImpact;
                    // ±5% accuracy scatter for realistic gunnery
                    float accuracy = 0.95f + (float)_rnd.NextDouble() * 0.10f;
                    
                    // 📊 MORALE ACCURACY: Low morale = worse aim (up to 3x scatter)
                    float moraleMultiplier = 1.0f;
                    if (ship.Morale < 50.0f)
                    {
                        moraleMultiplier = 1.0f + (50.0f - ship.Morale) / 25.0f; // 1x at 50, 3x at 0
                    }
                    else if (ship.Morale > 80.0f)
                    {
                        moraleMultiplier = 0.8f; // High morale = tighter groupings
                    }
                    
                    // 🌫️ SMOKE SCREEN: 50% accuracy penalty if target is deploying smoke
                    if (_world.Has<ShipComponent>(ship.TargetShipEntity))
                    {
                        var tgtSmoke = _world.Get<ShipComponent>(ship.TargetShipEntity);
                        if (tgtSmoke.IsDeployingSmoke) moraleMultiplier *= 2.0f;
                    }
                    
                    // Apply scatter
                    float scatter = (1.0f - accuracy) * moraleMultiplier;
                    Vector3 scatterOffset = new Vector3(
                        (float)(_rnd.NextDouble() - 0.5) * scatter * dist * 0.1f,
                        0,
                        (float)(_rnd.NextDouble() - 0.5) * scatter * dist * 0.1f);
                    targetPos += leadOffset * accuracy + scatterOffset;
                    dist = Vector3.Distance(myPos, targetPos);
                }

                // Range Check (use original distance to actual target, not lead point)
                float actualDist = Vector3.Distance(myPos, targetTransform.Position);
                if (actualDist > weapon.Range) return;

                // 🌊 SUBMARINE: Surface when firing!
                if (ship.Type == ShipType.Submarine)
                {
                    ship.SubmergeTimer = 4.0f;
                    ship.IsSubmerged = false;
                    BattleLog.Add($"🌊 {FleetHelper.GetFleetLabel(ship.FleetId)} Submarine surfaced! Torpedoes away!", BattleLogType.Stealth);
                }
                
                // FIRE! — SALVO: Fire from ALL turrets, one shell per barrel 🎯💥
                if (shipTurretMap.TryGetValue(e.Id, out var turretDataList) && turretDataList.Count > 0)
                {
                    // Count total barrels for damage splitting
                    int totalBarrels = 0;
                    foreach (var td in turretDataList) totalBarrels += Math.Max(1, td.barrels);
                    
                    float dmgPerShell = weapon.Damage / totalBarrels;
                    float savedDmg = weapon.Damage;
                    weapon.Damage = dmgPerShell;
                    
                    foreach (var (tPos, barrelCount) in turretDataList)
                    {
                        // Direction perpendicular to fire line (for barrel spread)
                        Vector3 toTarget = Vector3.Normalize(targetPos - tPos);
                        Vector3 sideDir = Vector3.Cross(toTarget, Vector3.UnitY);
                        if (sideDir.LengthSquared() < 0.01f) sideDir = Vector3.UnitX;
                        sideDir = Vector3.Normalize(sideDir);
                        
                        float barrelSpacing = ship.Type == ShipType.Battleship ? 3.5f : 2.0f;
                        
                        for (int b = 0; b < Math.Max(1, barrelCount); b++)
                        {
                            // Offset each barrel slightly to the side
                            float xOff = (barrelCount <= 1) ? 0 : (b - (barrelCount - 1) / 2f) * barrelSpacing;
                            Vector3 barrelPos = tPos + sideDir * xOff;
                            FireWeapon(e, ref ship, ref weapon, barrelPos, targetPos, dist, faction.Type);
                        }
                    }
                    weapon.Damage = savedDmg;
                }
                else
                {
                    // Fallback: fire from ship center
                    Vector3 firingPos = t.Position + Vector3.UnitY * 10f;
                    FireWeapon(e, ref ship, ref weapon, firingPos, targetPos, dist, faction.Type);
                }
                weapon.Cooldown = weapon.FireRate + ((float)_rnd.NextDouble() * 0.2f);
                
                // 📦 AMMO DEPLETION — each salvo costs 1 ammo
                if (weapon.AmmoCount > 0)
                {
                    weapon.AmmoCount--;
                    if (weapon.AmmoCount == 0)
                    {
                        BattleLog.Add($"📦 {FleetHelper.GetFleetLabel(ship.FleetId)} {ship.Type} OUT OF AMMO!", BattleLogType.Status);
                    }
                }
                
                // 📜 BATTLE LOG — Weapon fired (only log torpedoes and heavy cannon to avoid spam)
                if (weapon.Type == WeaponType.Torpedo)
                {
                    BattleLog.Add($"⚓ {FleetHelper.GetFleetLabel(ship.FleetId)} {ship.Type} launched torpedo!", BattleLogType.Launch);
                }
            });

            // === ANTI-AIR COMBAT ✈️🔫 ===
            UpdateAntiAir(dt);
            
            // === TORPEDO SALVOS 🐟 ===
            ProcessTorpedoSalvos(dt);
        }

        private void FireWeapon(Entity owner, ref ShipComponent ship, ref Weapon weapon, Vector3 startPos, Vector3 targetPos, float dist, FactionType faction)
        {
            // Turret Position (Approximate, slightly above deck)
            Vector3 muzzlePos = startPos + Vector3.UnitY * 2.0f;
            
            Vector3 finalVelocity;
            bool isBallistic = false;

            if (weapon.Type == WeaponType.HeavyCannon)
            {
                // Ballistic Arc Calculation 📐
                // v^2 * sin(2*theta) / g = range
                // sin(2*theta) = (range * g) / v^2
                
                float v = weapon.ProjectileSpeed;
                float val = (dist * GRAVITY) / (v * v);
                val = Math.Clamp(val, -1f, 1f);
                // switch to LOW ARC for cannon-style trajectory 🎯
                // Low Solution: theta = 0.5 * asin(val)
                float angle = MathF.Asin(val) / 2.0f;

                // If out of range, clamp to 45 deg
                if (MathF.Abs(val) >= 0.99f) angle = MathF.PI / 4.0f; 

                // Direction on XZ plane
                Vector3 dir = Vector3.Normalize(new Vector3(targetPos.X - startPos.X, 0, targetPos.Z - startPos.Z));
                
                // Rotate direction up by angle
                Vector3 up = Vector3.UnitY;
                Vector3 side = Vector3.Cross(dir, up);
                Quaternion rot = Quaternion.CreateFromAxisAngle(side, -angle); // Negative because right-hand rule
                
                // Just construct velocity vector directly from angle
                // Vy = V * sin(theta)
                // Vxz = V * cos(theta)
                float vy = v * MathF.Sin(angle);
                float vxz = v * MathF.Cos(angle);
                
                finalVelocity = new Vector3(dir.X * vxz, vy, dir.Z * vxz);
                isBallistic = true;
            }
            else
            {
                // Direct Fire (Light Cannon / Torpedo)
                Vector3 dir = Vector3.Normalize(targetPos - muzzlePos);
                finalVelocity = dir * weapon.ProjectileSpeed;
            }

            // Spawn Projectile — distinct visuals per ship type 🚀
            float scale;
            Vector4 color;
            string shaderId;
            float targetHeight = 2.0f;

            switch (ship.Type)
            {
                case ShipType.Battleship:
                    // 💥 Heavy shells — warm orange, moderate glow
                    scale = 3.5f;
                    color = FleetHelper.IsRedSide(ship.FleetId) 
                        ? new Vector4(1.0f, 0.6f, 0.2f, 1.0f)   // Red fleet: fiery orange
                        : new Vector4(0.4f, 0.7f, 1.0f, 1.0f);  // Blue fleet: bright blue
                    shaderId = "unlit";
                    break;
                case ShipType.Cruiser:
                    // 🔵 Medium shells
                    scale = 2.5f;
                    color = FleetHelper.IsRedSide(ship.FleetId)
                        ? new Vector4(1.0f, 0.4f, 0.3f, 1.0f)   // Red fleet: red
                        : new Vector4(0.3f, 0.6f, 0.9f, 1.0f);  // Blue fleet: steel blue
                    shaderId = "lit";
                    break;
                case ShipType.Destroyer:
                    // 🟢 Fast tracers
                    scale = 1.5f;
                    color = FleetHelper.IsRedSide(ship.FleetId)
                        ? new Vector4(1.0f, 0.5f, 0.5f, 1.0f)   // Red fleet: pink-red
                        : new Vector4(0.5f, 1.0f, 0.5f, 1.0f);  // Blue fleet: green tracers
                    shaderId = "unlit";
                    break;
                default:
                    scale = 2.0f;
                    color = FleetHelper.IsRedSide(ship.FleetId) ? new Vector4(1, 0.3f, 0.1f, 1) : new Vector4(0.3f, 0.5f, 1, 1);
                    shaderId = "lit";
                    break;
            }

            // ⚓ TORPEDO LOGIC ⚓
            if (weapon.Type == WeaponType.Torpedo)
            {
                scale = 1.5f;
                color = new Vector4(0.1f, 0.4f, 0.4f, 1.0f); // Dark teal
                targetHeight = 3.0f; // Waterline — visible against ship hulls
                shaderId = "lit";
            }

            // Create Projectile Entity
            Vector3 scaleVec = new Vector3(scale);
            if (weapon.Type == WeaponType.Torpedo) scaleVec = new Vector3(0.5f, 0.5f, 4.0f); // Long and thin

            _world.Create(
                new Transform(muzzlePos) { Scale = scaleVec, Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(finalVelocity), Vector3.UnitY)) },
                new MeshRenderer("sphere") { Color = color, ShaderId = shaderId },
                new Projectile(ship.FleetId, owner.Id, faction, weapon.Damage, isBallistic: isBallistic, velocity: finalVelocity, targetHeight: targetHeight),
                new Lifetime(15.0f)
            );

            // Muzzle Flash / Splash 💥 or 💦
            if (weapon.Type == WeaponType.Torpedo)
            {
                 // SPLASH 💦
                 _world.Create(
                    new Transform(muzzlePos) { Scale = new Vector3(4.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.8f, 0.9f, 1.0f, 0.6f), ShaderId = "unlit" },
                    new Lifetime(0.5f)
                );
            }
            else
            {
                // Enhanced Muzzle Flash 💥 + SHOCKWAVE RING
                float flashScale = (ship.Type == ShipType.Battleship) ? 10.0f : (weapon.Type == WeaponType.HeavyCannon ? 6.0f : 3.5f);
                Vector3 flashPos = muzzlePos + Vector3.Normalize(finalVelocity) * 5f;
                
                // Primary flash — bright sphere
                _world.Create(
                    new Transform(flashPos) { Scale = new Vector3(flashScale) },
                    new MeshRenderer("sphere") { Color = new Vector4(1f, 0.95f, 0.6f, 0.95f), ShaderId = "unlit" },
                    new Lifetime(0.12f)
                );
                
                // Shockwave ring + afterglow removed for performance
            }

            // Smoke Puffs 💨 — 1 per shot
            {
                Vector3 particleVel = finalVelocity * 0.1f + new Vector3((float)_rnd.NextDouble()-0.5f, (float)_rnd.NextDouble()*1.5f, (float)_rnd.NextDouble()-0.5f) * 8f;
                float pScale = 1.5f + (float)_rnd.NextDouble() * 1.5f;
                if (ship.Type == ShipType.Battleship) pScale *= 1.3f;

                _world.Create(
                    new Transform(muzzlePos) { Scale = new Vector3(pScale) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.7f, 0.7f, 0.7f, 0.4f), ShaderId = "unlit" },
                    new Particle(particleVel, new Vector4(0, 0, 0, -0.3f), 1.0f, -0.02f),
                    new Lifetime(1.0f)
                );
            }
        }

        // ✈️ ANTI-AIR SYSTEM ✈️
        // Cruisers and Carriers with AntiAir weapons target enemy aircraft
        private void UpdateAntiAir(float dt)
        {
            var aaQuery = new QueryDescription().WithAll<ShipComponent, Weapon, Transform, Faction, Health>();
            var aircraftQuery = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();

            _world.Query(in aaQuery, (Entity e, ref ShipComponent ship, ref Weapon weapon, ref Transform t, ref Faction faction, ref Health h) =>
            {
                if (h.IsDead) return;
                if (weapon.Type != WeaponType.AntiAir) return;

                // AA cooldown
                if (weapon.Cooldown > 0) return; // Cooldown already decremented in main Update

                // Find nearest enemy aircraft
                Entity nearestAircraft = Entity.Null;
                float nearestDist = float.MaxValue;
                Vector3 nearestPos = Vector3.Zero;

                // Copy ref vars for lambda capture
                var myFaction = faction.Type;
                var myPos = t.Position;
                var aaRange = weapon.Range;

                _world.Query(in aircraftQuery, (Entity ae, ref AircraftComponent ac, ref Transform at, ref Health ah) =>
                {
                    if (ah.IsDead) return;
                    if (ac.Faction == myFaction) return; // Don't shoot friendly aircraft

                    float dist = Vector3.Distance(myPos, at.Position);
                    if (dist < aaRange && dist < nearestDist)
                    {
                        nearestDist = dist;
                        nearestAircraft = ae;
                        nearestPos = at.Position;
                    }
                });

                if (nearestAircraft == Entity.Null) return;

                // FIRE AA! 🔫✈️ — Burst of tracer rounds
                Vector3 muzzlePos = t.Position + Vector3.UnitY * 5.0f;
                Vector3 dir = Vector3.Normalize(nearestPos - muzzlePos);

                // Yellow/orange tracer rounds — burst of 3
                Vector4 tracerColor = new Vector4(1.0f, 0.9f, 0.2f, 1.0f);
                for (int burst = 0; burst < 3; burst++)
                {
                    Vector3 spread = new Vector3(
                        ((float)_rnd.NextDouble() - 0.5f) * 0.3f,
                        ((float)_rnd.NextDouble() - 0.5f) * 0.15f,
                        ((float)_rnd.NextDouble() - 0.5f) * 0.3f);
                    Vector3 velocity = (dir + spread) * weapon.ProjectileSpeed;

                    _world.Create(
                        new Transform(muzzlePos) { Scale = new Vector3(4.0f) }, // BIG visible tracers
                        new MeshRenderer("sphere") { Color = tracerColor, ShaderId = "unlit" },
                        new Projectile(ship.FleetId, e.Id, faction.Type, weapon.Damage,
                            isBallistic: false, velocity: velocity, targetHeight: nearestPos.Y),
                        new Lifetime(3.0f)
                    );
                }

                // 💥 AA Muzzle flash + tracer streaks
                _world.Create(
                    new Transform(muzzlePos) { Scale = new Vector3(6.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.8f, 0.3f, 0.9f), ShaderId = "unlit" },
                    new Lifetime(0.12f)
                );
                
                // AA tracer streaks — visible trails behind each round
                for (int s = 0; s < 2; s++)
                {
                    Vector3 streakPos = muzzlePos + dir * (s * 8f);
                    Vector4 streakColor = (s % 2 == 0) 
                        ? new Vector4(1.0f, 0.2f, 0.1f, 0.8f)   // Red tracer
                        : new Vector4(1.0f, 0.9f, 0.2f, 0.8f);  // Yellow tracer
                    _world.Create(
                        new Transform(streakPos) { Scale = new Vector3(1.5f, 1.5f, 3.0f) },
                        new MeshRenderer("sphere") { Color = streakColor, ShaderId = "unlit" },
                        new Particle(dir * weapon.ProjectileSpeed * 0.8f, new Vector4(0, 0, 0, -0.5f), 0, -0.02f),
                        new Lifetime(0.4f)
                    );
                }

                weapon.Cooldown = weapon.FireRate + ((float)_rnd.NextDouble() * 0.1f);
            });
        }

        // ============================================================
        // 🐟 TORPEDO SALVOS — submarines & torpedo boats fire spreads
        // ============================================================
        private float _torpedoSalvoTimer = 0;
        
        private void ProcessTorpedoSalvos(float dt)
        {
            _torpedoSalvoTimer += dt;
            if (_torpedoSalvoTimer < 20.0f) return; // Torpedo reload every 20s
            _torpedoSalvoTimer = 0;
            
            var query = new QueryDescription().WithAll<ShipComponent, Transform, Health, Weapon, Faction>();
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref Weapon w, ref Faction faction) =>
            {
                if (ship.IsSinking || h.IsDead) return;
                if (ship.Type != ShipType.Submarine && ship.Type != ShipType.TorpedoBoat && ship.Type != ShipType.Destroyer) return;
                
                // Find nearest enemy for torpedo targeting
                float bestDist = 3000.0f; // Torpedo range
                Vector3 bestTarget = Vector3.Zero;
                bool foundTarget = false;
                
                var targetQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
                Vector3 myPos = t.Position;
                int myFleet = ship.FleetId;
                
                _world.Query(in targetQuery, (ref ShipComponent ts, ref Transform tt, ref Health th) =>
                {
                    if (FleetHelper.IsAllied(myFleet, ts.FleetId) || ts.IsSinking || th.IsDead) return;
                    float d = Vector3.Distance(myPos, tt.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestTarget = tt.Position;
                        foundTarget = true;
                    }
                });
                
                if (!foundTarget) return;
                
                // Fire torpedo spread!
                int torpCount = ship.Type switch
                {
                    ShipType.Submarine => 3,
                    ShipType.TorpedoBoat => 4,
                    _ => 2 // Destroyer
                };
                
                float torpDmg = ship.Type == ShipType.Submarine ? 300.0f : 200.0f;
                float torpSpeed = 400.0f;
                float spreadAngle = 0.15f; // radians between torpedoes
                
                Vector3 baseDir = Vector3.Normalize(bestTarget - myPos);
                baseDir.Y = 0;
                if (baseDir.LengthSquared() < 0.01f) return;
                baseDir = Vector3.Normalize(baseDir);
                
                for (int i = 0; i < torpCount; i++)
                {
                    float angle = (i - (torpCount - 1) / 2.0f) * spreadAngle;
                    float cos = MathF.Cos(angle);
                    float sin = MathF.Sin(angle);
                    Vector3 torpDir = new Vector3(
                        baseDir.X * cos - baseDir.Z * sin,
                        0,
                        baseDir.X * sin + baseDir.Z * cos);
                    
                    Vector3 torpVel = torpDir * torpSpeed;
                    Vector3 spawnPos = myPos + torpDir * 15f;
                    spawnPos.Y = -1.0f; // Just below waterline
                    
                    _world.Create(
                        new Transform(spawnPos) { Scale = new Vector3(1.5f, 1.0f, 4.0f) },
                        new MeshRenderer("cube") { Color = new Vector4(0.7f, 0.7f, 0.7f, 0.6f), ShaderId = "unlit" },
                        new Projectile(ship.FleetId, e.Id, faction.Type, torpDmg, 
                            isBallistic: false, velocity: torpVel, targetHeight: -1.0f),
                        new Lifetime(20.0f) // Long travel time
                    );
                    
                    // Wake trail particle for each torpedo
                    _world.Create(
                        new Transform(spawnPos) { Scale = new Vector3(0.5f, 0.3f, 2.0f) },
                        new MeshRenderer("cube") { Color = new Vector4(1.0f, 1.0f, 1.0f, 0.3f), ShaderId = "unlit" },
                        new Particle(torpVel * 0.5f, new Vector4(0, 0, 0, -0.05f), 5.0f, -0.1f),
                        new Lifetime(5.0f)
                    );
                }
                
                string label = ship.Type == ShipType.Submarine ? "Sub" : ship.Type.ToString();
                BattleLog.Add($"🐟 {FleetHelper.GetFleetLabel(ship.FleetId)} {label} fires {torpCount} torpedo salvo!", BattleLogType.Hit);
            });
        }
    }
}
