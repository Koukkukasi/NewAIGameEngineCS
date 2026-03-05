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
                    
                    // 🧠 NEAR-DEATH EXPERIENCE — massive learning event!
                    float hpRatio = h.Current / h.Max;
                    if (hpRatio < 0.25f && _world.Has<AIBehavior>(e))
                    {
                        ref var ai = ref _world.Get<AIBehavior>(e);
                        ai.BraveryScore = Math.Clamp(ai.BraveryScore - 0.20f, 0.1f, 1);
                        ai.PreferredEngageDistance = Math.Clamp(ai.PreferredEngageDistance + 3.0f, 8, 25);
                    }
                }
                // 🧠 HEALTH RECOVERY REWARD — reward healing yourself!
                else if (h.Current > p.LastHealth)
                {
                    p.CumulativeReward += 20.0f; // Reward for gaining health
                    p.LastHealth = h.Current;
                }
                
                // 🧠 SURVIVAL TIME REWARD — +5 points/sec for staying alive!
                p.CumulativeReward += 5.0f * dt;
                
                // 🧠 LOW HP PENALTY — constant pressure to heal!
                if (h.Current / h.Max < 0.40f)
                    p.CumulativeReward -= 2.0f * dt;
                
                // 🧠 Feature #37: HIGH HP BONUS — reward staying healthy!
                if (h.Current / h.Max > 0.80f)
                    p.CumulativeReward += 1.0f * dt;
                
                // 🧠 Feature #39: PERSONALITY RECOVERY DRIFT — slowly normalize!
                if (_world.Has<AIBehavior>(e))
                {
                    ref var ai = ref _world.Get<AIBehavior>(e);
                    // Slowly drift toward neutral personality (prevents permanent trauma)
                    ai.BraveryScore += (0.5f - ai.BraveryScore) * 0.01f * dt;
                    ai.AccuracyConfidence += (0.5f - ai.AccuracyConfidence) * 0.005f * dt;
                    ai.PreferredEngageDistance += (15.0f - ai.PreferredEngageDistance) * 0.005f * dt;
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

            if (playerDead) 
            { 
                requestReset = true; reason = "Player Died"; 
                // 🧠 BRAIN: Death penalty — extra penalty near elites/bosses!
                _world.Query(in playerQuery, (Entity pe, ref Player p, ref Transform pt) => {
                    p.CumulativeReward -= 200.0f; // Base death penalty
                    Vector3 deathPos = pt.Position;
                    float extraPenalty = 0;
                    // Extra penalty if died near elite/boss enemies
                    _world.Query(new QueryDescription().WithAll<Enemy, Transform, Health>(), 
                        (ref Enemy e, ref Transform et, ref Health eh) => {
                        if (eh.IsDead || Vector3.DistanceSquared(deathPos, et.Position) > 30f * 30f) return;
                        if (e.IsElite) extraPenalty += 150.0f;
                        if (e.IsBoss)  extraPenalty += 300.0f;
                    });
                    p.CumulativeReward -= extraPenalty;
                    
                    // 🧠📚 ADAPTIVE LEARNING — death penalty to personality!
                    if (_world.Has<AIBehavior>(pe))
                    {
                        ref var ai = ref _world.Get<AIBehavior>(pe);
                        ai.BraveryScore = Math.Clamp(ai.BraveryScore - 0.15f, 0.1f, 1);  // Learn caution
                        ai.AccuracyConfidence = Math.Clamp(ai.AccuracyConfidence - 0.10f, 0.1f, 1);
                        ai.PreferredEngageDistance = Math.Clamp(ai.PreferredEngageDistance + 2.0f, 8, 25);
                        ai.DeathsTotal++;
                        
                        // 🧠 Feature #38: WEAPON PREFERENCE — penalize weapon if it didn't save us!
                        if (_world.Has<WeaponTier>(pe)) {
                            var wt = _world.Get<WeaponTier>(pe);
                            // Dying with melee weapon = learn to prefer ranged
                            if (wt.Type == WeaponType.Shotgun || wt.Type == WeaponType.Standard)
                                ai.PreferredEngageDistance = Math.Clamp(ai.PreferredEngageDistance + 1.0f, 8, 25);
                        }
                        
                        Console.WriteLine($"[BRAIN] 🧠 P{p.PlayerId} died! Bravery→{ai.BraveryScore:F2} Dist→{ai.PreferredEngageDistance:F0}u (learning caution)");
                        ai.KillsThisLife = 0;
                    }
                });
            } 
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
                        
                        // 🧠📚 ADAPTIVE LEARNING — win bonus to personality!
                        if (_world.Has<AIBehavior>(pe))
                        {
                            ref var ai = ref _world.Get<AIBehavior>(pe);
                            ai.BraveryScore = Math.Clamp(ai.BraveryScore + 0.10f, 0.1f, 1);
                            ai.AccuracyConfidence = Math.Clamp(ai.AccuracyConfidence + 0.05f, 0.1f, 1);
                            ai.PreferredEngageDistance = Math.Clamp(ai.PreferredEngageDistance - 1.0f, 8, 25);
                            Console.WriteLine($"[BRAIN] 🧠 P{p.PlayerId} WON! Bravery→{ai.BraveryScore:F2} Dist→{ai.PreferredEngageDistance:F0}u (growing confident)");
                        }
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
