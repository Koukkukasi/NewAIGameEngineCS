using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

public class QuestSystem : ISystem
{
    private readonly World _world;
    private readonly QueryDescription _questQuery = new QueryDescription().WithAll<Miniquest>();
    private readonly QueryDescription _playerQuery = new QueryDescription().WithAll<Player, Experience>();
    private readonly QueryDescription _exitQuery = new QueryDescription().WithAll<ExitPoint>();

    // Tracking state
    private int _lastTotalKills = 0;
    private int _lastTotalDiamonds = 0;

    public QuestSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        // 1. Calculate global progress deltas for this frame
        int totalKills = 0;
        int totalDiamonds = 0;

        _world.Query(in _playerQuery, (ref Player p) =>
        {
            // We'll use p.Kills and p.DiamondsCollected if they exist, 
            // or infer from p.Statistics if available.
            totalKills += p.Kills;
            totalDiamonds += p.DiamondsCollected;
        });

        int killDelta = _lastTotalKills > 0 ? totalKills - _lastTotalKills : 0;
        int diamondDelta = _lastTotalDiamonds > 0 ? totalDiamonds - _lastTotalDiamonds : 0;
        
        _lastTotalKills = totalKills;
        _lastTotalDiamonds = totalDiamonds;

        bool mainQuestActive = false;

        // 2. Update all active quests
        _world.Query(in _questQuery, (Entity entity, ref Miniquest quest) =>
        {
            if (quest.IsCompleted) return;

            // Apply progress based on type
            if (quest.Type == QuestType.KillEnemies && killDelta > 0)
            {
                quest.CurrentCount = Math.Min(quest.TargetCount, quest.CurrentCount + killDelta);
            }
            else if (quest.Type == QuestType.CollectDiamonds && diamondDelta > 0)
            {
                quest.CurrentCount = Math.Min(quest.TargetCount, quest.CurrentCount + diamondDelta);
            }

            // Check for completion
            if (quest.CurrentCount >= quest.TargetCount)
            {
                CompleteQuest(entity, ref quest);
            }
            else if (quest.IsMainQuest)
            {
                mainQuestActive = true;
            }
        });

        // 3. Update Exit Portal state — requires BOTH quest completion AND boss kill
        bool bossAlive = false;
        _world.Query(new QueryDescription().WithAll<Enemy, Health>(), (ref Enemy e, ref Health h) =>
        {
            if (e.IsBoss && !h.IsDead) bossAlive = true;
        });

        _world.Query(in _exitQuery, (ref ExitPoint ep) =>
        {
            if (mainQuestActive || bossAlive)
            {
                ep.IsActive = false; // Locked: quest not done or boss still alive
            }
            else if (!ep.IsActive && GameStateSystem.DungeonDepth > 0)
            {
                // Unlock ONLY when quest is done AND boss is dead!
                ep.IsActive = true;
                Console.WriteLine(">>> 🏛️ BOSS DEFEATED + QUEST COMPLETE! EXIT UNLOCKED! 🏆 <<<");
            }
        });
    }

    private void CompleteQuest(Entity entity, ref Miniquest quest)
    {
        quest.IsCompleted = true;
        string description = quest.Description;
        float rewardXp = quest.RewardXP;
        bool isMain = quest.IsMainQuest;

        Console.WriteLine($">>> 🌟 QUEST COMPLETE: {description} 🌟 <<<");

        // Award rewards to all players (Co-op progression)
        _world.Query(in _playerQuery, (Entity pEnt, ref Player p, ref Experience exp) =>
        {
            ProgressionSystem.AwardXP(_world, pEnt, rewardXp);
            p.LastReward += rewardXp * 0.5f;
            p.CumulativeReward += rewardXp * 0.5f;
        });

        if (isMain)
        {
            Console.WriteLine(">>> 🏛️ MAIN OBJECTIVE CLEARED! BOSS INCOMING! 👑💀 <<<");
            
            // 👑 SPAWN FLOOR BOSS directly — appears AFTER quest is done!
            int depth = GameStateSystem.DungeonDepth;
            var roomCenters = Engine.Services.MapCreator.RoomCenters;
            if (roomCenters != null && roomCenters.Count >= 2)
            {
                float tileSize = Engine.Services.MapCreator.TileSize;
                Vector3 spawnCenter = new Vector3(9 * tileSize, 2.0f, 9 * tileSize);
                var sorted = new List<Vector3>(roomCenters);
                sorted.Sort((a, b) => Vector3.Distance(b, spawnCenter).CompareTo(Vector3.Distance(a, spawnCenter)));
                Vector3 bossPos = sorted[0]; // FARTHEST room from player spawn
                bossPos.Y = 2.0f;
                
                float bossHealth = 300.0f + depth * 150.0f;
                float bossScale = 6.0f + depth * 0.5f;
                float bossSpeed = 2.5f + depth * 0.2f;
                int weaponTier = Math.Min(5, 2 + depth / 2);
                
                string[] bossNames = { "Void Overlord", "Abyssal Titan", "Shadow Monarch", "Nether Colossus", "Phantom Warlord" };
                string bossName = bossNames[depth % bossNames.Length];
                
                _world.Create(
                    new Transform(bossPos) { Scale = new Vector3(bossScale) },
                    new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.05f, 0.05f, 1) },
                    new RigidBody(BodyType.Dynamic, 15.0f),
                    new Collider(ColliderType.Sphere, new Vector3(bossScale)),
                    new Enemy(EnemyType.Tank) { MoveSpeed = bossSpeed, IsBoss = true, Tier = depth + 1 },
                    new Faction(FactionType.Enemy),
                    new Health(bossHealth),
                    new WeaponTier(WeaponType.Heavy, weaponTier) { DamageMultiplier = 3.0f + depth * 0.5f },
                    new AIBehavior(),
                    new AIPath(bossPos),
                    new VFXComponent(new Vector4(1, 0.3f, 0, 1))
                );
                
                // Floating boss name label
                _world.Create(
                    new Transform(bossPos + Vector3.UnitY * (bossScale + 3.0f)),
                    new FloatingText($"👑 {bossName}", bossPos + Vector3.UnitY * (bossScale + 3.0f), new Vector4(1, 0.2f, 0.2f, 1), 999f)
                );
                
                Console.WriteLine($"[BOSS] 👑 {bossName} has appeared! HP={bossHealth:F0}, Scale={bossScale:F1}");
            }
        }
    }

    /// <summary>
    /// Resets tracking state for a new floor.
    /// </summary>
    public void OnFloorReset()
    {
        _lastTotalKills = 0;
        _lastTotalDiamonds = 0;
    }
}
