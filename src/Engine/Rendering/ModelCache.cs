using System.Collections.Concurrent;

namespace Engine.Rendering;

public static class ModelCache
{
    private static ConcurrentDictionary<string, float[]> _cache = new();

    public static void AddVertexData(string id, float[] data) => _cache[id] = data;

    public static float[]? GetVertexData(string id) => _cache.TryGetValue(id, out var data) ? data : null;

    public static void RemoveVertexData(string id) => _cache.TryRemove(id, out _);
}
