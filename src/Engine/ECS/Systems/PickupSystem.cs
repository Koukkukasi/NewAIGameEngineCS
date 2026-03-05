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
            var allDynamicQuery = new QueryDescription().WithAll<Transform, RigidBody, Health>();
            _world.Query(in allDynamicQuery, (Entity e, ref Transform t, ref RigidBody rb, ref Health h) =>
            {
                if (!rb.IsCreated || h.IsDead) return;
                float tileSize = Engine.Services.MapCreator.TileSize;
                int gx = (int)Math.Floor(t.Position.X / tileSize);
                int gz = (int)Math.Floor(t.Position.Z / tileSize);
                
                if (gx >= 0 && gx < Engine.Services.MapCreator.Width && 
                    gz >= 0 && gz < Engine.Services.MapCreator.Height &&
                    Engine.Services.MapCreator.MapData[gx, gz] == 1)
                {
                    int eid = e.Id;
                    if (!_stuckTimers.ContainsKey(eid)) _stuckTimers[eid] = 0;
                    _stuckTimers[eid] += deltaTime;

                    Vector3 bestPos = t.Position;
                    float bestDist = float.MaxValue;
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
                                    Vector3 floorCenter = new Vector3((nx + 0.5f) * tileSize, t.Position.Y, (nz + 0.5f) * tileSize);
                                    float dist = Vector3.Distance(t.Position, floorCenter);
                                    if (dist < bestDist) { bestDist = dist; bestPos = floorCenter; }
                                }
                            }
                        }
                        if (bestDist < float.MaxValue) break;
                    }
                    
                    if (bestDist < float.MaxValue)
                    {
                        if (_stuckTimers[eid] > 3.0f) { t.Position = bestPos; _stuckTimers[eid] = 0; }
                        else { Vector3 pushDir = Vector3.Normalize(bestPos - t.Position); t.Position += pushDir * 1.5f; }
                    }
                }
                else { _stuckTimers.Remove(e.Id); }
            });

            // --- 🎯 AI TARGETING & UNIFIED COLLECTION ---
            var playerQuery = new QueryDescription().WithAll<Player, Transform, Health, WeaponTier, Experience, Faction>();
            float pickRadius = 10.0f; // 🛡️ GENEROUS COLLECTION RADIUS (Approx 2.5 tiles)
            
            // 🧲 Feature #31: LOOT MAGNET — pickups float toward players!
            var playerPositions = new System.Collections.Generic.List<Vector3>();
            _world.Query(in playerQuery, (ref Player pp, ref Transform pt) => {
                playerPositions.Add(pt.Position);
            });
            _world.Query(new QueryDescription().WithAll<Loot, Transform>(), (ref Loot l, ref Transform lt) => {
                Vector3 closest = Vector3.Zero; float closestDist = 15.0f;
                foreach (var pp in playerPositions) {
                    float d = Vector3.Distance(pp, lt.Position);
                    if (d < closestDist) { closestDist = d; closest = pp; }
                }
                if (closestDist < 15.0f && closestDist > 1.0f) {
                    Vector3 pullDir = Vector3.Normalize(closest - lt.Position);
                    lt.Position += pullDir * (15.0f - closestDist) * 0.3f * deltaTime;
                }
            });

            // 1. Diamonds 💎
            _world.Query(new QueryDescription().WithAll<Diamond, Transform>(), (Entity dEnt, ref Diamond d, ref Transform dT) => {
                Vector3 dPos = dT.Position;
                Entity collector = Entity.Null;
                
                _world.Query(in playerQuery, (Entity pEnt, ref Player p, ref Transform pT) => {
                    if (collector == Entity.Null && Vector3.Distance(pT.Position, dPos) < pickRadius) collector = pEnt;
                });

                if (collector != Entity.Null) {
                    ref var p = ref _world.Get<Player>(collector);
                    p.DiamondsCollected++;
                    p.LastReward += d.Value;
                    p.CumulativeReward += d.Value;
                    ProgressionSystem.AwardXP(_world, collector, d.Value * 0.5f);
                    Console.WriteLine($"[Pickup] Player {p.PlayerId} collected Diamond! (Total: {p.DiamondsCollected}) 💎");
                    ClearAITarget(collector);
                    _world.Destroy(dEnt);
                }
            });

            // 2. Health Packs 🩹
            _world.Query(new QueryDescription().WithAll<HealthPack, Transform>(), (Entity hpEnt, ref HealthPack hp, ref Transform hpT) => {
                if (!hp.IsAvailable) {
                    hp.TimeToRespawn -= deltaTime;
                    if (hp.TimeToRespawn <= 0) { hp.IsAvailable = true; if (_world.Has<MeshRenderer>(hpEnt)) _world.Get<MeshRenderer>(hpEnt).Color.W = 1.0f; }
                    return;
                }

                Vector3 hpPos = hpT.Position;
                Entity collector = Entity.Null;
                _world.Query(in playerQuery, (Entity pEnt, ref Player p, ref Transform pT, ref Health h) => {
                    if (collector == Entity.Null && Vector3.Distance(pT.Position, hpPos) < pickRadius) collector = pEnt;
                });

                if (collector != Entity.Null) {
                    ref var h = ref _world.Get<Health>(collector);
                    h.Current = Math.Min(h.Max, h.Current + hp.RestoreAmount);
                    hp.IsAvailable = false;
                    hp.TimeToRespawn = hp.RespawnTime;
                    if (_world.Has<MeshRenderer>(hpEnt)) _world.Get<MeshRenderer>(hpEnt).Color.W = 0.0f;
                    Console.WriteLine($"[Pickup] Player collected Health Pack! HP: {h.Current:F1} 🩹");
                    ClearAITarget(collector);
                }
            });

            // 3. Loot Crates 🎁
            _world.Query(new QueryDescription().WithAll<Loot, Transform>(), (Entity lEnt, ref Loot loot, ref Transform lT) => {
                Vector3 lPos = lT.Position;
                Entity collector = Entity.Null;
                _world.Query(in playerQuery, (Entity pEnt, ref Player p, ref Transform pT) => {
                    if (collector == Entity.Null && Vector3.Distance(pT.Position, lPos) < pickRadius) collector = pEnt;
                });

                if (collector != Entity.Null) {
                    ApplyLoot(collector, loot);
                    Console.WriteLine($"[Pickup] Player collected Loot: {loot.Type}! 🎁");
                    ClearAITarget(collector);
                    _world.Destroy(lEnt);
                }
            });

            // 4. Handle Floating Animations 💎✨
            _world.Query(new QueryDescription().WithAll<Floating, Transform>(), (ref Floating f, ref Transform t) => {
                f.TimeOffset += deltaTime;
                t.Position.Y = f.BaseY + MathF.Sin(f.TimeOffset * f.Frequency) * f.Amplitude;
                t.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, f.RotationSpeed * deltaTime);
            });
        }

        private void ClearAITarget(Entity e) {
            if (_world.Has<AIPath>(e)) {
                ref var path = ref _world.Get<AIPath>(e);
                path.TargetPosition = Vector3.Zero;
                path.NeedsRecalculation = true;
            }
        }

        private void ApplyLoot(Entity collector, Loot loot) {
            ref var p = ref _world.Get<Player>(collector);
            ref var wt = ref _world.Get<WeaponTier>(collector);
            p.LastReward += 100; p.CumulativeReward += 100;

            switch (loot.Type) {
                case LootType.WeaponUpgrade:
                    // 🔫 BORDERLANDS DECODE — Value encodes type + rarity*100
                    int encodedVal = (int)loot.Value;
                    int rarityVal = encodedVal / 100;
                    int typeVal = encodedVal % 100;
                    
                    WeaponRarity newRarity = (rarityVal >= 0 && rarityVal <= 4) 
                        ? (WeaponRarity)rarityVal : WeaponRarity.Common;
                    WeaponType newType = (typeVal >= 0 && typeVal <= 5 && Enum.IsDefined(typeof(WeaponType), typeVal))
                        ? (WeaponType)typeVal : WeaponType.Standard;
                    
                    // 🧠 BRAIN: Reward rarity upgrade!
                    if ((int)newRarity > (int)wt.Rarity)
                        { p.LastReward += 25; p.CumulativeReward += 25; }
                    
                    wt = new WeaponTier(newType, wt.Tier, newRarity);
                    Console.WriteLine($"[Loot] 🔫 Player {p.PlayerId} picked up {wt.DisplayName}! ({newRarity})");
                    break;
                case LootType.ExperienceBoost: ProgressionSystem.AwardXP(_world, collector, loot.Value); break;
                case LootType.HealthExpansion:
                    ref var h = ref _world.Get<Health>(collector);
                    h.Max += loot.Value; h.Current += loot.Value;
                    break;
                case LootType.PassiveOrb:
                    // 🎲 RISK OF RAIN 2 — Stack passive buff!
                    int passiveId = Math.Clamp((int)loot.Value, 0, 5);
                    switch (passiveId) {
                        case 0: p.PassiveSearingRounds = Math.Min(10, p.PassiveSearingRounds + 1); break;
                        case 1: p.PassiveArmorPlating  = Math.Min(10, p.PassiveArmorPlating + 1); break;
                        case 2: p.PassiveVampiricFangs = Math.Min(10, p.PassiveVampiricFangs + 1); break;
                        case 3: p.PassiveMomentum      = Math.Min(10, p.PassiveMomentum + 1); break;
                        case 4: p.PassiveCriticalEye   = Math.Min(10, p.PassiveCriticalEye + 1); break;
                        case 5: p.PassiveGlassCannon   = Math.Min(10, p.PassiveGlassCannon + 1); break;
                    }
                    // 🧠 BRAIN: Reward passive collection (+10 per stack)
                    p.CumulativeReward += 10; p.LastReward += 10;
                    string[] passNames = { "Searing Rounds", "Armor Plating", "Vampiric Fangs", 
                        "Momentum", "Critical Eye", "Glass Cannon" };
                    Console.WriteLine($"[Loot] 🎲 Player {p.PlayerId} gained {passNames[passiveId]}!");
                    break;
            }
        }
    }
}
