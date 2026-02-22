// ═══════════════════════════════════════════════════════════════
// Resource Manager — Phase 51
// Unified asset pipeline with lifecycle management
// ═══════════════════════════════════════════════════════════════

using System.Collections.Concurrent;

namespace Engine.Core;

// ─────────────────────────────────────────────────
// Resource Types
// ─────────────────────────────────────────────────

public enum ResourceCategory
{
    Texture,
    Mesh,
    Shader,
    AudioClip,
    Material,
    Prefab,
    Other,
}

public class ResourceHandle
{
    public string Path { get; }
    public ResourceCategory Category { get; }
    public object? Resource { get; set; }
    public int RefCount { get; set; } = 0;
    public long SizeBytes { get; set; } = 0;
    public DateTime LoadedAt { get; set; } = DateTime.UtcNow;
    public bool IsLoaded => Resource != null;

    public ResourceHandle(string path, ResourceCategory category)
    {
        Path = path;
        Category = category;
    }
}

// ─────────────────────────────────────────────────
// Resource Manager
// ─────────────────────────────────────────────────

public class ResourceManager : IDisposable
{
    private readonly ConcurrentDictionary<string, ResourceHandle> _resources = new();
    private readonly Dictionary<ResourceCategory, long> _memoryBudgets = new();
    private readonly Dictionary<ResourceCategory, long> _memoryUsage = new();
    private readonly Dictionary<Type, Func<string, object?>> _loaders = new();
    private readonly List<string> _leakedResources = new();

    public static ResourceManager Instance { get; } = new();

    public ResourceManager()
    {
        foreach (ResourceCategory cat in Enum.GetValues<ResourceCategory>())
        {
            _memoryUsage[cat] = 0;
            _memoryBudgets[cat] = 512 * 1024 * 1024; // 512 MB default per category
        }
        Console.WriteLine("[RESOURCE] Resource manager initialized");
    }

    // ─── Loader Registration ───

    /// <summary>Register a loader function for a resource type.</summary>
    public void RegisterLoader<T>(Func<string, T?> loader) where T : class
    {
        _loaders[typeof(T)] = path => loader(path);
    }

    // ─── Load / Acquire / Release ───

    /// <summary>Load a resource. Returns cached version if already loaded.</summary>
    public T? Load<T>(string path, ResourceCategory category = ResourceCategory.Other) where T : class
    {
        var key = $"{typeof(T).Name}:{path}";

        if (_resources.TryGetValue(key, out var handle) && handle.IsLoaded)
        {
            handle.RefCount++;
            return handle.Resource as T;
        }

        // Try to load
        T? resource = null;
        if (_loaders.TryGetValue(typeof(T), out var loader))
        {
            try
            {
                resource = loader(path) as T;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[RESOURCE] Failed to load {typeof(T).Name} from '{path}': {ex.Message}");
                return null;
            }
        }
        else
        {
            Console.WriteLine($"[RESOURCE] No loader registered for {typeof(T).Name}");
            return null;
        }

        if (resource != null)
        {
            handle = new ResourceHandle(path, category)
            {
                Resource = resource,
                RefCount = 1,
            };
            _resources[key] = handle;
        }

        return resource;
    }

    /// <summary>Acquire an additional reference to a loaded resource.</summary>
    public T? Acquire<T>(string path) where T : class
    {
        var key = $"{typeof(T).Name}:{path}";
        if (_resources.TryGetValue(key, out var handle) && handle.IsLoaded)
        {
            handle.RefCount++;
            return handle.Resource as T;
        }
        return null;
    }

    /// <summary>Release a reference. Resource is disposed when ref count reaches 0.</summary>
    public void Release<T>(string path) where T : class
    {
        var key = $"{typeof(T).Name}:{path}";
        if (_resources.TryGetValue(key, out var handle))
        {
            handle.RefCount--;
            if (handle.RefCount <= 0)
            {
                DisposeResource(handle);
                _resources.TryRemove(key, out _);
            }
        }
    }

    // ─── Async Loading ───

