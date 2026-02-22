using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Services;

namespace Engine.ECS.Systems
{
    public class TrainingSystem : ISystem
    {
        private World _world;
        private float _timeSinceLastReset = 0;
        private const float MAX_EPISODE_TIME = 600.0f; // EXTENDED TO 10 MINS (Prevent frantic resets) 🛡️⏳✨
        private float _resetCooldown = 0;
        private float _lastLogTime = 0;
        public int CurriculumLevel { get; private set; } = 0;
        public int WinsToNextLevel => 3 - _consecutiveWins; // Exposed for UI 📊
        private int _consecutiveWins = 0;

        private int _consecutiveLosses = 0;
        private bool _targetsHaveSpawned = false; // FIX: Track if enemies existed 🛡️

        public TrainingSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            _timeSinceLastReset += dt;
            if (_resetCooldown > 0)
            {
                _resetCooldown -= dt;
                return;
            }

            // --- 📢 PERIODIC STATUS LOG ---
            if (_timeSinceLastReset - _lastLogTime > 10.0f)
            {
                float timeLeft = MAX_EPISODE_TIME - _timeSinceLastReset;
                Console.WriteLine($"[Training] Status: Level {CurriculumLevel} | Wins: {_consecutiveWins}/3 | Time Left: {timeLeft:F0}s");
                _lastLogTime = _timeSinceLastReset;
            }

            // 1. Monitor Episode Termination & Rewards
            var playerQuery = new QueryDescription().WithAll<Player, Health, Transform>();
            var targetQuery = new QueryDescription().WithAll<Enemy, Health>();
            
            bool playerDead = false;
            
            _world.Query(in playerQuery, (Entity e, ref Player p, ref Health h, ref Transform t) => 
            { 
                if (h.Current <= 0) playerDead = true; 

                // --- DAMAGE PENALTY 🩸 ---
                if (h.Current < p.LastHealth)
                {
                    float damage = p.LastHealth - h.Current;
                    p.LastReward -= damage * 2.0f; // 2x penalty for taking damage
                    p.CumulativeReward -= damage * 2.0f;
                    p.LastHealth = h.Current;
                }
            });

            bool targetDead = true; 
            bool targetFound = false;
            _world.Query(in targetQuery, (Entity e, ref Health h) => { 
                targetFound = true;
                if (h.Current > 0) targetDead = false; 
            });

            // CRITICAL: Win Condition Fix 🛡️🏆
            if (targetFound) _targetsHaveSpawned = true;
            
            // If targets spawned but now none are found, they are dead -> targetDead remains true
            // If targets never spawned, we can't win yet -> targetDead = false
            if (!_targetsHaveSpawned) targetDead = false; 

            bool requestReset = false;
            string reason = "";

            if (playerDead) { requestReset = true; reason = "Player Died"; } 
            if (targetDead) { requestReset = true; reason = "Target Eliminated"; }
            if (_timeSinceLastReset > MAX_EPISODE_TIME) { requestReset = true; reason = "Timeout"; }

            if (requestReset && GameEngine.Instance != null)
            {
                if (reason == "Target Eliminated")
                {
                    // --- REWARD ASSIGNMENT & EFFICIENCY BONUS 🏆 ---
                    var pQuery = new QueryDescription().WithAll<Player>();
                    _world.Query(in pQuery, (Entity pe, ref Player p) => {
                        float efficiencyBonus = Math.Max(0, (MAX_EPISODE_TIME - _timeSinceLastReset) * 10.0f);
                        p.LastReward += 500.0f + efficiencyBonus;
                        p.CumulativeReward += 500.0f + efficiencyBonus;
                    });

                    _consecutiveWins++;
                    _consecutiveLosses = 0; // Reset loss streak on win
                    if (_consecutiveWins >= 3 && CurriculumLevel < 5) // Extended to level 5 🚀
                    {
                        CurriculumLevel++;
                        _consecutiveWins = 0;
                        Console.WriteLine($"[Training] >>> CURRICULUM UPGRADE: Level {CurriculumLevel}/5! <<<");
                    }
                }
                else if (reason == "Timeout" || reason == "Player Died")
                {
                    // Timeout/Death = Loss ❌
                    _consecutiveLosses++;
                    _consecutiveWins = 0;
                    if (_consecutiveLosses >= 3 && CurriculumLevel > 0)
                    {
                        CurriculumLevel--;
                        _consecutiveLosses = 0;
                        Console.WriteLine($"[Training] <<< CURRICULUM DEMOTION: Level {CurriculumLevel}/5 (3 losses) >>>");
                    }
                }
                else
                {
                    _consecutiveWins = 0;
                }

                Console.WriteLine($"");
                Console.WriteLine($"★★★ [Training] EPISODE OVER: {reason} ★★★");
                Console.WriteLine($"    Time: {_timeSinceLastReset:F1}s | Enemies Found: {targetFound}");
                GameEngine.Instance.TriggerManualReset(); 
                _timeSinceLastReset = 0;
                _lastLogTime = 0;
                _targetsHaveSpawned = false; // Reset tracker 🛡️
                _resetCooldown = 1.0f; // Snappy 1s respawn as requested 🛡️⏳⚡✨
            }
        }
    }
}
