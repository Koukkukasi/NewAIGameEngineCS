using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;

namespace Engine.Core;

/// <summary>
/// Lightweight typed event bus for decoupling inter-system communication.
/// Thread-safe publish/subscribe with zero-allocation event structs.
/// </summary>
public static class EventBus
{
    private static readonly ConcurrentDictionary<Type, List<Delegate>> _subscribers = new();
    private static readonly object _lock = new();

    /// <summary>Subscribe to a typed event.</summary>
    public static void Subscribe<T>(Action<T> handler) where T : struct
    {
        var type = typeof(T);
        lock (_lock)
        {
            if (!_subscribers.TryGetValue(type, out var list))
            {
                list = new List<Delegate>();
                _subscribers[type] = list;
            }
            list.Add(handler);
        }
    }

    /// <summary>Unsubscribe from a typed event.</summary>
    public static void Unsubscribe<T>(Action<T> handler) where T : struct
    {
        var type = typeof(T);
        lock (_lock)
        {
            if (_subscribers.TryGetValue(type, out var list))
            {
                list.Remove(handler);
            }
        }
    }

    /// <summary>Publish a typed event to all subscribers.</summary>
    public static void Publish<T>(T evt) where T : struct
    {
        var type = typeof(T);
        List<Delegate>? snapshot;
        lock (_lock)
        {
            if (!_subscribers.TryGetValue(type, out var list)) return;
            snapshot = new List<Delegate>(list); // Snapshot to avoid mutation during iteration
        }

        foreach (var handler in snapshot)
        {
            try
            {
                ((Action<T>)handler)(evt);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[EventBus] Error in {type.Name} handler: {ex.Message}");
            }
        }
    }

    /// <summary>Clear all subscribers. Call on world reset or dispose.</summary>
    public static void Clear()
    {
        lock (_lock)
        {
            _subscribers.Clear();
        }
    }

    /// <summary>Clear subscribers for a specific event type.</summary>
    public static void Clear<T>() where T : struct
    {
        lock (_lock)
        {
            _subscribers.TryRemove(typeof(T), out _);
        }
    }
}

// ═══════════════════════════════════════════════════════════
// EVENT TYPES — Zero-allocation readonly structs
// ═══════════════════════════════════════════════════════════

/// <summary>Fired when the world resets for a new round.</summary>
public readonly struct RoundResetEvent
{
    public readonly int NewRoundNumber;
    public RoundResetEvent(int roundNumber) => NewRoundNumber = roundNumber;
}

/// <summary>Fired when an entity is killed.</summary>
public readonly struct EntityKilledEvent
{
    public readonly Entity Victim;
    public readonly Entity Killer;
    public readonly Vector3 Position;
    public EntityKilledEvent(Entity victim, Entity killer, Vector3 position)
    {
        Victim = victim;
        Killer = killer;
        Position = position;
    }
}

/// <summary>Fired when a team scores a kill.</summary>
public readonly struct ScoreChangedEvent
{
    public readonly int TeamId; // 0 = Red, 1 = Blue
    public readonly int NewScore;
    public ScoreChangedEvent(int teamId, int newScore)
    {
        TeamId = teamId;
        NewScore = newScore;
    }
}

/// <summary>Fired when the round ends with a winner.</summary>
public readonly struct RoundEndedEvent
{
    public readonly string WinMessage;
    public readonly int WinningTeamId; // -1 = tie
    public RoundEndedEvent(string winMessage, int winningTeamId)
    {
        WinMessage = winMessage;
        WinningTeamId = winningTeamId;
    }
}

// ═══════════════════════════════════════════════════════════
// Phase 47 — Additional Game Events
// ═══════════════════════════════════════════════════════════

/// <summary>Fired when two physics bodies collide.</summary>
public struct CollisionEvent
{
    public Entity EntityA;
    public Entity EntityB;
    public Vector3 ContactPoint;
    public Vector3 Normal;
    public float Depth;
    public CollisionPhase Phase;

    public CollisionEvent(Entity a, Entity b, Vector3 point, Vector3 normal, float depth, CollisionPhase phase)
    {
        EntityA = a; EntityB = b;
        ContactPoint = point; Normal = normal;
        Depth = depth; Phase = phase;
    }
}

public enum CollisionPhase { Enter, Stay, Exit }

/// <summary>Fired when an entity takes damage.</summary>
public struct DamageEvent
{
    public Entity Source;
    public Entity Target;
    public float Amount;
    public Vector3 HitPoint;
    public DamageType Type;

    public DamageEvent(Entity source, Entity target, float amount, Vector3 hitPoint = default, DamageType type = DamageType.Direct)
    {
        Source = source; Target = target;
        Amount = amount; HitPoint = hitPoint; Type = type;
    }
}

public enum DamageType { Direct, Splash, Fire, Kinetic, Explosive }

/// <summary>Fired when a projectile hits something.</summary>
public struct ProjectileHitEvent
{
    public Entity Projectile;
    public Entity Target;
    public Vector3 HitPoint;
    public Vector3 Normal;
    public float Damage;
    public bool Penetrated;

    public ProjectileHitEvent(Entity projectile, Entity target, Vector3 hit, Vector3 normal, float damage, bool penetrated)
    {
        Projectile = projectile; Target = target;
        HitPoint = hit; Normal = normal;
        Damage = damage; Penetrated = penetrated;
    }
}

/// <summary>Fired when a player picks up an item.</summary>
public struct PickupEvent
{
    public Entity Player;
    public Entity Pickup;
    public string PickupType;
    public float Value;

    public PickupEvent(Entity player, Entity pickup, string type, float value)
    {
        Player = player; Pickup = pickup;
        PickupType = type; Value = value;
    }
}

/// <summary>Fired when all enemies in a wave are eliminated.</summary>
public struct WaveCompleteEvent
{
    public int WaveNumber;
    public int EnemiesKilled;
    public float Duration;

    public WaveCompleteEvent(int wave, int killed, float duration)
    {
        WaveNumber = wave; EnemiesKilled = killed; Duration = duration;
    }
}

/// <summary>Fired when an explosion occurs.</summary>
public struct ExplosionEvent
{
    public Vector3 Position;
    public float Radius;
    public float Damage;
    public Entity Source;

    public ExplosionEvent(Vector3 position, float radius, float damage, Entity source = default)
    {
        Position = position; Radius = radius;
        Damage = damage; Source = source;
    }
}

/// <summary>Fired to request a sound effect be played.</summary>
public struct SoundEvent
{
    public string ClipName;
    public Vector3 Position;
    public float Volume;
    public bool Is3D;

    public SoundEvent(string clip, Vector3 position, float volume = 1f, bool is3D = true)
    {
        ClipName = clip; Position = position;
        Volume = volume; Is3D = is3D;
    }
}

/// <summary>Fired when an entity enters a trigger volume.</summary>
public struct TriggerEnterEvent
{
    public Entity Trigger;
    public Entity Other;
    public string TriggerTag;

    public TriggerEnterEvent(Entity trigger, Entity other, string tag = "")
    {
        Trigger = trigger; Other = other; TriggerTag = tag;
    }
}

/// <summary>Fired when an entity exits a trigger volume.</summary>
public struct TriggerExitEvent
{
    public Entity Trigger;
    public Entity Other;
    public string TriggerTag;

    public TriggerExitEvent(Entity trigger, Entity other, string tag = "")
    {
        Trigger = trigger; Other = other; TriggerTag = tag;
    }
}

