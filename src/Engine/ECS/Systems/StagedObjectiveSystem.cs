using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Staged objective system for round progression.
/// Gates progress through sequential objectives: Clear Enemies → Destroy Crystals → Defeat Boss. 🎯
/// </summary>
public class StagedObjectiveSystem : ISystem
{
    private readonly World _world;
    private ObjectiveStage _currentStage = ObjectiveStage.ClearEnemies;
    private int _currentRound = 0;
    private float _stageTransitionTimer = 0;
    private bool _stageComplete = false;
    private float _notificationTimer = 0;

    public ObjectiveStage CurrentStage => _currentStage;
    public int CurrentRound => _currentRound;
    public bool IsTransitioning => _stageComplete;

    public StagedObjectiveSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _notificationTimer += dt;

        if (_stageComplete)
        {
            _stageTransitionTimer += dt;
            if (_stageTransitionTimer >= 3.0f) // 3s pause between stages
            {
                AdvanceStage();
                _stageComplete = false;
                _stageTransitionTimer = 0;
            }
            return;
        }

        switch (_currentStage)
        {
            case ObjectiveStage.ClearEnemies:
                CheckEnemiesCleared();
                break;
            case ObjectiveStage.DestroyCrystals:
                CheckCrystalsDestroyed();
                break;
            case ObjectiveStage.DefeatBoss:
                CheckBossDefeated();
                break;
            case ObjectiveStage.RoundComplete:
                StartNewRound();
                break;
        }
    }

    private void CheckEnemiesCleared()
    {
        int enemyCount = 0;
        var q = new QueryDescription().WithAll<Enemy, Health>();
        _world.Query(in q, (ref Health h) => { if (!h.IsDead) enemyCount++; });

        if (enemyCount <= 0)
        {
            _stageComplete = true;
            SpawnNotification("⚔️ ENEMIES CLEARED! Destroy the crystals!", new Vector4(0, 1, 0.5f, 1));
        }
    }

    private void CheckCrystalsDestroyed()
    {
        int crystalCount = 0;
        var q = new QueryDescription().WithAll<VoidCrystal, Health>();
        _world.Query(in q, (ref Health h) => { if (!h.IsDead) crystalCount++; });

        if (crystalCount <= 0)
        {
            _stageComplete = true;
            SpawnNotification("💎 CRYSTALS DESTROYED! Boss incoming!", new Vector4(1, 0, 0.5f, 1));
        }
    }

    private void CheckBossDefeated()
    {
        int bossCount = 0;
        var q = new QueryDescription().WithAll<Boss, Health>();
        _world.Query(in q, (ref Health h) => { if (!h.IsDead) bossCount++; });

        if (bossCount <= 0)
        {
            _stageComplete = true;
            _currentStage = ObjectiveStage.RoundComplete;
            SpawnNotification($"🏆 ROUND {_currentRound} COMPLETE!", new Vector4(1, 1, 0, 1));
        }
    }

    private void AdvanceStage()
    {
        _currentStage = _currentStage switch
        {
            ObjectiveStage.ClearEnemies => ObjectiveStage.DestroyCrystals,
            ObjectiveStage.DestroyCrystals => ObjectiveStage.DefeatBoss,
            ObjectiveStage.DefeatBoss => ObjectiveStage.RoundComplete,
            _ => ObjectiveStage.ClearEnemies
        };
    }

    private void StartNewRound()
    {
        _currentRound++;
        _currentStage = ObjectiveStage.ClearEnemies;
        SpawnNotification($"🔔 ROUND {_currentRound} BEGIN!", new Vector4(1, 1, 1, 1));
    }

    private void SpawnNotification(string text, Vector4 color)
    {
        if (_notificationTimer < 1.0f) return; // Prevent spam
        _notificationTimer = 0;

        // Center-screen notification via floating text at camera position
        _world.Create(
            new Transform(new Vector3(0, 20, 0)),
            new FloatingText(text, new Vector3(0, 20, 0), color, 3.0f),
            new Lifetime(3.0f)
        );
    }
}

public enum ObjectiveStage
{
    ClearEnemies,
    DestroyCrystals,
    DefeatBoss,
    RoundComplete
}
