using System;
using System.Numerics;
using System.Collections.Generic;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class PickupSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private Random _rnd = new Random();
        private Dictionary<int, float> _stuckTimers = new(); // Track stuck time per entity

        public PickupSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        public void Update(float deltaTime)
        {
            // --- 🧱 WALL COLLISION ENFORCEMENT (ALL ENTITIES) ---
            // Prevent entities from being pushed through walls
            var allDynamicQuery = new QueryDescription().WithAll<Transform, RigidBody, Health>();
            _world.Query(in allDynamicQuery, (Entity e, ref Transform t, ref RigidBody rb, ref Health h) =>
            {
                if (!rb.IsCreated || h.IsDead) return;
                
                float tileSize = Engine.Services.MapCreator.TileSize;
                int gx = (int)Math.Floor(t.Position.X / tileSize);
                int gz = (int)Math.Floor(t.Position.Z / tileSize);
                
                // Check if entity is INSIDE a wall tile
                if (gx >= 0 && gx < Engine.Services.MapCreator.Width && 
                    gz >= 0 && gz < Engine.Services.MapCreator.Height &&
                    Engine.Services.MapCreator.MapData[gx, gz] == 1)
                {
                    // INSIDE WALL! Track how long 🕵️‍♀️
                    int eid = e.Id;
                    if (!_stuckTimers.ContainsKey(eid)) _stuckTimers[eid] = 0;
                    _stuckTimers[eid] += deltaTime;

                    // Push to nearest floor tile 🚨
                    Vector3 bestPos = t.Position;
                    float bestDist = float.MaxValue;
                    
                    // Search nearby tiles for open floor
                    for (int searchDist = 1; searchDist <= 3; searchDist++)
                    {
                        for (int dx = -searchDist; dx <= searchDist; dx++)
                        {
                            for (int dz = -searchDist; dz <= searchDist; dz++)
                            {
                                if (Math.Abs(dx) != searchDist && Math.Abs(dz) != searchDist) continue;
                                
                                int nx = gx + dx, nz = gz + dz;
                                if (nx >= 0 && nx < Engine.Services.MapCreator.Width && 
                                    nz >= 0 && nz < Engine.Services.MapCreator.Height &&
                                    Engine.Services.MapCreator.MapData[nx, nz] == 0)
                                {
                                    Vector3 floorCenter = new Vector3(
                                        (nx + 0.5f) * tileSize, 
                                        t.Position.Y, 
                                        (nz + 0.5f) * tileSize);
                                    float dist = Vector3.Distance(t.Position, floorCenter);
                                    if (dist < bestDist)
                                    {
                                        bestDist = dist;
                                        bestPos = floorCenter;
                                    }
                                }
                            }
                        }
                        if (bestDist < float.MaxValue) break; // Found a floor
                    }
                    
                    if (bestDist < float.MaxValue)
                    {
                        if (_stuckTimers[eid] > 3.0f)
                        {
                            // --- 🚀 HARD RESCUE PROTOCOL 🚀 ---
                            // Teleport to floor center and reset physics state
                            t.Position = bestPos;
                            _stuckTimers[eid] = 0;
                            
                            if (_world.Has<RigidBody>(e))
                            {
                                var rbComp = _world.Get<RigidBody>(e);
                                if (rbComp.IsCreated)
                                    _physics.SetLinearVelocity(rbComp.Handle, Vector3.Zero);
                            }
                            
                            Console.WriteLine($"[WallFix] !!! HARD RESCUE !!! Entity {eid} teleported to {bestPos:F0} after 3s 🛟💨");
                        }
                        else
                        {
                            // --- 🧲 SOFT NUDGE ---
                            
                            // Wake up the body and apply a little kick! ⚡
                            if (_world.Has<RigidBody>(e))
                            {
                                // PHYSICS ENTITIES: Just apply velocity, DO NOT teleport (causes flicker) 🛡️
                                var rbComp = _world.Get<RigidBody>(e);
                                if (rbComp.IsCreated)
                                {
                                    Vector3 pushDir = Vector3.Normalize(bestPos - t.Position);
                                    _physics.SetLinearVelocity(rbComp.Handle, pushDir * 8.0f);
                                }
                            }
                            else
                            {
                                // NON-PHYSICS: Teleport is fine
                                Vector3 pushDir = Vector3.Normalize(bestPos - t.Position);
                                t.Position += pushDir * 1.5f; 
                            }

                            Console.WriteLine($"[WallFix] Entity {e.Id} NUDGED out of wall towards {bestPos:F0} 🧱💨");
                        }
                    }
                }
                else
                {
                    // Clean up timer if safe
                    _stuckTimers.Remove(e.Id);
                }
            });
            
            // --- 🎯 AI SMART PICKUP PRIORITY SYSTEM ---
            // Find players who need HP (<50%) or weapon upgrades
            var aiQuery = new QueryDescription().WithAll<Player, Health, Transform, AIPath, WeaponTier, Faction>();
            _world.Query(in aiQuery, (Entity pEntity, ref Player p, ref Health h, ref Transform pT, ref AIPath path, ref WeaponTier wt, ref Faction f) =>
            {
                // REMOVED: Early return that blocked all targeting while navigating 🛡️
                
                // Capture values for nested lambdas (fix CS1628)
                Vector3 playerPos = pT.Position;
                float healthRatio = h.Current / h.Max;
                int weaponTier = wt.Tier;
                FactionType fType = f.Type; // FIX: Copy ref value to local var (CS1628) 🛡️
                
                Vector3 bestTarget = Vector3.Zero;
                float bestPriority = 0;
                
                // 1. HP Priority: Seek health when needed
                bool lowHealth = (fType == FactionType.Red && healthRatio < 0.75f) || (healthRatio < 0.5f);
                
                if (lowHealth)
                {
                    var hpQuery = new QueryDescription().WithAll<HealthPack, Transform>();
                    _world.Query(in hpQuery, (ref HealthPack hp, ref Transform hpT) =>
                    {
                        if (!hp.IsAvailable) return;
                        float dist = Vector3.Distance(playerPos, hpT.Position);
                        // CRITICAL: Health is HIGHEST priority when low! 🚨
                        float urgentFactor = (1.5f - healthRatio) * 300.0f;
                        float priority = urgentFactor / (dist + 1.0f); 
                        
                        if (priority > bestPriority)
                        {
                            bestPriority = priority;
                            bestTarget = hpT.Position;
                        }
                    });
                }
                
                // 2. Loot Priority: Seek weapon upgrades, ammo, and buffs 🎁
                var realLootQuery = new QueryDescription().WithAll<Loot, Transform>();
                _world.Query(in realLootQuery, (ref Loot loot, ref Transform lootT) =>
                {
                    float dist = Vector3.Distance(playerPos, lootT.Position);
                    
                    // --- WALL CHECK: Skip items behind walls! 🧱 ---
                    bool wallBetween = false;
                    if (Engine.Services.MapCreator.MapData != null)
                    {
                        // Simple line-of-sight check using map data
                        Vector3 dir = lootT.Position - playerPos;
                        float checkDist = dir.Length();
                        if (checkDist > 0.1f)
                        {
                            dir = Vector3.Normalize(dir);
                            float step = Engine.Services.MapCreator.TileSize * 0.5f;
                            for (float d = step; d < checkDist; d += step)
                            {
                                Vector3 checkPos = playerPos + dir * d;
                                int tx = (int)(checkPos.X / Engine.Services.MapCreator.TileSize);
                                int tz = (int)(checkPos.Z / Engine.Services.MapCreator.TileSize);
                                if (tx >= 0 && tx < Engine.Services.MapCreator.Width &&
                                    tz >= 0 && tz < Engine.Services.MapCreator.Height &&
                                    Engine.Services.MapCreator.MapData[tx, tz] == 1)
                                {
                                    wallBetween = true;
                                    break;
                                }
                            }
                        }
                    }
                    if (wallBetween) return; // Skip items behind walls!
                    
                    float priority = (loot.Type == LootType.WeaponUpgrade ? 200.0f : 150.0f) / (dist + 1.0f); // BOOSTED! 🎁
                    
                    // ALL players/AI can collect loot! (Removed FactionType.Player filter) 🎁
                    if (priority > bestPriority)
                    {
                        bestPriority = priority;
                        bestTarget = lootT.Position;
                    }
                });

                // 3. TreasureChest Priority: HIGH VALUE map power-ups! ⚡🛡️
                var chestQuery = new QueryDescription().WithAll<TreasureChest, Transform>();
                _world.Query(in chestQuery, (ref TreasureChest chest, ref Transform chestT) =>
                {
                    if (chest.IsOpen) return; // Skip already opened
                    
                    float dist = Vector3.Distance(playerPos, chestT.Position);
                    
                    // Wall check (simplified)
                    bool wallBetween = false;
                    if (Engine.Services.MapCreator.MapData != null && dist > 5.0f)
                    {
                        Vector3 dir = Vector3.Normalize(chestT.Position - playerPos);
                        float step = Engine.Services.MapCreator.TileSize * 0.5f;
                        for (float d = step; d < dist; d += step)
                        {
                            Vector3 checkPos = playerPos + dir * d;
                            int tx = (int)(checkPos.X / Engine.Services.MapCreator.TileSize);
                            int tz = (int)(checkPos.Z / Engine.Services.MapCreator.TileSize);
                            if (tx >= 0 && tx < Engine.Services.MapCreator.Width &&
                                tz >= 0 && tz < Engine.Services.MapCreator.Height &&
                                Engine.Services.MapCreator.MapData[tx, tz] == 1)
                            {
                                wallBetween = true;
                                break;
                            }
                        }
                    }
                    if (wallBetween) return;
                    
                    // MAXIMUM PRIORITY for power-ups! 🎁⚡🔥
                    float priority = 400.0f / (dist + 1.0f); // AI MUST grab these!
                    
                    if (priority > bestPriority)
                    {
                        bestPriority = priority;
                        bestTarget = chestT.Position;
                    }
                });

                // 4. Ammo Priority REMOVED (Projectiles are infinite) ⚡❌
                
                // Set target if found
                if (bestTarget != Vector3.Zero)
                {
                    path.TargetPosition = bestTarget;
                    path.NeedsRecalculation = true;
                    Console.WriteLine($"[AI Priority] Player {p.PlayerId} targeting pickup at {bestTarget:F0} (Priority: {bestPriority:F1})");
                }
            });

            // 0. Handle Floating Animations 💎✨
            var floatQuery = new QueryDescription().WithAll<Floating, Transform>();
            _world.Query(in floatQuery, (ref Floating f, ref Transform t) =>
            {
                f.TimeOffset += deltaTime;
                t.Position.Y = f.BaseY + MathF.Sin(f.TimeOffset * f.Frequency) * f.Amplitude;
                t.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, f.RotationSpeed * deltaTime);
            });

            var playerQuery = new QueryDescription().WithAll<Player, Health, Transform>();
            
            // 1. Handle Health Packs
            var hpQuery = new QueryDescription().WithAll<HealthPack, Transform>();
            _world.Query(in hpQuery, (Entity hpEntity, ref HealthPack hp, ref Transform hpT) =>
            {
                if (!hp.IsAvailable)
                {
                    hp.TimeToRespawn -= deltaTime;
                    if (hp.TimeToRespawn <= 0)
                    {
                        hp.IsAvailable = true;
                        if (_world.Has<MeshRenderer>(hpEntity))
                        {
                            _world.Get<MeshRenderer>(hpEntity).Color.W = 1.0f;
                        }
                    }
                    return;
                }

                // Copy values for collision check
                var hpPos = hpT.Position;
                Entity collector = Entity.Null;

                // Find the first player who touches it
                _world.Query(in playerQuery, (Entity pEntity, ref Player p, ref Health h, ref Transform pT) =>
                {
                    if (collector != Entity.Null) return;
                    if (Vector3.Distance(pT.Position, hpPos) < 3.0f)
                    {
                        collector = pEntity;
                    }
                });

                if (collector != Entity.Null)
                {
                    // Apply effects to the collector
                    ref var p = ref _world.Get<Player>(collector);
                    ref var h = ref _world.Get<Health>(collector);
                    
                    h.Current = Math.Min(h.Max, h.Current + hp.RestoreAmount);
                    p.LastReward += 25.0f;
                    p.CumulativeReward += 25.0f;
                    
                    // Update the pack
                    hp.IsAvailable = false;
                    hp.TimeToRespawn = hp.RespawnTime;

                    if (_world.Has<MeshRenderer>(hpEntity))
                    {
                        _world.Get<MeshRenderer>(hpEntity).Color.W = 0.0f;
                    }
                    
                    // CRITICAL: Clear AIPath target after collection! 🛡️✨
                    if (_world.Has<AIPath>(collector))
                    {
                        ref var path = ref _world.Get<AIPath>(collector);
                        path.TargetPosition = Vector3.Zero;
                        path.NeedsRecalculation = true;
                    }

                    Console.WriteLine($"[Pickup] Player {p.PlayerId} collected Health Pack! Health: {h.Current:F1}");
                }
            });

            // 2. Handle Ammo Packs REMOVED ⚡❌
            // 3. Handle Loot Crates (Dropped on death) 🎁
            var lootQuery = new QueryDescription().WithAll<Loot, Transform>();
            _world.Query(in lootQuery, (Entity lootEntity, ref Loot loot, ref Transform lootT) =>
            {
                var lootPos = lootT.Position;
                Entity collector = Entity.Null;

                _world.Query(in playerQuery, (Entity pEntity, ref Player p, ref Health h, ref Transform pT) =>
                {
                    if (collector != Entity.Null) return;
                    if (Vector3.Distance(pT.Position, lootPos) < 4.0f) // Slightly larger pick-range for loot
                    {
                        collector = pEntity;
                    }
                });

                if (collector != Entity.Null)
                {
                    ref var p = ref _world.Get<Player>(collector);
                    ref var wt = ref _world.Get<WeaponTier>(collector);

                    switch (loot.Type)
                    {
                        case LootType.WeaponUpgrade:
                            // RPG CAP: Weapon Tier cannot exceed Level + 1 (e.g., Level 1 -> Max Tier 2) 🛡️
                            int pLevel = 1;
                            if (_world.Has<Experience>(collector)) pLevel = _world.Get<Experience>(collector).Level;
                            
                            if (wt.Tier >= pLevel + 1)
                            {
                                // Cap reached - Convert to XP 🧪
                                ProgressionSystem.AwardXP(_world, collector, 100); 
                                Console.WriteLine($"[Loot] Tier Cap Reached ({wt.Tier} >= {pLevel+1}). Converted to 100 XP! 🔄");
                            }
                            else
                            {
                                wt.Tier = Math.Min(5, wt.Tier + 1);
                                wt = new WeaponTier(wt.Type, wt.Tier); // Refresh multipliers
                                Console.WriteLine($"[Loot] Player {p.PlayerId} upgraded weapon to Tier {wt.Tier}! 🔫✨");
                            }
                            break;
                        case LootType.ExperienceBoost:
                            ProgressionSystem.AwardXP(_world, collector, loot.Value);
                            Console.WriteLine($"[Loot] Player {p.PlayerId} collected XP Boost! (+{loot.Value}) 🧪");
                            break;
                        case LootType.HealthExpansion:
                            ref var h = ref _world.Get<Health>(collector);
                            h.Max += loot.Value;
                            h.Current += loot.Value;
                            Console.WriteLine($"[Loot] Player {p.PlayerId} expanded Health to {h.Max:F0}! 🩹");
                            break;
                    }

                    p.LastReward += 100.0f;
                    p.CumulativeReward += 100.0f;
                    
                    // 🎆 SPAWN PICKUP PARTICLES!
                    Vector4 pColor = loot.Type switch
                    {
                        LootType.WeaponUpgrade => new Vector4(1, 0.5f, 0, 1), // Orange
                        LootType.ExperienceBoost => new Vector4(0, 0.5f, 1, 1), // Blue
                        LootType.HealthExpansion => new Vector4(0, 1, 0, 1), // Green
                        _ => new Vector4(1, 1, 1, 1) // White
                    };
                    for (int i = 0; i < 25; i++)
                    {
                        Vector3 vel = new Vector3(
                            (float)_rnd.NextDouble() - 0.5f,
                            (float)_rnd.NextDouble() - 0.5f,
                            (float)_rnd.NextDouble() - 0.5f
                        ) * 6.0f;
                        _world.Create(
                            new Transform(lootPos + Vector3.UnitY * 0.5f) { Scale = new Vector3(0.3f, 0.3f, 0.3f) },
                            new MeshRenderer("cube") { Color = pColor }, // CUBE for visibility!
                            new VisualParticle { 
                                Velocity = vel + Vector3.UnitY * 4.0f, 
                                Gravity = -5.0f, 
                                StartColor = pColor,
                                EndColor = new Vector4(pColor.X, pColor.Y, pColor.Z, 0)
                            },
                            new Lifetime(1.2f + (float)_rnd.NextDouble() * 0.5f)
                        );
                    }
                    
                    // 🧹 CLEANUP NEARBY FLOATING TEXT
                    var textToDestroy = new List<Entity>();
                    var floatTextQuery = new QueryDescription().WithAll<FloatingText, Transform>();
                    _world.Query(in floatTextQuery, (Entity textEnt, ref FloatingText ft, ref Transform textT) =>
                    {
                        if (Vector3.Distance(textT.Position, lootPos) < 5.0f)
                        {
                            textToDestroy.Add(textEnt);
                        }
                    });
                    foreach (var textEnt in textToDestroy)
                    {
                        if (_world.IsAlive(textEnt)) _world.Destroy(textEnt);
                    }
                    
                    _world.Destroy(lootEntity);
                }
            });
        }
    }
}
