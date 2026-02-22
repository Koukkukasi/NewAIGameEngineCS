using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class LootSystem : ISystem
    {
        private World _world;
        private Engine.Services.AudioService _audio;
        private float _totalTime = 0;
        private Random _rnd = new Random();

        public LootSystem(World world, Engine.Services.AudioService audio)
        {
            _world = world;
            _audio = audio;
        }

        public void Update(float dt)
        {
            _totalTime += dt;

            // 1. Process Loot Collection
            var lootQuery = new QueryDescription().WithAll<Loot, Transform>();
            var playerQuery = new QueryDescription().WithAll<Player, Transform, WeaponTier, Experience, Health>();

            var collectedLoot = new System.Collections.Generic.List<Entity>();

            _world.Query(in lootQuery, (Entity lootEnt, ref Loot loot, ref Transform lootT) =>
            {
                var lootPos = lootT.Position;
                Entity collector = Entity.Null;
                
                // FIX: Capture ref data into local vars for nested lambda scope 🛡️
                var type = loot.Type;
                var value = loot.Value;

                _world.Query(in playerQuery, (Entity pEnt, ref Player p, ref Transform pT, ref WeaponTier wt, ref Experience exp, ref Health h) =>
                {
                    if (Vector3.Distance(lootPos, pT.Position) < 5.5f) // Increased radius 🛡️
                    {
                        collector = pEnt;
                        
                        // --- 🏆 SCAVENGING REWARD ---
                        p.LastReward += 50.0f;
                        p.CumulativeReward += 50.0f;
                        p.DisplayReward += 50.0f;

                        // --- 🔊 AUDIO ---
                        _audio.PlaySound("pickup", volume: 0.8f, position: lootPos);

                        // Apply Loot Effect
                        switch (type)
                        {
                            case LootType.WeaponUpgrade:
                                if (wt.Tier < 5)
                                {
                                    wt.Tier++;
                                    wt.DamageMultiplier += 0.5f;
                                    wt.FireRateMultiplier *= 0.8f; // Faster firing
                                    Console.WriteLine($">>> [Loot] 🔫 WEAPON UPGRADE! {p.Name} reached Tier {wt.Tier}! (+50 Reward) <<<");
                                }
                                break;
                            case LootType.ExperienceBoost:
                                ProgressionSystem.AwardXP(_world, pEnt, value);
                                Console.WriteLine($">>> [Loot] 🧪 XP BOOST! {p.Name} gained {value} XP! (+50 Reward) <<<");
                                break;
                            case LootType.HealthExpansion:
                                h.Max += (int)value;
                                h.Current = h.Max;
                                Console.WriteLine($">>> [Loot] 🩹 HEALTH EXPANSION! {p.Name} Max HP is now {h.Max}! (+50 Reward) <<<");
                                break;
                        }
                    }
                });

                if (collector != Entity.Null)
                {
                    collectedLoot.Add(lootEnt);
                    
                    // CRITICAL: Clear AIPath target after collection to prevent stale targeting! 🛡️✨
                    if (_world.Has<AIPath>(collector))
                    {
                        ref var path = ref _world.Get<AIPath>(collector);
                        path.TargetPosition = Vector3.Zero; // Clear target
                        path.NeedsRecalculation = true;
                    }
                }
            });

            foreach (var e in collectedLoot)
            {
                _world.Destroy(e);
            }
        }

        public void SpawnLootCrate(Vector3 position, LootType type, float value = 1.0f)
        {
            Vector4 color = type switch
            {
                LootType.WeaponUpgrade => new Vector4(1, 0.8f, 0, 1), // Gold 🟡
                LootType.ExperienceBoost => new Vector4(0.8f, 0, 1, 1), // Purple 🟣
                LootType.HealthExpansion => new Vector4(0, 1, 0.5f, 1), // Teal 🟢
                _ => new Vector4(1, 1, 1, 1)
            };

            _world.Create(
                new Transform(position) { Scale = new Vector3(1.5f) },
                new MeshRenderer("cube") { Color = color },
                new Loot(type, value),
                new Floating(position.Y, 0.4f, 2.5f, 1.5f), // Bobbing and rotating 💎✨
                new Lifetime(30.0f) // Crates expire if not picked up
            );
        }
    }
}