    /// <summary>Load a resource asynchronously.</summary>
    public Task<T?> LoadAsync<T>(string path, ResourceCategory category = ResourceCategory.Other) where T : class
    {
        return Task.Run(() => Load<T>(path, category));
    }

    /// <summary>Preload multiple resources in parallel.</summary>
    public async Task PreloadAsync<T>(IEnumerable<string> paths, ResourceCategory category = ResourceCategory.Other) where T : class
    {
        var tasks = paths.Select(p => LoadAsync<T>(p, category));
        await Task.WhenAll(tasks);
    }

    // ─── Cache Management ───

    /// <summary>Check if a resource is loaded.</summary>
    public bool IsLoaded<T>(string path) where T : class
    {
        var key = $"{typeof(T).Name}:{path}";
        return _resources.TryGetValue(key, out var handle) && handle.IsLoaded;
    }

    /// <summary>Unload unused resources (ref count <= 0).</summary>
    public int UnloadUnused()
    {
        int count = 0;
        var toRemove = _resources.Where(kv => kv.Value.RefCount <= 0).ToList();
        foreach (var kv in toRemove)
        {
            DisposeResource(kv.Value);
            _resources.TryRemove(kv.Key, out _);
            count++;
        }
        if (count > 0)
            Console.WriteLine($"[RESOURCE] Unloaded {count} unused resources");
        return count;
    }

    /// <summary>Unload all resources in a category.</summary>
    public void UnloadCategory(ResourceCategory category)
    {
        var toRemove = _resources.Where(kv => kv.Value.Category == category).ToList();
        foreach (var kv in toRemove)
        {
            DisposeResource(kv.Value);
            _resources.TryRemove(kv.Key, out _);
        }
        Console.WriteLine($"[RESOURCE] Unloaded all {category} resources ({toRemove.Count})");
    }

    // ─── Memory Budget ───

    public void SetBudget(ResourceCategory category, long bytes)
    {
        _memoryBudgets[category] = bytes;
    }

    public long GetUsage(ResourceCategory category) =>
        _memoryUsage.GetValueOrDefault(category, 0);

    public bool IsOverBudget(ResourceCategory category) =>
        GetUsage(category) > _memoryBudgets.GetValueOrDefault(category, long.MaxValue);

    // ─── Statistics ───

    public int TotalLoaded => _resources.Count(kv => kv.Value.IsLoaded);
    public int TotalCached => _resources.Count;
    public long TotalMemory => _memoryUsage.Values.Sum();

    public Dictionary<ResourceCategory, (int count, long bytes)> GetStatsByCategory()
    {
        var stats = new Dictionary<ResourceCategory, (int, long)>();
        foreach (ResourceCategory cat in Enum.GetValues<ResourceCategory>())
        {
            var items = _resources.Where(kv => kv.Value.Category == cat).ToList();
            stats[cat] = (items.Count, items.Sum(kv => kv.Value.SizeBytes));
        }
        return stats;
    }

    // ─── Disposal ───

    private void DisposeResource(ResourceHandle handle)
    {
        if (handle.Resource is IDisposable disposable)
            disposable.Dispose();
        _memoryUsage[handle.Category] -= handle.SizeBytes;
        handle.Resource = null;
    }

    /// <summary>Check for leaked resources (still loaded at shutdown).</summary>
    public void CheckLeaks()
    {
        _leakedResources.Clear();
        foreach (var kv in _resources)
        {
            if (kv.Value.IsLoaded && kv.Value.RefCount > 0)
            {
                _leakedResources.Add($"  LEAK: {kv.Key} (refs={kv.Value.RefCount}, {kv.Value.SizeBytes / 1024}KB)");
            }
        }

        if (_leakedResources.Count > 0)
        {
            Console.WriteLine($"[RESOURCE] ⚠️ {_leakedResources.Count} resource leaks detected:");
            foreach (var leak in _leakedResources)
                Console.WriteLine(leak);
        }
    }

    public void Dispose()
    {
        CheckLeaks();
        foreach (var kv in _resources)
            DisposeResource(kv.Value);
        _resources.Clear();
    }
}
