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
        private List<Action> _deferredComboCreates = new();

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

            // (Debug logging removed for performance — was firing every hit and every 2s)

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
                        
                        // Water column splash — reduced to 2 particles (was 5)
                        for (int s = 0; s < 2; s++)
                        {
                            float colSize = splashScale * (1.0f - s * 0.2f);
                            Vector3 colVel = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 3f,
                                15f + Random.Shared.NextSingle() * 20f + s * 5f,
                                (Random.Shared.NextSingle() - 0.5f) * 3f);
                            _world.Create(
                                new Transform(splashPos + Vector3.UnitY * s * 2f) { Scale = new Vector3(colSize) },
                                new MeshRenderer("cube") { Color = new Vector4(0.8f, 0.9f, 1.0f, 0.7f), ShaderId = "unlit" },
                                new Particle(colVel, new Vector4(0, 0, 0, -0.25f), colSize * 0.1f, -0.8f),
                                new Lifetime(1.0f)
                            );
                        }
                        // Radial spray ring — reduced to 1 (was 3)
                        for (int r = 0; r < 1; r++) // reduced from 3
                        {
                            float ang = r * MathF.PI * 2f / 1f; // Adjust angle division if needed or just use random/fixed if 1
                            Vector3 ringVel = new Vector3(MathF.Cos(ang) * 8f, 4f, MathF.Sin(ang) * 8f);
                            _world.Create(
                                new Transform(splashPos) { Scale = new Vector3(2.0f) },
                                new MeshRenderer("cube") { Color = new Vector4(0.7f, 0.85f, 1.0f, 0.5f), ShaderId = "unlit" },
                                new Particle(ringVel, new Vector4(0, 0, 0, -0.3f), 0.3f, -0.5f),
                                new Lifetime(0.6f)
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
                    bool isTorpedo = proj.TargetHeight < 2.0f && !proj.IsBallistic;
                    float trailInterval = isTorpedo ? 0.08f : 0.12f; // Balanced trail frequency
                    
                    proj.TrailTimer += deltaTime;
                    if (proj.TrailTimer > trailInterval)
                    {
                        proj.TrailTimer = 0;
                        
                        if (isTorpedo)
                        {
                            // Torpedo wake — 1 entity (was 3)
                            Vector3 wakePos = new Vector3(projT.Position.X, 0.1f, projT.Position.Z);
                            _world.Create(
                                new Transform(wakePos) { Scale = new Vector3(3.0f, 0.15f, 3.0f) },
                                new MeshRenderer("cube") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.7f), ShaderId = "unlit" },
                                new Lifetime(2.0f)
                            );
                        }
                        else
                        {
                            // Shell tracer — 1 bright dot only (removed smoke trail)
                            Vector4 trailColor = renderer.Color;
                            trailColor.W = 0.7f;
                            float trailScale = proj.IsBallistic ? 6.0f : 4.0f;
                            _world.Create(
                                new Transform(projT.Position) { Scale = new Vector3(trailScale) },
                                new MeshRenderer("cube") { Color = trailColor, ShaderId = "unlit" },
                                new Particle(Vector3.Zero, new Vector4(trailColor.X * 0.5f, trailColor.Y * 0.3f, 0, 0), 1.0f, -0.8f),
                                new Lifetime(0.6f)
                            );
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
                    float hitRadius = 3.0f; // RPG scale: ~entity width (was 60 for naval)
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
                        // Removed: Console chest hit log (perf)
                        break;
                    }
                }
                
                // Debug: Log closest projectile to chest frequently
                if (closestChestDist < 100.0f && _totalTime % 0.5f < 0.016f)
                    // Removed: Console chest proximity log (perf)
                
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


            foreach (var hit in hits)
            {
                if (_world.IsAlive(hit.ProjEntity)) 
                    HandleImpact(hit.ProjEntity, hit.Proj, hit.TargetEntity, hit.ImpactPos);
            }
            
            // 🔥 Flush deferred combo text creates (SAFE — outside all queries)
            foreach (var action in _deferredComboCreates) action();
            _deferredComboCreates.Clear();
            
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
                                // Removed: Console health pickup log (perf)
                                break;
                            case ChestRewardType.XP:
                                p.CumulativeReward += rewardAmount;
                                ProgressionSystem.AwardXP(_world, pEnt, rewardAmount);
                                // Removed: Console XP pickup log (perf)
                                break;
                            case ChestRewardType.SpeedBoost:
                                p.SpeedBoostTimer += rewardAmount;
                                // Removed: Console speed boost log (perf)
                                break;
                            case ChestRewardType.DamageBoost:
                                p.DamageBoostTimer += rewardAmount;
                                // Removed: Console damage boost log (perf)
                                break;
                            case ChestRewardType.Invulnerability:
                                p.InvulnerabilityTimer += rewardAmount;
                                // Removed: Console invulnerability log (perf)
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
                    // Removed: Console chest destroyed log (perf)
                }
                if (_world.IsAlive(projEnt)) CleanupProjectile(projEnt);
            }

            foreach (var e in toDestroy)
            {
                if (_world.IsAlive(e)) CleanupProjectile(e);
            }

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


                            // Removed: Console crystal blocked log (perf)
                            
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
                    
                    // 💥 CRITICAL HIT SYSTEM + 🎲 CriticalEye PASSIVE!
                    bool isNavalShip = _world.Has<ShipComponent>(targetEntity);
                    double critChance = isNavalShip ? 0.08 : 0.25;
                    float critMult   = isNavalShip ? 2.0f : 2.0f;
                    
                    // 🎲 Feature #1: CriticalEye passive adds crit chance!
                    Entity shooterEnt = Entity.Null;
                    bool shooterIsPlayer = false;
                    Player shooterPlayer = default;
                    var shooterQ = new QueryDescription().WithAll<Player>();
                    _world.Query(in shooterQ, (Entity se, ref Player sp) => {
                        if (sp.PlayerId == proj.OwnerId) { 
                            shooterEnt = se; shooterPlayer = sp; shooterIsPlayer = true;
                            critChance += sp.CritChance; // +3% per CriticalEye stack
                        }
                    });
                    
                    bool isCrit = Random.Shared.NextDouble() < critChance;
                    float baseDamage = isCrit ? proj.Damage * critMult : proj.Damage;
                    
                    // 🎲 Feature #5: GlassCannon passive multiplies damage!
                    if (shooterIsPlayer) baseDamage *= shooterPlayer.GlassCannonDmg;

                    // 🛡️ ARMOR REDUCTION
                    float finalDamage = baseDamage;
                    if (isNavalShip && proj.TargetHeight >= 2.0f)
                    {
                        var tgtShip = _world.Get<ShipComponent>(targetEntity);
                        float armorEffect = isCrit ? tgtShip.Armor * 0.5f : tgtShip.Armor;
                        finalDamage = baseDamage * (1.0f - armorEffect);
                    }
                    
                    // 🎲 Feature #3: ArmorPlating passive reduces incoming damage!
                    if (_world.Has<Player>(targetEntity))
                    {
                        ref var tgtP = ref _world.Get<Player>(targetEntity);
                        finalDamage *= (1.0f - tgtP.DamageReduction);
                    }
                    
                    // 🛡️ BORDERLANDS SHIELD — absorbs damage before health!
                    if (_world.Has<Player>(targetEntity))
                    {
                        ref var targetPlayer = ref _world.Get<Player>(targetEntity);
                        if (targetPlayer.ShieldCurrent > 0)
                        {
                            float shieldAbsorb = Math.Min(targetPlayer.ShieldCurrent, finalDamage);
                            targetPlayer.ShieldCurrent -= shieldAbsorb;
                            finalDamage -= shieldAbsorb;
                            targetPlayer.ShieldLastHitTime = _totalTime;
                            
                            if (targetPlayer.ShieldCurrent <= 0)
                            {
                                // Shield BROKEN! Longer recharge delay
                                targetPlayer.ShieldCurrent = 0;
                                targetPlayer.ShieldBroken = true;
                                // Visual: SHIELD BREAK!
                                _world.Create(
                                    new Transform(impactPos + Vector3.UnitY * 3.0f),
                                    new FloatingText("💥 SHIELD BREAK!", impactPos + Vector3.UnitY * 3.0f, new Vector4(1, 0.3f, 0.3f, 1), 1.5f),
                                    new Floating(impactPos.Y + 3.0f, 0.5f, 1.0f, 0.5f)
                                );
                            }
                            else
                            {
                                // Visual: shield absorbed
                                if (Random.Shared.Next(3) == 0) // Don't spam
                                {
                                    _world.Create(
                                        new Transform(impactPos + Vector3.UnitY * 2.0f),
                                        new FloatingText("🛡️", impactPos + Vector3.UnitY * 2.0f, new Vector4(0.3f, 0.6f, 1, 1), 0.8f),
                                        new Floating(impactPos.Y + 2.0f, 0.3f, 1.0f, 0.3f)
                                    );
                                }
                            }
                        }
                    }
                    
                    h.Current -= finalDamage;
                    h.LastHitTime = _totalTime;
                    
                    // 🧠 AI SURVIVAL LEARNING — learn from taking damage!
                    if (_world.Has<Player>(targetEntity) && _world.Has<AIBehavior>(targetEntity) && finalDamage > 0)
                    {
                        ref var tgtAI = ref _world.Get<AIBehavior>(targetEntity);
                        ref var tgtPl = ref _world.Get<Player>(targetEntity);
                        // Taking damage = learn to be more cautious
                        tgtAI.BraveryScore = Math.Clamp(tgtAI.BraveryScore - 0.02f, 0.1f, 1);
                        tgtAI.PreferredEngageDistance = Math.Clamp(tgtAI.PreferredEngageDistance + 0.3f, 8, 25);
                        // Break combo streak when hit
                        if (tgtPl.ComboKills > 0) tgtPl.ComboKills = Math.Max(0, tgtPl.ComboKills - 1);
                        // Reward penalty for taking damage (teaches avoidance)
                        tgtPl.CumulativeReward -= finalDamage * 0.5f;
                    }
                    
                    // 🎲 Feature #2: VampiricFangs passive — lifesteal on hit!
                    if (shooterIsPlayer && shooterPlayer.Lifesteal > 0 && finalDamage > 0)
                    {
                        float healAmount = finalDamage * shooterPlayer.Lifesteal;
                        // Heal the shooter
                        _world.Query(in shooterQ, (Entity se, ref Player sp) => {
                            if (sp.PlayerId == proj.OwnerId && _world.Has<Health>(se)) {
                                ref var shooterHP = ref _world.Get<Health>(se);
                                shooterHP.Current = Math.Min(shooterHP.Max, shooterHP.Current + healAmount);
                            }
                        });
                    }
                    
                    // 💥 FLOATING DAMAGE NUMBERS — color-coded!
                    if (finalDamage > 0)
                    {
                        bool targetIsBoss = _world.Has<Enemy>(targetEntity) && _world.Get<Enemy>(targetEntity).IsBoss;
                        bool targetIsElite = _world.Has<Enemy>(targetEntity) && _world.Get<Enemy>(targetEntity).IsElite;
                        Vector4 dmgColor = targetIsBoss ? new Vector4(1, 0.3f, 0.1f, 1)     // Red for boss
                                         : isCrit      ? new Vector4(1, 1, 0.2f, 1)         // Yellow for crit
                                         : targetIsElite ? new Vector4(0.8f, 0.4f, 1, 1)    // Purple for elite
                                                        : new Vector4(1, 1, 1, 0.9f);        // White normal
                        string dmgText = isCrit ? $"-{(int)finalDamage} CRIT!" : $"-{(int)finalDamage}";
                        float textScale = isCrit ? 1.5f : (targetIsBoss ? 1.3f : 1.0f);
                        
                        _world.Create(
                            new Transform(impactPos + Vector3.UnitY * 2.5f),
                            new FloatingText(dmgText, impactPos + Vector3.UnitY * 2.5f, dmgColor, textScale),
                            new Floating(impactPos.Y + 2.5f, 0.4f, 1.0f, 0.4f)
                        );
                        
                        // 🎆 Feature #34: CRIT EXPLOSION — golden particles on crit!
                        if (isCrit)
                        {
                            for (int ci = 0; ci < 3; ci++)
                            {
                                var critDir = Vector3.Normalize(new Vector3(
                                    (float)Random.Shared.NextDouble() - 0.5f,
                                    (float)Random.Shared.NextDouble(),
                                    (float)Random.Shared.NextDouble() - 0.5f));
                                _world.Create(
                                    new Transform(impactPos) { Scale = Vector3.One * 2.0f },
                                    new MeshRenderer("sphere") { Color = new Vector4(1, 0.9f, 0.2f, 1) },
                                    new Particle(critDir * 15.0f, new Vector4(1, 0.8f, 0, 1), 0.4f, 15.0f),
                                    new Lifetime(0.3f)
                                );
                            }
                        }
                    }
                    
                    // 📳 SCREEN SHAKE — when player takes damage!
                    if (_world.Has<Player>(targetEntity) && finalDamage > 0)
                    {
                        float shakeScale = Math.Clamp(finalDamage / 50.0f, 0.3f, 2.0f); // Scale with damage
                        BattleState.ShakeIntensity = Math.Max(BattleState.ShakeIntensity, shakeScale);
                        BattleState.ShakeTimer = Math.Max(BattleState.ShakeTimer, 0.3f);
                    }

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

                    // --- 🛰️ FLOATING DAMAGE COUNTER (RPG only — maritime fires too fast) ---
                    if (GameEngine.Instance?.IsMaritimeMode != true)
                    {
                    Vector4 dmgTextColor = isCrit ? new Vector4(1, 0.2f, 0, 1) : new Vector4(1, 1, 0, 1);
                    string dmgText = isCrit ? $"{(int)finalDamage} CRIT!" : $"-{(int)finalDamage}";
                    _world.Create(
                        new Transform(impactPos + Vector3.UnitY * 2.0f),
                        new FloatingText(dmgText, impactPos + Vector3.UnitY * 2.0f, dmgTextColor, isCrit ? 1.2f : 0.8f),
                        new Lifetime(isCrit ? 1.2f : 0.8f)
                    );
                    }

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

                    // Ricochet sparks — reduced to 1 (was 2)
                    int sparkCount = isCrit ? 1 : 0; // reduced from 2 : 1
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
                            new Lifetime(0.3f)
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

                    // 🔧 SUBSYSTEM DAMAGE — 15% chance per hit to damage a random subsystem
                    if (_world.Has<ShipComponent>(targetEntity) && _world.Has<ShipSubsystems>(targetEntity) && Random.Shared.NextDouble() < 0.15)
                    {
                        ref var subsys = ref _world.Get<ShipSubsystems>(targetEntity);
                        float subDmg = 20f + finalDamage * 0.1f; // Base 20 + 10% of hit damage
                        string hitSys = subsys.DamageRandomSubsystem(subDmg);
                        var tgtShip3 = _world.Get<ShipComponent>(targetEntity);
                        string fleetName3 = FleetHelper.GetFleetLabel(tgtShip3.FleetId);
                        BattleLog.Add($"🔧 {fleetName3} {tgtShip3.Type} {hitSys} damaged! (-{(int)subDmg})", BattleLogType.Hit);
                    }

                    if (h.Current <= 0) 
                    {
                        RewardShooter(proj.OwnerId, 100.0f);
                        
                        // 💀 ELITE/BOSS KILL BONUS — teach AI to prioritize dangerous targets!
                        if (_world.Has<Enemy>(targetEntity))
                        {
                            var killedEnemy = _world.Get<Enemy>(targetEntity);
                            if (killedEnemy.IsElite) RewardShooter(proj.OwnerId, 150.0f); // +150 for elite!
                            if (killedEnemy.IsBoss) RewardShooter(proj.OwnerId, 300.0f);  // +300 for boss!
                        }
                        
                        // DESTROY THE ENEMY! 💀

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
                            }
                        }
                        
                        // 🔫 WEAPON DROP CHANCE — Borderlands-style loot!
                        if (_world.Has<Enemy>(targetEntity) && Random.Shared.NextDouble() < 0.10) // 10% Chance
                        {
                            if (GameEngine.Instance != null)
                            {
                                Engine.Services.MapCreator.SpawnWeaponDrop(GameEngine.Instance, impactPos);
                            }
                        }
                        
                        // 💚 Feature #6: HEALTH PACK DROP — gives AI something to retreat to!
                        if (_world.Has<Enemy>(targetEntity) && Random.Shared.NextDouble() < 0.40) // 40% chance
                        {
                            if (GameEngine.Instance != null)
                            {
                                Vector3 hpPos = impactPos + Vector3.UnitY * 0.5f;
                                _deferredComboCreates.Add(() => {
                                    GameEngine.Instance.World.Create(
                                        new Transform(hpPos) { Scale = new Vector3(1.0f) },
                                        new MeshRenderer("sphere") { Color = new Vector4(0.2f, 1, 0.3f, 1) },
                                        new Floating(hpPos.Y, 0.3f, 1.5f, 1.0f),
                                        new Loot(LootType.HealthExpansion, 30.0f)
                                    );
                                    GameEngine.Instance.World.Create(
                                        new Transform(hpPos + Vector3.UnitY * 1.5f),
                                        new FloatingText("💚 +30 HP", hpPos + Vector3.UnitY * 1.5f, 
                                            new Vector4(0.2f, 1, 0.3f, 1), 9999f),
                                        new Floating(hpPos.Y + 1.5f, 0.2f, 1.5f, 1.0f)
                                    );
                                });
                            }
                        }
                        
                        // 🔀 SPLITTER — Spawn 2 mini-swarmers on death!
                        // 🎲 PASSIVE ORB DROP — Risk of Rain 2 style! (elites 50%, bosses guaranteed)
                        if (_world.Has<Enemy>(targetEntity))
                        {
                            var passiveEnemy = _world.Get<Enemy>(targetEntity);
                            bool dropPassive = passiveEnemy.IsBoss || 
                                (passiveEnemy.IsElite && Random.Shared.NextDouble() < 0.5);
                            
                            if (dropPassive && GameEngine.Instance != null)
                            {
                                int passiveIdx = Random.Shared.Next(6);
                                string[] pNames = { "Searing Rounds", "Armor Plating", 
                                    "Vampiric Fangs", "Momentum", "Critical Eye", "Glass Cannon" };
                                Vector4[] pColors = {
                                    new Vector4(1, 0.4f, 0.1f, 1), new Vector4(0.5f, 0.5f, 0.6f, 1),
                                    new Vector4(0.8f, 0.1f, 0.1f, 1), new Vector4(0.2f, 0.8f, 1, 1),
                                    new Vector4(1, 1, 0.2f, 1), new Vector4(1, 0.2f, 0.8f, 1)
                                };
                                Vector3 orbPos = impactPos + Vector3.UnitY;
                                int pIdx = passiveIdx; Vector4 pCol = pColors[passiveIdx]; string pNm = pNames[passiveIdx];
                                _deferredComboCreates.Add(() => {
                                    GameEngine.Instance.World.Create(
                                        new Transform(orbPos) { Scale = new Vector3(1.2f) },
                                        new MeshRenderer("sphere") { Color = pCol },
                                        new Floating(orbPos.Y, 0.4f, 1.5f, 0.8f),
                                        new Loot(LootType.PassiveOrb, pIdx)
                                    );
                                    GameEngine.Instance.World.Create(
                                        new Transform(orbPos + Vector3.UnitY * 2.5f),
                                        new FloatingText($"🎲 {pNm}", orbPos + Vector3.UnitY * 2.5f, pCol, 9999f),
                                        new Floating(orbPos.Y + 2.5f, 0.3f, 1.5f, 0.8f)
                                    );
                                });
                            }
                        }
                        
                        if (_world.Has<Enemy>(targetEntity))
                        {
                            var deadEnemy = _world.Get<Enemy>(targetEntity);
                            if (deadEnemy.Type == EnemyType.Splitter)
                            {
                                var deadFaction = _world.Has<Faction>(targetEntity) ? _world.Get<Faction>(targetEntity) : new Faction(FactionType.Enemy);
                                for (int mini = 0; mini < 2; mini++)
                                {
                                    float offsetX = (mini == 0 ? -3.0f : 3.0f) + ((float)Random.Shared.NextDouble() - 0.5f) * 2f;
                                    float offsetZ = ((float)Random.Shared.NextDouble() - 0.5f) * 3f;
                                    Vector3 miniPos = impactPos + new Vector3(offsetX, 0, offsetZ);
                                    
                                    var miniEnemy = new Enemy(EnemyType.Swarmer);
                                    miniEnemy.TeamId = deadEnemy.TeamId;
                                    
                                    _world.Create(
                                        new Transform(miniPos) { Scale = new Vector3(0.6f) }, // Smaller!
                                        new Health(h.Max * 0.4f), // 40% of parent HP
                                        miniEnemy,
                                        deadFaction,
                                        new MeshRenderer("cube") { Color = new Vector4(0.5f, 1, 0.5f, 1) }, // Green tint
                                        new WeaponTier(WeaponType.Rapid, 1),
                                        new AIBehavior()
                                    );
                                }
                                
                                // VFX: Split burst
                                _world.Create(
                                    new Transform(impactPos + Vector3.UnitY * 2.0f),
                                    new FloatingText("🔀 SPLIT!", impactPos + Vector3.UnitY * 2.0f, new Vector4(0.5f, 1, 0.5f, 1), 1.5f),
                                    new Floating(impactPos.Y + 2.0f, 0.4f, 1.2f, 0.4f)
                                );
                            }
                        }
                        // Death VFX — scaled by enemy type!
                        bool isEliteTarget = _world.Has<Enemy>(targetEntity) && _world.Get<Enemy>(targetEntity).IsElite;
                        bool isBossTarget = _world.Has<Enemy>(targetEntity) && _world.Get<Enemy>(targetEntity).IsBoss;
                        int particleCount = isBossTarget ? 15 : (isEliteTarget ? 10 : 5);
                        Vector4 deathColor = isBossTarget ? new Vector4(1, 0.1f, 0, 1)
                                           : isEliteTarget ? new Vector4(0.8f, 0.2f, 1, 1)
                                           : new Vector4(1, 0.3f, 0, 1);
                        float deathScale = isBossTarget ? 2.0f : (isEliteTarget ? 1.5f : 0.8f);
                        
                        for (int i = 0; i < particleCount; i++)
                        {
                            var explodeDir = Vector3.Normalize(new Vector3(
                                (float)Random.Shared.NextDouble() - 0.5f, 
                                (float)Random.Shared.NextDouble(), 
                                (float)Random.Shared.NextDouble() - 0.5f));
                            _world.Create(
                               new Transform(impactPos) { Scale = Vector3.One * deathScale },
                               new MeshRenderer("cube") { Color = deathColor },
                               new Particle(explodeDir * 20.0f, deathColor, 0.5f, 15.0f),
                               new Lifetime(0.4f)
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
                                // Removed: Console physics cleanup error log (perf)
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

                        // Spawn loot (35% chance for visible drops!)
                        if (Random.Shared.NextDouble() < 0.35) 
                        {
                             float angle = (float)(Random.Shared.NextDouble() * MathF.PI * 2);
                            float dist = 4.0f;
                            Vector3 lootPos = impactPos + new Vector3(MathF.Cos(angle) * dist, 1.0f, MathF.Sin(angle) * dist); 
                            
                            GameEngine.Instance?.LootSystem?.SpawnLootCrate(lootPos, lootType, lootValue);
                            // Removed: Console loot type log (perf)
                        }
                        
                        // SHIPS: Don't destroy - let BattleOutcomeSystem handle sinking animation!
                        if (_world.Has<ShipComponent>(targetEntity))
                        {
                            // Removed: Console ship sinking log (perf)
                        }
                        // AIRCRAFT: Don't destroy - let AircraftSystem handle crash animation!
                        else if (_world.Has<AircraftComponent>(targetEntity))
                        {
                            // Removed: Console aircraft shootdown log (perf)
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

                // Spawn Debris — reduced to 1 (was 3)
                for (int i = 0; i < 1; i++) // reduced from 3
                {
                    var sparkDir = Vector3.Normalize(new Vector3((float)Random.Shared.NextDouble() - 0.5f, (float)Random.Shared.NextDouble(), (float)Random.Shared.NextDouble() - 0.5f));
                    _world.Create(
                       new Transform(impactPos) { Scale = Vector3.One * 1.5f },
                       new MeshRenderer("cube") { Color = new Vector4(1, 0.8f, 0, 1) },
                       new Particle(sparkDir * 12.0f, new Vector4(1, 0.5f, 0, 1), 0.3f, 20.0f),
                       new Lifetime(0.25f)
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
                        
                        // 🔥 KILL COMBO — chain kills for damage multiplier!
                        p.ComboKills++;
                        p.ComboTimer = 5.0f; // 5s combo window
                        p.ComboMultiplier = p.ComboKills switch {
                            >= 5 => 3.0f,  // 5+ kills = 3x
                            >= 3 => 2.0f,  // 3+ kills = 2x
                            >= 2 => 1.5f,  // 2+ kills = 1.5x
                            _ => 1.0f
                        };
                        // 🧠 BRAIN #8: COMBO REWARD — incentivize rapid kill chains!
                        float comboReward = p.ComboKills switch {
                            >= 5 => 200.0f,  // 5x+ = massive bonus
                            >= 3 => 75.0f,   // 3x = solid bonus
                            >= 2 => 25.0f,   // 2x = small bonus
                            _ => 0
                        };
                        if (comboReward > 0) p.CumulativeReward += comboReward;
                        // Combo text deferred — SAFE (no _world.Create inside Query)
                        if (p.ComboKills >= 2 && _world.Has<Transform>(e))
                        {
                            Vector3 comboPos = _world.Get<Transform>(e).Position;
                            int comboCount = p.ComboKills;
                            string comboText = comboCount >= 5 ? $"🔥🔥🔥 {comboCount}x COMBO!" :
                                               comboCount >= 3 ? $"🔥🔥 {comboCount}x COMBO!" :
                                               $"🔥 {comboCount}x COMBO!";
                            _deferredComboCreates.Add(() => _world.Create(
                                new Transform(comboPos + Vector3.UnitY * 5.0f),
                                new FloatingText(comboText, comboPos + Vector3.UnitY * 5.0f, new Vector4(1, 0.8f, 0.2f, 1), 1.8f),
                                new Floating(comboPos.Y + 5.0f, 0.5f, 1.5f, 0.5f)
                            ));
                        }
                        // 🏆 TEAM KILL TRACKING for Win Condition
                        if (_world.Has<Faction>(e))
                        {
                            var faction = _world.Get<Faction>(e).Type;
                            if (faction == FactionType.Red)
                                GameStateSystem.RedTeamKills++;
                            else if (faction == FactionType.Blue)
                                GameStateSystem.BlueTeamKills++;
                            // Removed: Console team kill score log (perf)
                        }
                    }
                    ProgressionSystem.AwardXP(_world, e, amount * 0.5f); // 50% reward conversion to XP 🧪
                    
                    // 🧠📚 ADAPTIVE LEARNING: Update on kill
                    if (_world.Has<AIBehavior>(e) && amount >= 100.0f)
                    {
                        ref var ai = ref _world.Get<AIBehavior>(e);
                        ai.KillsThisLife++;
                        
                        // Boost bravery when getting kills (success = confidence)
                        ai.BraveryScore = Math.Clamp(ai.BraveryScore + 0.08f, 0, 1);
                        ai.AccuracyConfidence = Math.Clamp(ai.AccuracyConfidence + 0.04f, 0, 1);
                        ai.SuccessfulStrafeDir = ai.StrafeDirection;
                        
                        // 🎯 Feature #22-23: COMBO STREAK REWARDS!
                        if (_world.Has<Player>(e))
                        {
                            ref var killPlayer = ref _world.Get<Player>(e);
                            killPlayer.ComboKills++;
                            if (killPlayer.ComboKills == 3)  { RewardShooter(killPlayer.PlayerId, 200.0f); } // 3x combo!
                            if (killPlayer.ComboKills == 5)  { RewardShooter(killPlayer.PlayerId, 500.0f); } // 5x RAMPAGE!
                            if (killPlayer.ComboKills == 10) { RewardShooter(killPlayer.PlayerId, 1000.0f); } // 10x GODLIKE!
                        }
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

            // Radial Spray — reduced to 3 (was 8)
            for (int i = 0; i < 3; i++)
            {
                float angle = (float)i / 3f * MathF.PI * 2f;
                Vector3 sprayDir = new Vector3(MathF.Cos(angle), 1.5f, MathF.Sin(angle));
                _world.Create(
                    new Transform(splashPos) { Scale = new Vector3(0.8f) },
                    new MeshRenderer("cube") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.6f) },
                    new Particle(sprayDir * 10f, new Vector4(0.9f, 0.95f, 1.0f, 0.6f), 0.6f, 15.0f),
                    new Lifetime(0.4f)
                );
            }
        }
    }
}
