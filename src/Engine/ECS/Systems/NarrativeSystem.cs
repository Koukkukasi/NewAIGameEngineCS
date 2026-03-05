using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Emergent Narrative System — generates dynamic "Battle Reports" from gameplay events.
/// Tracks kills, close calls, boss encounters, and generates prose summaries. 📜
/// </summary>
public class NarrativeSystem : ISystem
{
    private readonly World _world;
    private readonly List<NarrativeEvent> _events = new();
    private readonly Dictionary<int, int> _killStreaks = new(); // entityId → consecutive kills
    private readonly Dictionary<int, float> _lastKillTime = new();
    private float _totalTime = 0;
    private const float KILL_STREAK_WINDOW = 5.0f; // Seconds for kills to count as streak

    public IReadOnlyList<NarrativeEvent> Events => _events;

    public NarrativeSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _totalTime += dt;

        // Detect near-death events (alive but < 10% HP)
        var nearDeathQuery = new QueryDescription().WithAll<Player, Health, Transform>();
        _world.Query(in nearDeathQuery, (Entity e, ref Player p, ref Health h, ref Transform t) =>
        {
            if (!h.IsDead && h.Current > 0 && h.Current < h.Max * 0.1f)
            {
                // Only record once per near-death episode
                if (_totalTime - p.LastDamageTime < 0.5f)
                {
                    RecordEvent(NarrativeEventType.NearDeath, e.Id, t.Position,
                        $"Agent {p.PlayerId} narrowly escaped death with {(int)h.Current} HP!");
                }
            }
        });
    }

    /// <summary>Record a kill event and update kill streaks.</summary>
    public void RecordKill(int killerId, int victimId, Vector3 position, string description = "")
    {
        // Update kill streak
        if (_lastKillTime.TryGetValue(killerId, out float lastTime) && _totalTime - lastTime < KILL_STREAK_WINDOW)
        {
            _killStreaks[killerId] = _killStreaks.GetValueOrDefault(killerId, 0) + 1;
            int streak = _killStreaks[killerId];

            if (streak == 3)
                RecordEvent(NarrativeEventType.KillingSpree, killerId, position, $"Agent {killerId} is on a KILLING SPREE! ({streak} kills)");
            else if (streak == 5)
                RecordEvent(NarrativeEventType.KillingSpree, killerId, position, $"Agent {killerId} is UNSTOPPABLE! ({streak} kills)");
            else if (streak >= 7)
                RecordEvent(NarrativeEventType.KillingSpree, killerId, position, $"Agent {killerId} is GODLIKE! ({streak} kills)");
        }
        else
        {
            _killStreaks[killerId] = 1;
        }

        _lastKillTime[killerId] = _totalTime;
        RecordEvent(NarrativeEventType.Kill, killerId, position, description);
    }

    public void RecordBossDefeat(Vector3 position, string bossName)
    {
        RecordEvent(NarrativeEventType.BossDefeat, -1, position, $"🏆 {bossName} has been DEFEATED!");
    }

    public void RecordObjectiveComplete(string objective)
    {
        RecordEvent(NarrativeEventType.ObjectiveComplete, -1, Vector3.Zero, $"✅ Objective Complete: {objective}");
    }

    private void RecordEvent(NarrativeEventType type, int entityId, Vector3 position, string description)
    {
        // Prevent spam — check if same event type from same entity within 2 seconds
        for (int i = _events.Count - 1; i >= Math.Max(0, _events.Count - 5); i--)
        {
            if (_events[i].Type == type && _events[i].EntityId == entityId && _totalTime - _events[i].Timestamp < 2.0f)
                return;
        }

        _events.Add(new NarrativeEvent
        {
            Type = type,
            EntityId = entityId,
            Position = position,
            Description = description,
            Timestamp = _totalTime
        });

        // Cap event log size
        if (_events.Count > 500) _events.RemoveRange(0, 100);
    }

    /// <summary>
    /// Generate a prose battle report from recorded events.
    /// </summary>
    public string GenerateBattleReport()
    {
        var report = new System.Text.StringBuilder();
        report.AppendLine("═══════════════════════════════");
        report.AppendLine("       ⚔️ BATTLE REPORT ⚔️      ");
        report.AppendLine("═══════════════════════════════");
        report.AppendLine();

        int totalKills = 0;
        int nearDeaths = 0;
        int bossDefeats = 0;
        int streaks = 0;

        foreach (var evt in _events)
        {
            switch (evt.Type)
            {
                case NarrativeEventType.Kill: totalKills++; break;
                case NarrativeEventType.NearDeath: nearDeaths++; break;
                case NarrativeEventType.BossDefeat: bossDefeats++; break;
                case NarrativeEventType.KillingSpree: streaks++; break;
            }
        }

        report.AppendLine($"📊 Total Kills: {totalKills}");
        report.AppendLine($"💀 Near-Death Moments: {nearDeaths}");
        report.AppendLine($"🏆 Bosses Defeated: {bossDefeats}");
        report.AppendLine($"🔥 Killing Sprees: {streaks}");
        report.AppendLine();

        // Highlight top moments
        report.AppendLine("── Highlights ──");
        foreach (var evt in _events)
        {
            if (evt.Type == NarrativeEventType.KillingSpree || 
                evt.Type == NarrativeEventType.BossDefeat ||
                evt.Type == NarrativeEventType.NearDeath)
            {
                report.AppendLine($"  [{evt.Timestamp:F1}s] {evt.Description}");
            }
        }

        return report.ToString();
    }

    public void Clear() => _events.Clear();
}

public struct NarrativeEvent
{
    public NarrativeEventType Type;
    public int EntityId;
    public Vector3 Position;
    public string Description;
    public float Timestamp;
}

public enum NarrativeEventType
{
    Kill,
    Death,
    NearDeath,
    BossDefeat,
    ObjectiveComplete,
    SquadWipe,
    KillingSpree
}
