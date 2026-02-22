using System;
using System.Collections.Concurrent;

namespace Engine.Services;

/// <summary>
/// High-performance generic object pool for reducing allocations.
/// Thread-safe for concurrent access from multiple systems.
/// </summary>
public class ObjectPool<T> where T : class, new()
{
    private readonly ConcurrentBag<T> _pool = new();
    private readonly Func<T> _factory;
    private readonly Action<T>? _reset;
    private readonly int _maxSize;
    
    private int _created;
    private int _reused;

    /// <summary>
    /// Create a new object pool.
    /// </summary>
    /// <param name="factory">Factory function to create new instances (optional, uses new() by default)</param>
    /// <param name="reset">Reset action to clean object before reuse (optional)</param>
    /// <param name="maxSize">Maximum pool size (default 1000)</param>
    /// <param name="prewarm">Number of objects to pre-allocate (default 0)</param>
    public ObjectPool(Func<T>? factory = null, Action<T>? reset = null, int maxSize = 1000, int prewarm = 0)
    {
        _factory = factory ?? (() => new T());
        _reset = reset;
        _maxSize = maxSize;
        
        // Pre-warm the pool
        for (int i = 0; i < prewarm; i++)
        {
            _pool.Add(_factory());
            _created++;
        }
    }

    /// <summary>
    /// Get an object from the pool or create a new one.
    /// </summary>
    public T Get()
    {
        if (_pool.TryTake(out var obj))
        {
            _reused++;
            return obj;
        }

        _created++;
        return _factory();
    }

    /// <summary>
    /// Return an object to the pool for reuse.
    /// </summary>
    public void Return(T obj)
    {
        if (_pool.Count < _maxSize)
        {
            _reset?.Invoke(obj);
            _pool.Add(obj);
        }
        // If pool is full, let GC collect it
    }

    /// <summary>
    /// Clear all pooled objects.
    /// </summary>
    public void Clear()
    {
        while (_pool.TryTake(out _)) { }
    }

    /// <summary>
    /// Statistics for debugging/profiling.
    /// </summary>
    public (int Created, int Reused, int Pooled) Stats => (_created, _reused, _pool.Count);
}

/// <summary>
/// Specialized pool for component-based game objects.
/// Tracks entity IDs for ECS integration.
/// </summary>
public static class PoolManager
{
    // Projectile pool - heavily used in combat
    public static readonly ObjectPool<ProjectileData> Projectiles = new(
        factory: () => new ProjectileData(),
        reset: p => p.Reset(),
        maxSize: 500,
        prewarm: 100
    );

    // VFX pool - explosions, muzzle flashes, etc.
    public static readonly ObjectPool<VFXData> VFX = new(
        factory: () => new VFXData(),
        reset: v => v.Reset(),
        maxSize: 200,
        prewarm: 50
    );

    // Print pool statistics
    public static void PrintStats()
    {
        var proj = Projectiles.Stats;
        var vfx = VFX.Stats;
        Console.WriteLine($"[PoolManager] Projectiles: {proj.Created} created, {proj.Reused} reused, {proj.Pooled} pooled");
        Console.WriteLine($"[PoolManager] VFX: {vfx.Created} created, {vfx.Reused} reused, {vfx.Pooled} pooled");
    }

    public static void Clear()
    {
        Projectiles.Clear();
        VFX.Clear();
    }
}

/// <summary>
/// Poolable projectile data - lightweight struct for projectile properties.
/// </summary>
public class ProjectileData
{
    public int OwnerId;
    public int OwnerEntityId;
    public Shared.Components.FactionType Faction;
    public System.Numerics.Vector3 Position;
    public System.Numerics.Vector3 Direction;
    public float Speed;
    public float Damage;
    public float Lifetime;
    public bool IsActive;
    
    public void Reset()
    {
        OwnerId = 0;
        OwnerEntityId = 0;
        Faction = Shared.Components.FactionType.Neutral;
        Position = System.Numerics.Vector3.Zero;
        Direction = System.Numerics.Vector3.Zero;
        Speed = 0;
        Damage = 0;
        Lifetime = 0;
        IsActive = false;
    }
}

/// <summary>
/// Poolable VFX data for particle effects.
/// </summary>
public class VFXData
{
    public System.Numerics.Vector3 Position;
    public System.Numerics.Vector4 Color;
    public float Scale;
    public float Lifetime;
    public string Type = "";
    public bool IsActive;
    
    public void Reset()
    {
        Position = System.Numerics.Vector3.Zero;
        Color = System.Numerics.Vector4.One;
        Scale = 1f;
        Lifetime = 0;
        Type = "";
        IsActive = false;
    }
}
