using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Architect Mode — fully automated AI vs AI spectator mode.
/// Both Red and Blue teams controlled by AI for rapid debugging and strategy evaluation.
/// Spectator camera auto-follows exciting events. 🏛️👁️
/// </summary>
public class ArchitectMode : ISystem
{
    private readonly World _world;
    private bool _isActive = false;
    private float _cameraFollowTimer = 0;
    private const float CAMERA_SWITCH_INTERVAL = 5.0f;
    private Vector3 _spectatorTarget = Vector3.Zero;
    private float _totalTime = 0;
    
    // Telemetry
    public int TotalDecisions { get; private set; }
    public int RedTeamKills { get; private set; }
    public int BlueTeamKills { get; private set; }
    public float AvgFPS { get; private set; }
    private float _fpsAccum = 0;
    private int _fpsSamples = 0;

    public bool IsActive => _isActive;
    public Vector3 SpectatorTarget => _spectatorTarget;

    public ArchitectMode(World world)
    {
        _world = world;
    }

    /// <summary>Activate Architect Mode — disable all player input, AI controls everything.</summary>
    public void Activate()
    {
        _isActive = true;
        Console.WriteLine("[Architect] 🏛️ Architect Mode ACTIVATED — AI vs AI spectator mode");

        BattleLog.Add("🏛️ ARCHITECT MODE: AI vs AI battle commencing!", BattleLogType.Info);
    }

    public void Deactivate()
    {
        _isActive = false;
        Console.WriteLine("[Architect] 🏛️ Architect Mode DEACTIVATED");
    }

    public void Update(float dt)
    {
        if (!_isActive) return;
        _totalTime += dt;

        // FPS tracking
        if (dt > 0)
        {
            _fpsAccum += 1.0f / dt;
            _fpsSamples++;
            if (_fpsSamples >= 60)
            {
                AvgFPS = _fpsAccum / _fpsSamples;
                _fpsAccum = 0;
                _fpsSamples = 0;
            }
        }

        // Auto-follow camera: find most exciting position (highest combat density)
        _cameraFollowTimer += dt;
        if (_cameraFollowTimer >= CAMERA_SWITCH_INTERVAL)
        {
            _cameraFollowTimer = 0;
            UpdateSpectatorTarget();
        }

        TotalDecisions++;
    }

    private void UpdateSpectatorTarget()
    {
        Vector3 bestPos = Vector3.Zero;
        float bestScore = 0;

        // Collect candidate positions with scoring
        var combatQuery = new QueryDescription().WithAll<Transform, Health, AIBehavior, Faction>();
        _world.Query(in combatQuery, (ref Transform t, ref Health h, ref AIBehavior ai, ref Faction f) =>
        {
            if (h.IsDead) return;

            float score = 0;
            if (ai.CurrentState == Shared.Components.AIState.Chasing) score += 3.0f;
            if (ai.CurrentState == Shared.Components.AIState.Flanking) score += 2.0f;
            if (h.Current < h.Max * 0.3f) score += 5.0f;

            // Use local copies for nested lambda
            var myPos = t.Position;
            var myFaction = f.Type;
            int nearbyCount = 0;
            var nearQuery = new QueryDescription().WithAll<Transform, Health, Faction>();
            _world.Query(in nearQuery, (ref Transform nt, ref Health nh, ref Faction nf) =>
            {
                if (!nh.IsDead && nf.Type != myFaction && Vector3.Distance(myPos, nt.Position) < 30f)
                    nearbyCount++;
            });
            score += nearbyCount * 2.0f;

            if (score > bestScore)
            {
                bestScore = score;
                bestPos = t.Position;
            }
        });

        if (bestScore > 0)
            _spectatorTarget = bestPos;
    }

    /// <summary>Generate performance report for architect mode session.</summary>
    public string GetPerformanceReport()
    {
        return $"[Architect Report]\n" +
               $"  Duration: {_totalTime:F1}s\n" +
               $"  Avg FPS: {AvgFPS:F1}\n" +
               $"  Decisions/frame: {TotalDecisions}\n" +
               $"  Red Kills: {RedTeamKills}\n" +
               $"  Blue Kills: {BlueTeamKills}";
    }
}
