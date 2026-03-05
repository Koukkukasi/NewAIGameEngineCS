using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class ProgressionSystem : ISystem
    {
        private World _world;
        private float _totalTime = 0;

        public ProgressionSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            _totalTime += dt;

            // 1. Process XP Gain (Experience points awarded by other systems via LastReward check or similar)
            // For now, we'll monitor if a player's LastReward has increased significantly or if we have dedicated XP gain logic.
            
            var progressionQuery = new QueryDescription().WithAll<Experience, Player, Health>();
            _world.Query(in progressionQuery, (Entity e, ref Experience exp, ref Player p, ref Health h) =>
            {
                // Check for Level Up
                if (exp.CurrentXP >= exp.RequiredXP)
                {
                    exp.Level++;
                    exp.CurrentXP -= exp.RequiredXP;
                    exp.RequiredXP *= 1.5f; // Exponential complexity

                    // Stat Boosts 🚀
                    h.Max += 10;              // +10 HP per level
                    h.Current = h.Max;        // Full Heal on Level Up!
                    p.ShieldMax += 5;         // +5 Shield capacity per level
                    p.ShieldCurrent = p.ShieldMax; // Full Shield restore!
                    p.Speed += 1.0f;          // +1 Speed per level
                    
                    // Damage boost via weapon tier
                    if (_world.Has<WeaponTier>(e))
                    {
                        ref var wt = ref _world.Get<WeaponTier>(e);
                        wt.DamageMultiplier += 0.05f; // +5% damage per level
                    }
                    
                    // AI REWARD SIGNAL 🧠✨
                    p.LastReward += 1000.0f; // Big reward for leveling up
                    p.CumulativeReward += 1000.0f;

                    // 🌟 FLOATING LEVEL UP TEXT + CELEBRATION PARTICLES!
                    if (_world.Has<Transform>(e))
                    {
                        ref var tr = ref _world.Get<Transform>(e);
                        _world.Create(
                            new Transform(tr.Position + Vector3.UnitY * 5.0f),
                            new FloatingText($"⭐ LEVEL {exp.Level}!", tr.Position + Vector3.UnitY * 5.0f, new Vector4(1, 1, 0.2f, 1), 2.0f),
                            new Floating(tr.Position.Y + 5.0f, 0.5f, 1.0f, 0.5f)
                        );
                        
                        // 🎉 Feature #40: LEVEL-UP CELEBRATION PARTICLES!
                        for (int pi = 0; pi < 5; pi++)
                        {
                            float angle = pi * MathF.PI * 2.0f / 5.0f;
                            var burstDir = new Vector3(MathF.Cos(angle), 0.5f, MathF.Sin(angle));
                            _world.Create(
                                new Transform(tr.Position + Vector3.UnitY * 2.0f) { Scale = Vector3.One * 2.0f },
                                new MeshRenderer("sphere") { Color = new Vector4(1, 0.9f, 0.3f, 1) },
                                new Particle(burstDir * 12.0f, new Vector4(1, 0.8f, 0, 1), 0.5f, 10.0f),
                                new Lifetime(0.5f)
                            );
                        }
                    }
                    
                    // 🧠 Feature #41: AI BRAVERY BOOST on level-up!
                    if (_world.Has<AIBehavior>(e))
                    {
                        ref var ai = ref _world.Get<AIBehavior>(e);
                        ai.BraveryScore = Math.Clamp(ai.BraveryScore + 0.10f, 0.1f, 1);
                        ai.AccuracyConfidence = Math.Clamp(ai.AccuracyConfidence + 0.05f, 0.1f, 1);
                    }

                    Console.WriteLine($">>> ⭐ LEVEL UP! Player {p.Name} reached Level {exp.Level}! HP:{h.Max} Shield:{p.ShieldMax} ⭐ <<<");
                }
            });
        }

        public static void AwardXP(World world, Entity player, float amount)
        {
            if (world.Has<Experience>(player))
            {
                ref var exp = ref world.Get<Experience>(player);
                exp.CurrentXP += amount;
                
                // Also give small immediate reward for XP gain (Feedback loop)
                if (world.Has<Player>(player)) 
                {
                    ref var p = ref world.Get<Player>(player);
                    p.LastReward += amount * 0.1f; 
                    p.CumulativeReward += amount * 0.1f;
                }
                
                Console.WriteLine($"[RPG] Player {player.Id} gained {amount} XP (Total: {exp.CurrentXP})");
            }
        }
    }
}
