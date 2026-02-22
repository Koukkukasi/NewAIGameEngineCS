using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class ProjectileSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private float _totalTime = 0;

        private struct HitData
        {
            public Entity ProjEntity;
            public Projectile Proj;
            public Entity TargetEntity;
            public Vector3 ImpactPos;
        }

        public ProjectileSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        public void Update(float deltaTime)
        {
            _totalTime += deltaTime;
            
            var projCount = 0;
            var toDestroy = new List<Entity>();
            var hits = new List<HitData>();
            var chestHits = new List<(Entity ChestEnt, int ShooterId, Entity ProjEnt)>(); // 🎁 Chest hit collection

            // 1. COLLECT POTENTIAL TARGETS (Optimized Spatial Pass) 🎯
            var targets = new List<(Entity Ent, Vector3 Pos, FactionType Faction)>();
            _world.Query(new QueryDescription().WithAll<Transform, Health, Faction>(), (Entity e, ref Transform t, ref Health h, ref Faction f) =>
            {
                if (!h.IsDead) targets.Add((e, t.Position, f.Type));
            });
            
            // 🎁 ALSO COLLECT TREASURE CHESTS AS TARGETS (for projectile collection!)
            var chestTargets = new List<(Entity Ent, Vector3 Pos)>();
            _world.Query(new QueryDescription().WithAll<TreasureChest, Transform>(), (Entity e, ref Transform t, ref TreasureChest chest) =>
            {
                if (!chest.IsOpen) chestTargets.Add((e, t.Position));
            });

            // DEBUG: Log target count periodically 🔍
            if (_totalTime % 2.0f < 0.016f)
                Console.WriteLine($"[ProjectileSystem] Targets: {targets.Count} | ChestTargets: {chestTargets.Count} | Enemies: {targets.Count(t => t.Faction == FactionType.Enemy)}");

            // 2. Projectile Update (NO PHYSICS — uses Projectile.Velocity directly)
            var projQuery = new QueryDescription().WithAll<Projectile, Transform, MeshRenderer>();
            _world.Query(in projQuery, (Entity projEntity, ref Projectile proj, ref Transform projT, ref MeshRenderer renderer) => 
            {
                projCount++;
                
                Vector3 velocity = proj.Velocity;
                float speed = velocity.Length();
                if (speed < 0.01f || !float.IsFinite(speed)) { toDestroy.Add(projEntity); return; }
                
                // Telemetry and opacity fix
                Vector4 pColor = renderer.Color;
                if (proj.Faction == FactionType.Enemy) 
                {
                    pColor = new Vector4(1.0f, 0.4f, 0.0f, 1.0f); // Solid Orange
                }
                renderer.Color = pColor;
                
                // --- PROJECTILE MOVEMENT ---
                Vector3 flatVel = new Vector3(velocity.X, 0, velocity.Z);
                Vector3 dir = flatVel.LengthSquared() > 0.01f ? Vector3.Normalize(flatVel) : Vector3.UnitZ;
                if (!float.IsFinite(projT.Position.X) || !float.IsFinite(projT.Position.Z)) { toDestroy.Add(projEntity); return; }

                if (proj.IsBallistic)
                {
                    // Ballistic arc — apply gravity to Y velocity (MUST match NavalCombatSystem GRAVITY=10.0f)
                    proj.Velocity = new Vector3(velocity.X, velocity.Y - 10.0f * deltaTime, velocity.Z);
                    projT.Position += proj.Velocity * deltaTime;
                    
                    // Destroy when hitting water — SPAWN WATER COLUMN SPLASH 💦
                    if (projT.Position.Y < 0.5f)
                    {
                        // Water column splash — towering white spray
                        Vector3 splashPos = new Vector3(projT.Position.X, 0.5f, projT.Position.Z);
                        float splashScale = projT.Scale.X > 2.5f ? 6.0f : 3.0f; // Bigger shells = bigger splash
                        
                        // Main water column shooting upward
                        for (int s = 0; s < 5; s++)
                        {
                            float colSize = splashScale * (1.0f - s * 0.15f);
                            Vector3 colVel = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 3f,
                                15f + Random.Shared.NextSingle() * 20f + s * 3f,
                                (Random.Shared.NextSingle() - 0.5f) * 3f);
                            _world.Create(
                                new Transform(splashPos + Vector3.UnitY * s * 1.5f) { Scale = new Vector3(colSize) },
                                new MeshRenderer("sphere") { Color = new Vector4(0.8f, 0.9f, 1.0f, 0.7f), ShaderId = "unlit" },
                                new Particle(colVel, new Vector4(0, 0, 0, -0.25f), colSize * 0.1f, -0.8f),
                                new Lifetime(2.0f)
                            );
                        }
                        // Radial spray ring at base
                        for (int r = 0; r < 6; r++)
                        {
                            float ang = r * MathF.PI * 2f / 6f;
                            Vector3 ringVel = new Vector3(MathF.Cos(ang) * 8f, 4f, MathF.Sin(ang) * 8f);
                            _world.Create(
                                new Transform(splashPos) { Scale = new Vector3(2.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(0.7f, 0.85f, 1.0f, 0.5f), ShaderId = "unlit" },
                                new Particle(ringVel, new Vector4(0, 0, 0, -0.3f), 0.3f, -0.5f),
                                new Lifetime(1.2f)
                            );
                        }
                        toDestroy.Add(projEntity);
                        return;
                    }
                }
                else
                {
                    // Direct fire — flat trajectory at TargetHeight (2.0f for cannons, 0.0f for torpedoes)
                    float dist = speed * deltaTime;
                    projT.Position += dir * dist;
                    projT.Position = new Vector3(projT.Position.X, proj.TargetHeight, projT.Position.Z);
                }

                // 🌈 TRAIL — visible streak line (maritime mode only — tank mode uses ProjectileTrail)
                if (GameEngine.Instance?.IsMaritimeMode == true)
                {
                    bool isTorpedo = proj.TargetHeight >= 2.5f && !proj.IsBallistic; // Torpedoes travel at Y=3.0
                    float trailInterval = isTorpedo ? 0.01f : 0.015f;
                    
                    proj.TrailTimer += deltaTime;
                    if (proj.TrailTimer > trailInterval)
                    {
                        proj.TrailTimer = 0;
                        
                        if (isTorpedo)
                        {
                            // 🌊 TORPEDO WAKE — dense white V-shaped trail at water surface
                            Vector3 wakePos = new Vector3(projT.Position.X, 0.1f, projT.Position.Z);
                            Vector3 flatDir = Vector3.Normalize(new Vector3(velocity.X, 0, velocity.Z));
                            Vector3 sideDir = Vector3.Cross(Vector3.UnitY, flatDir);
                            
                            // Center wake line
                            _world.Create(
                                new Transform(wakePos) { Scale = new Vector3(3.0f, 0.15f, 3.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.7f), ShaderId = "unlit" },
                                new Lifetime(4.0f)
                            );
                            // V-wake sides (port and starboard)
                            for (int ws = -1; ws <= 1; ws += 2)
                            {
                                Vector3 sidePos = wakePos - flatDir * 2.0f + sideDir * ws * 2.5f;
                                _world.Create(
                                    new Transform(sidePos) { Scale = new Vector3(2.0f, 0.1f, 2.0f) },
                                    new MeshRenderer("sphere") { Color = new Vector4(0.85f, 0.9f, 1.0f, 0.45f), ShaderId = "unlit" },
                                    new Lifetime(3.5f)
                                );
                            }
                        }
                        else
                        {
                            // 🔥 Shell tracer trail — bright glowing streak that draws the arc
                            Vector4 trailColor = renderer.Color;
                            trailColor.W = 0.7f;
                            float trailScale = proj.IsBallistic ? 2.5f : 1.5f;
                            
                            // Main bright tracer
                            _world.Create(
                                new Transform(projT.Position) { Scale = new Vector3(trailScale) },
                                new MeshRenderer("sphere") { Color = trailColor, ShaderId = "unlit" },
                                new Particle(Vector3.Zero, new Vector4(trailColor.X * 0.5f, trailColor.Y * 0.3f, 0, 0), 1.0f, -0.8f),
                                new Lifetime(1.2f)
                            );
                            
                            // Faint smoke behind (shows arc path)
                            if (proj.IsBallistic)
                            {
                                _world.Create(
                                    new Transform(projT.Position) { Scale = new Vector3(1.0f) },
                                    new MeshRenderer("sphere") { Color = new Vector4(0.6f, 0.6f, 0.6f, 0.25f), ShaderId = "unlit" },
                                    new Particle(new Vector3(0, 0.5f, 0), new Vector4(0.3f, 0.3f, 0.3f, 0), 2.0f, -0.1f),
                                    new Lifetime(2.5f)
                                );
                            }
                        }
                    }
                }

                // --- OPTIMIZED HIT DETECTION 🎯 ---
                Entity foundEnemy = Entity.Null;
                float closestDist = float.MaxValue;
                Vector3 projPos = projT.Position;
                FactionType projFaction = proj.Faction;

                foreach (var target in targets)
                {
                    if (target.Faction == projFaction) continue; // Skip teammates 🤝
                    
                    // Skip tank entities — TankCombatSystem handles tank hits with precise radius
                    if (_world.IsAlive(target.Ent) && _world.Has<TankComponent>(target.Ent)) continue;

                    // Expanded AABB gate for NAVAL ships (Battleship is 251u long!) 🛳️
                    if (Math.Abs(target.Pos.X - projPos.X) > 150.0f || Math.Abs(target.Pos.Z - projPos.Z) > 150.0f) continue;

                    // XZ Distance for hit detection (ignores Y for tall targets)
                    float dXZ = MathF.Sqrt((projPos.X - target.Pos.X) * (projPos.X - target.Pos.X) + 
                                           (projPos.Z - target.Pos.Z) * (projPos.Z - target.Pos.Z));
                    
                    // Hit radius scales based on entity type
                    float hitRadius = 60.0f; // Base: ~half a destroyer length
                    if (_world.IsAlive(target.Ent) && _world.Has<ShipComponent>(target.Ent))
                    {
                        var tgtShip = _world.Get<ShipComponent>(target.Ent);
                        hitRadius = tgtShip.Type switch
                        {
                            ShipType.Battleship => 80.0f,  // 251u long ship
                            ShipType.Carrier    => 90.0f,  // 265u long ship
                            ShipType.Cruiser    => 65.0f,  // 205u long ship
                            ShipType.Destroyer  => 45.0f,  // 115u long ship
                            ShipType.TorpedoBoat => 20.0f, // 35u long ship
                            ShipType.Submarine  => 30.0f,  // 67u long ship
                            _ => 40.0f
                        };
                    }
                    
                    if (dXZ < hitRadius && dXZ < closestDist)
                    {
                        closestDist = dXZ;
                        foundEnemy = target.Ent;
                    }
                }
                
                if (foundEnemy != Entity.Null)
                {
                    hits.Add(new HitData { 
                        ProjEntity = projEntity, 
                        Proj = proj, 
                        TargetEntity = foundEnemy, 
                        ImpactPos = projT.Position
                    });
                }
                
                // 🎁 CHECK FOR CHEST HITS (Projectile Collection!)
                Entity hitChest = Entity.Null;
                float closestChestDist = float.MaxValue;
                foreach (var chest in chestTargets)
                {
                    float dXZ = MathF.Sqrt((projPos.X - chest.Pos.X) * (projPos.X - chest.Pos.X) + 
                                           (projPos.Z - chest.Pos.Z) * (projPos.Z - chest.Pos.Z));
                    if (dXZ < closestChestDist) closestChestDist = dXZ;
                    if (dXZ < 25.0f) // HUGE 25-unit hit radius for chests - almost impossible to miss!
                    {
                        hitChest = chest.Ent;
                        Console.WriteLine($"[PROJECTILE HIT CHEST!] Dist={dXZ:F1} - collecting for player {proj.OwnerId}!");
                        break;
                    }
                }
                
                // Debug: Log closest projectile to chest frequently
                if (closestChestDist < 100.0f && _totalTime % 0.5f < 0.016f)
                    Console.WriteLine($"[Proj→Chest] PROJECTILE at {closestChestDist:F0} units from nearest chest (chestTargets={chestTargets.Count})");
                
                if (hitChest != Entity.Null && _world.IsAlive(hitChest) && _world.Has<TreasureChest>(hitChest))
                {
                    int shooterId = proj.OwnerId;
                    chestHits.Add((hitChest, shooterId, projEntity));
                }
                
                if (foundEnemy == Entity.Null)
                {
                    // --- 🌊 WATER SPLASH DETECTION (Maritime Mode) ---
                    if (proj.IsBallistic && projT.Position.Y < 0.5f)
                    {
                        toDestroy.Add(projEntity);
                        SpawnSplash(projT.Position);
                    }
                    else
                    {
                        // No hit: Update rotation only if we move
                        projT.Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateLookAt(Vector3.Zero, dir, Vector3.UnitY));
                        
                        // (Existing Trail FX — maritime only)
                        if (GameEngine.Instance?.IsMaritimeMode == true && _world.Has<Projectile>(projEntity) && Random.Shared.Next(0, 3) == 0)
                        {
                            var trailColor = renderer.Color; 
                            trailColor.W = 0.3f; 
                            _world.Create(
                                new Transform(projT.Position) { Scale = new Vector3(0.4f) },
                                new MeshRenderer("cube") { Color = trailColor, ShaderId = "unlit" },
                                new Lifetime(0.15f)
                            );
                        }
                    }
                }
            });

            // DEBUG: Log projectile count every 2 seconds
            if (_totalTime % 2.0f < 0.016f)
                Console.WriteLine($"[ProjectileSystem] ACTIVE PROJECTILES: {projCount} | toDestroy: {toDestroy.Count}");

            foreach (var hit in hits)
            {
                if (_world.IsAlive(hit.ProjEntity)) 
                    HandleImpact(hit.ProjEntity, hit.Proj, hit.TargetEntity, hit.ImpactPos);
            }
            
            // 🎁 PROCESS CHEST HITS - Award powerups to shooters!
            foreach (var (chestEnt, shooterId, projEnt) in chestHits)
            {
                if (!_world.IsAlive(chestEnt) || !_world.Has<TreasureChest>(chestEnt)) continue;
                ref var chestComp = ref _world.Get<TreasureChest>(chestEnt);
                if (chestComp.IsOpen) continue;
                
                chestComp.IsOpen = true;
                var chestPos = _world.Get<Transform>(chestEnt).Position;
                
                // Copy to local vars for lambda capture
                var rewardType = chestComp.RewardType;
                var rewardAmount = chestComp.RewardAmount;
                
                // Find the shooter and award powerup
                _world.Query(new QueryDescription().WithAll<Player, Health>(), (Entity pEnt, ref Player p, ref Health h) =>
                {
                    if (p.PlayerId == shooterId)
                    {
                        switch (rewardType)
                        {
                            case ChestRewardType.Health:
                                h.Current = MathF.Min(h.Current + rewardAmount, h.Max);
                                Console.WriteLine($"[SHOT COLLECT] 🎁 Player {p.PlayerId} SHOT and got HEALTH! +{rewardAmount}");
                                break;
                            case ChestRewardType.XP:
                                p.CumulativeReward += rewardAmount;
                                ProgressionSystem.AwardXP(_world, pEnt, rewardAmount);
                                Console.WriteLine($"[SHOT COLLECT] 🎁 Player {p.PlayerId} SHOT and got XP! +{rewardAmount}");
                                break;
                            case ChestRewardType.SpeedBoost:
                                p.SpeedBoostTimer += rewardAmount;
                                Console.WriteLine($"[SHOT COLLECT] 🎁 Player {p.PlayerId} SHOT and got SPEED BOOST! +{rewardAmount}s ⚡");
                                break;
                            case ChestRewardType.DamageBoost:
                                p.DamageBoostTimer += rewardAmount;
                                Console.WriteLine($"[SHOT COLLECT] 🎁 Player {p.PlayerId} SHOT and got DAMAGE BOOST! +{rewardAmount}s ⚔️");
                                break;
                            case ChestRewardType.Invulnerability:
                                p.InvulnerabilityTimer += rewardAmount;
                                Console.WriteLine($"[SHOT COLLECT] 🎁 Player {p.PlayerId} SHOT and got INVULNERABILITY! +{rewardAmount}s 🛡️");
                                break;
                        }
                        
                        // Spawn floating text notification!
                        string buffText = rewardType switch {
                            ChestRewardType.SpeedBoost => $"SPEED BOOST {rewardAmount}s!",
                            ChestRewardType.DamageBoost => $"DAMAGE BOOST {rewardAmount}s!",
                            ChestRewardType.Invulnerability => $"INVULNERABLE {rewardAmount}s!",
                            ChestRewardType.XP => $"+{rewardAmount} XP!",
                            ChestRewardType.Health => $"+{rewardAmount} HP!",
                            _ => "LOOT!"
                        };
                        _world.Create(new Transform(chestPos + Vector3.UnitY * 4), 
                            new FloatingText(buffText, chestPos + Vector3.UnitY * 4, new Vector4(1, 1, 0, 1), 3f),
                            new Lifetime(3f));
                    }
                });
                
                // Destroy the chest entity PROPERLY and destroy the projectile
                if (_world.IsAlive(chestEnt)) 
                {
                    _world.Destroy(chestEnt);
                    Console.WriteLine($"[CHEST DESTROYED] 🗑️ Chest removed from world after collection!");
                }
                if (_world.IsAlive(projEnt)) CleanupProjectile(projEnt);
            }

            foreach (var e in toDestroy)
            {
                if (_world.IsAlive(e)) CleanupProjectile(e);
            }

            if (_totalTime % 5.0f < 0.016f && projCount > 0)
                Console.WriteLine($"[ProjectileSystem] Active Projectiles: {projCount}");
        }

        private void HandleImpact(Entity projEntity, Projectile proj, Entity targetEntity, Vector3 impactPos)
        {
            if (!_world.IsAlive(targetEntity)) 
            {
                CleanupProjectile(projEntity);
                return;
            }

            // Always destroy on hit to prevent bouncing 🛡️
            bool shouldDestroy = true;

            // Damage logic
            if (_world.Has<Health>(targetEntity))
            {
                ref var h = ref _world.Get<Health>(targetEntity);
                FactionType targetFaction = _world.Has<Faction>(targetEntity) ? _world.Get<Faction>(targetEntity).Type : FactionType.Neutral;

                bool isSelf = targetEntity.Id == proj.OwnerEntityId;
                bool isTeammate = targetFaction != FactionType.Neutral && targetFaction == proj.Faction;

                if (!isSelf && !isTeammate)
                {
                    // Check if target is an invulnerable main crystal
                    if (_world.Has<VoidCrystal>(targetEntity))
                    {
                        var crystal = _world.Get<VoidCrystal>(targetEntity);
                        if (!crystal.IsVulnerable)
                        {
                            // VISUAL FEEDBACK: "SHIELDED" 🛡️
                            if (Random.Shared.Next(5) == 0) // Don't spam text too much (1 in 5)
                            {
                                _world.Create(
                                    new Transform(impactPos + Vector3.UnitY * 2.0f),
                                    new FloatingText("🛡️ SHIELDED", impactPos + Vector3.UnitY * 2.0f, new Vector4(0.8f, 0.8f, 1.0f, 1.0f), 1.0f),
                                    new Floating(impactPos.Y + 2.0f, 0.5f, 1.0f, 0.5f)
                                );
                            }

                            if (Random.Shared.Next(30) < 1)
                                Console.WriteLine($"[BLOCKED] {crystal.TeamName} Ancient is INVULNERABLE! Destroy outer crystals first! 🛡️");
                            
                            CleanupProjectile(projEntity);
                            return;
                        }
                    }
                    
                    // 🛡️ CHECK PLAYER INVULNERABILITY
                    if (_world.Has<Player>(targetEntity))
                    {
                        var p = _world.Get<Player>(targetEntity);
                        if (p.InvulnerabilityTimer > 0)
                        {
                            CleanupProjectile(projEntity);
                            return; // Block damage! 🛡️
                        }
                    }
                    
                    // 💥 CRITICAL HIT SYSTEM — 25% chance for 5x damage! (NAVAL: Magazine detonation)
                    bool isCrit = Random.Shared.NextDouble() < 0.25;
                    float finalDamage = isCrit ? proj.Damage * 5.0f : proj.Damage;
                    h.Current -= finalDamage;
                    h.LastHitTime = _totalTime;
                    
                    // DEBUG: What did we hit? 🔍
                    string targetType = "Unknown";
                    if (_world.Has<VoidCrystal>(targetEntity)) targetType = "VOID_CRYSTAL";
                    else if (_world.Has<Enemy>(targetEntity)) targetType = "Enemy";
                    else if (_world.Has<Player>(targetEntity)) targetType = "Player";
                    else if (_world.Has<Loot>(targetEntity)) targetType = "Loot";
                    Console.WriteLine($"[HIT] Projectile hit {targetType} (Entity {targetEntity.Id}) for {finalDamage} DMG{(isCrit ? " CRIT!" : "")}. HP: {h.Current}/{h.Max}");

                    // 📜 BATTLE LOG — Ship hit events
                    if (_world.Has<ShipComponent>(targetEntity))
                    {
                        var ship = _world.Get<ShipComponent>(targetEntity);
                        string fleetName = FleetHelper.GetFleetLabel(ship.FleetId);
                        if (h.Current > 0)
                        {
                            BattleLog.Add($"{(isCrit ? "⚡" : "💥")} {fleetName} {ship.Type} hit! -{(int)finalDamage} dmg{(isCrit ? " CRIT!" : "")} ({(int)h.Current}/{(int)h.Max})", isCrit ? BattleLogType.Sunk : BattleLogType.Hit);
                        }
                    }

                    // --- 🛰️ FLOATING DAMAGE COUNTER ---
                    Vector4 dmgTextColor = isCrit ? new Vector4(1, 0.2f, 0, 1) : new Vector4(1, 1, 0, 1);
                    string dmgText = isCrit ? $"{(int)finalDamage} CRIT!" : $"-{(int)finalDamage}";
                    _world.Create(
                        new Transform(impactPos + Vector3.UnitY * 2.0f),
                        new FloatingText(dmgText, impactPos + Vector3.UnitY * 2.0f, dmgTextColor, isCrit ? 1.2f : 0.8f),
                        new Lifetime(isCrit ? 1.2f : 0.8f)
                    );

                    // ⚡ HIT FLASH — brief white burst (maritime only, tank mode uses TankCombatSystem VFX)
                    if (GameEngine.Instance?.IsMaritimeMode == true)
                    {
                        float hitFlashScale = isCrit ? 12.0f : 6.0f;
                        _world.Create(
                            new Transform(impactPos) { Scale = new Vector3(hitFlashScale) },
                            new MeshRenderer("sphere") { Color = new Vector4(1f, 1f, 1f, 0.9f), ShaderId = "unlit" },
                            new Lifetime(0.08f)
                        );
                        // Warm afterglow
                        _world.Create(
                            new Transform(impactPos) { Scale = new Vector3(hitFlashScale * 1.5f) },
                            new MeshRenderer("sphere") { Color = new Vector4(1f, 0.6f, 0.2f, 0.4f), ShaderId = "unlit" },
                            new Lifetime(0.15f)
                        );
                    }

                    // 🔥 RICOCHET SPARKS — orange fragments bouncing off hull
                    int sparkCount = isCrit ? 8 : 4;
                    for (int sp = 0; sp < sparkCount; sp++)
                    {
                        Vector3 sparkDir = Vector3.Normalize(new Vector3(
                            (float)Random.Shared.NextDouble() - 0.5f,
                            (float)Random.Shared.NextDouble() * 0.8f + 0.2f,
                            (float)Random.Shared.NextDouble() - 0.5f));
                        float sparkSpeed = 15f + (float)Random.Shared.NextDouble() * 25f;
                        _world.Create(
                            new Transform(impactPos) { Scale = new Vector3(0.6f + (float)Random.Shared.NextDouble() * 0.4f) },
                            new MeshRenderer("cube") { Color = new Vector4(1f, 0.7f + (float)Random.Shared.NextDouble() * 0.3f, 0.1f, 1f), ShaderId = "unlit" },
                            new Particle(sparkDir * sparkSpeed, new Vector4(0, 0, 0, -0.8f), 0, -0.01f),
                            new Lifetime(0.4f + (float)Random.Shared.NextDouble() * 0.3f)
                        );
                    }

                    // 🔥 FIRE IGNITION — crits have 40% chance to set ship ablaze!
                    if (isCrit && _world.Has<ShipComponent>(targetEntity) && Random.Shared.NextDouble() < 0.40)
                    {
                        ref var tgtShip = ref _world.Get<ShipComponent>(targetEntity);
                        if (!tgtShip.IsOnFire)
                        {
                            tgtShip.IsOnFire = true;
                            tgtShip.FireTimer = 8.0f; // Burns for 8 seconds
                            tgtShip.FireDamageAccum = 0;
                            string fleetName2 = FleetHelper.GetFleetLabel(tgtShip.FleetId);
                            BattleLog.Add($"🔥 {fleetName2} {tgtShip.Type} SET ABLAZE!", BattleLogType.Hit);
                        }
                    }

                    if (h.Current <= 0) 
                    {
                        RewardShooter(proj.OwnerId, 100.0f);
                        
                        // DESTROY THE ENEMY! 💀
                        Console.WriteLine($"[Combat] Entity {targetEntity.Id} KILLED by {proj.OwnerId} (HP: {h.Current})!");

                        // 📜 BATTLE LOG — Ship sunk!
                        if (_world.Has<ShipComponent>(targetEntity))
                        {
                            var ship = _world.Get<ShipComponent>(targetEntity);
                            string fleetName = FleetHelper.GetFleetLabel(ship.FleetId);
                            BattleLog.Add($"🔥 {fleetName} {ship.Type} SUNK!", BattleLogType.Sunk);
                        }

                        // LOOT DROP CHANCE! 🎁✨
                        if (_world.Has<Enemy>(targetEntity) && Random.Shared.NextDouble() < 0.15) // 15% Chance
                        {
                            if (GameEngine.Instance != null)
                            {
                                Engine.Services.MapCreator.SpawnSingleLoot(GameEngine.Instance, impactPos);
                                Console.WriteLine($"[Loot] Enemy dropped a gift! 🎁");
                            }
                        }
                        
                        // Death VFX
                        for (int i = 0; i < 15; i++)
                        {
                            var explodeDir = Vector3.Normalize(new Vector3(
                                (float)Random.Shared.NextDouble() - 0.5f, 
                                (float)Random.Shared.NextDouble(), 
                                (float)Random.Shared.NextDouble() - 0.5f));
                            _world.Create(
                               new Transform(impactPos) { Scale = Vector3.One * 0.8f },
                               new MeshRenderer("cube") { Color = new Vector4(1, 0.3f, 0, 1) },
                               new Particle(explodeDir * 20.0f, new Vector4(1, 0.2f, 0, 1), 0.5f, 15.0f),
                               new Lifetime(0.5f)
                            );
                        }
                        
                        // Remove physics body ONLY for non-ships and non-aircraft
                        // Ships: BattleOutcomeSystem handles physics cleanup during sinking
                        // Aircraft: AircraftSystem handles crash animation
                        if (!_world.Has<ShipComponent>(targetEntity) && !_world.Has<AircraftComponent>(targetEntity))
                        {
                            try 
                            {
                                if (_world.Has<RigidBody>(targetEntity))
                                {
                                    var rb = _world.Get<RigidBody>(targetEntity);
                                    if (rb.IsCreated) _physics.RemoveBody(rb.Handle);
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[Combat] Physics Cleanup Error: {ex.Message}");
                            }
                        }
                        
                        // 🎁 DROP LOOT (Delegated to CombatSystem cleanup if missed, but we do it here for impact closeness)
                        // ... Logic condensed to prevent double-loot ...
                        // Actually, let's LEAVE loot to CombatSystem cleanup loop to prevent duplicates! 
                        // We mark as dead (HP <=0) and let CombatSystem handle the Loot/Score lifecycle?
                        // NO, users expect instant feedback. We do it here.
                        
                        // ... (Loot Logic preserved) ...
                         var lootRoll = Random.Shared.NextDouble();
                        LootType lootType = lootRoll < 0.6 ? LootType.WeaponUpgrade : 
                                           (lootRoll < 0.9 ? LootType.ExperienceBoost : LootType.HealthExpansion);
                        float lootValue = lootType == LootType.ExperienceBoost ? 50.0f : 25.0f;
                        
                        var lootColor = lootType switch
                        {
                            LootType.WeaponUpgrade => new Vector4(1, 0.8f, 0, 1),
                            LootType.ExperienceBoost => new Vector4(0.8f, 0, 1, 1),
                            LootType.HealthExpansion => new Vector4(0, 1, 0.5f, 1),
                            _ => new Vector4(1, 1, 1, 1)
                        };

                        // Spawn loot (Low probability 5% to match new balance)
                        if (Random.Shared.NextDouble() < 0.05) 
                        {
                             float angle = (float)(Random.Shared.NextDouble() * MathF.PI * 2);
                            float dist = 4.0f;
                            Vector3 lootPos = impactPos + new Vector3(MathF.Cos(angle) * dist, 1.0f, MathF.Sin(angle) * dist); 
                            
                            GameEngine.Instance?.LootSystem?.SpawnLootCrate(lootPos, lootType, lootValue);
                            Console.WriteLine($"[Loot] Dropped {lootType} for Kill!");
                        }
                        
                        // SHIPS: Don't destroy - let BattleOutcomeSystem handle sinking animation!
                        if (_world.Has<ShipComponent>(targetEntity))
                        {
                            Console.WriteLine($"[Combat] Ship Entity {targetEntity.Id} is DEAD, sinking sequence initiated.");
                        }
                        // AIRCRAFT: Don't destroy - let AircraftSystem handle crash animation!
                        else if (_world.Has<AircraftComponent>(targetEntity))
                        {
                            Console.WriteLine($"[Combat] Aircraft Entity {targetEntity.Id} SHOT DOWN, crash sequence initiated.");
                        }
                        else
                        {
                            _world.Destroy(targetEntity);
                        }

                    }
                    else RewardShooter(proj.OwnerId, 5.0f);
                }
                else
                {
                    shouldDestroy = true; 
                }
            }

            if (!shouldDestroy) return;

            // Audio & VFX
            if (GameEngine.Instance?.Audio != null) GameEngine.Instance.Audio.PlaySound("impact", volume: 0.5f, position: impactPos); 

            // 💥 GLORIOUS EXPLOSION — maritime only (tank mode uses TankCombatSystem VFX)
            if (GameEngine.Instance?.IsMaritimeMode == true)
            {
                Vector4 expColor = (proj.Faction == FactionType.Enemy) ? new Vector4(1, 0.5f, 0, 1) : new Vector4(0, 0.5f, 1, 1);
                GameEngine.Instance?.SpawnExplosion(impactPos, 15.0f, expColor); 

                // Spawn Debris (legacy small sparks kept for detail)
                for (int i = 0; i < 10; i++)
                {
                    var sparkDir = Vector3.Normalize(new Vector3((float)Random.Shared.NextDouble() - 0.5f, (float)Random.Shared.NextDouble(), (float)Random.Shared.NextDouble() - 0.5f));
                    _world.Create(
                       new Transform(impactPos) { Scale = Vector3.One * 1.5f },
                       new MeshRenderer("cube") { Color = new Vector4(1, 0.8f, 0, 1) },
                       new Particle(sparkDir * 12.0f, new Vector4(1, 0.5f, 0, 1), 0.3f, 20.0f),
                       new Lifetime(0.3f)
                   );
                }
            }

            CleanupProjectile(projEntity);
        }

        private void CleanupProjectile(Entity projEntity)
        {
            if (!_world.IsAlive(projEntity)) return;
            if (_world.Has<RigidBody>(projEntity))
            {
                var rb = _world.Get<RigidBody>(projEntity);
                if (rb.IsCreated) _physics.RemoveBody(rb.Handle);
            }
            _world.Destroy(projEntity);
        }

        private void RewardShooter(int ownerId, float amount)
        {
            _world.Query(new QueryDescription().WithAll<Player>(), (Entity e, ref Player p) => 
            {
                if (p.PlayerId == ownerId)
                {
                    p.LastReward += amount;
                    p.CumulativeReward += amount;
                    p.DisplayReward += amount; // 💎 Populating persistent HUD stat
                    if (amount >= 100.0f) 
                    {
                        p.Kills++; // 🎯 Incremental kill tracking
                        
                        // 🏆 TEAM KILL TRACKING for Win Condition
                        if (_world.Has<Faction>(e))
                        {
                            var faction = _world.Get<Faction>(e).Type;
                            if (faction == FactionType.Red)
                                GameStateSystem.RedTeamKills++;
                            else if (faction == FactionType.Blue)
                                GameStateSystem.BlueTeamKills++;
                            Console.WriteLine($"[Kill] ⚔️ Team {faction} scored! Red:{GameStateSystem.RedTeamKills} | Blue:{GameStateSystem.BlueTeamKills}");
                        }
                    }
                    ProgressionSystem.AwardXP(_world, e, amount * 0.5f); // 50% reward conversion to XP 🧪
                    
                    // 🧠📚 ADAPTIVE LEARNING: Update on kill
                    if (_world.Has<AIBehavior>(e) && amount >= 100.0f)
                    {
                        ref var ai = ref _world.Get<AIBehavior>(e);
                        ai.KillsThisLife++;
                        
                        // Boost bravery when getting kills (success = confidence)
                        ai.BraveryScore = Math.Clamp(ai.BraveryScore + 0.05f, 0, 1);
                        
                        // Increase accuracy confidence
                        ai.AccuracyConfidence = Math.Clamp(ai.AccuracyConfidence + 0.03f, 0, 1);
                        
                        // Track successful strafe direction
                        ai.SuccessfulStrafeDir = ai.StrafeDirection;
                        
                        if (Random.Shared.Next(50) < 1)
                            Console.WriteLine($"[Learning] AI learned from kill: Bravery={ai.BraveryScore:F2}, Accuracy={ai.AccuracyConfidence:F2} 🧠");
                    }
                }
            });
        }
        private void SpawnSplash(Vector3 position)
        {
            Vector3 splashPos = new Vector3(position.X, 0.1f, position.Z);
            
            // 🌊 Central Splash Column
            _world.Create(
                new Transform(splashPos) { Scale = new Vector3(2.0f, 8.0f, 2.0f) },
                new MeshRenderer("sphere") { Color = new Vector4(1, 1, 1, 0.8f) },
                new Lifetime(0.3f)
            );

            // 💦 Radial Spray
            for (int i = 0; i < 8; i++)
            {
                float angle = (float)i / 8f * MathF.PI * 2f;
                Vector3 sprayDir = new Vector3(MathF.Cos(angle), 1.5f, MathF.Sin(angle));
                _world.Create(
                    new Transform(splashPos) { Scale = new Vector3(0.8f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.6f) },
                    new Particle(sprayDir * 10f, new Vector4(0.9f, 0.95f, 1.0f, 0.6f), 0.6f, 15.0f),
                    new Lifetime(0.6f)
                );
            }
        }
    }
}
