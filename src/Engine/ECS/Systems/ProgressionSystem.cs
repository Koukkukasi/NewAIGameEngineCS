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
                    h.Max += 20;
                    h.Current = h.Max; // Full Heal on Level Up!
                    p.Speed += 2.0f;
                    
                    // AI REWARD SIGNAL 🧠✨
                    p.LastReward += 1000.0f; // Big reward for leveling up
                    p.CumulativeReward += 1000.0f;

                    Console.WriteLine($">>> ⭐ LEVEL UP! Player {p.Name} reached Level {exp.Level}! ⭐ <<<");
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
