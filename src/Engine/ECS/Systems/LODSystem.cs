using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Level-of-Detail system. Each frame, evaluates entity distance to camera
/// and swaps the active model path in ModelComponent based on LODComponent thresholds.
/// Extended with screen-space LOD, billboard impostors, chunk streaming, and statistics.
/// </summary>
public class LODSystem
{
    private readonly World _world;

    // Statistics
    public int TransitionsThisFrame { get; private set; }
    public int[] LevelDistribution { get; } = new int[8]; // Up to 8 LOD levels
    public int TotalLODEntities { get; private set; }
    public int BillboardCount { get; private set; }

    // Chunk streaming
    private readonly Dictionary<(int, int), bool> _loadedChunks = new();
    private float _chunkSize = 100f;
    private int _loadRadius = 3;

    // Update throttling
    private float _updateTimer = 0f;
    private float _updateInterval = 0.1f; // 10Hz

    // Screen-space LOD parameters
    public float ScreenHeightPixels { get; set; } = 1080f;
    public float FieldOfViewRadians { get; set; } = MathF.PI / 3f; // 60 degrees

    public LODSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt, Vector3 cameraPosition)
    {
        _updateTimer += dt;
        if (_updateTimer < _updateInterval) return;
        _updateTimer = 0f;

        TransitionsThisFrame = 0;
        TotalLODEntities = 0;
        BillboardCount = 0;
        Array.Clear(LevelDistribution, 0, LevelDistribution.Length);

        var query = new QueryDescription().WithAll<Transform, LODComponent, ModelComponent>();

        _world.Query(in query, (ref Transform transform, ref LODComponent lod, ref ModelComponent model) =>
        {
            if (lod.Levels == null || lod.Levels.Length == 0) return;

            TotalLODEntities++;
            float dist = Vector3.Distance(transform.Position, cameraPosition);

            // Screen-space LOD: compute projected size
            float worldSize = lod.BoundingRadius > 0 ? lod.BoundingRadius : 1f;
            float projectedSize = ComputeScreenSpaceSize(worldSize, dist);

            int newLevel = lod.ActiveLevel;

            // Find the appropriate LOD level (prefer screen-space if bounding radius set)
            if (lod.BoundingRadius > 0)
            {
                // Screen-space metric: higher projected size = more detail
                for (int i = 0; i < lod.Levels.Length; i++)
                {
                    float threshold = lod.Levels[i].ScreenSizeThreshold;
                    if (threshold <= 0) threshold = lod.Levels[i].MaxDistance > 0 ? 100f / lod.Levels[i].MaxDistance : 0;

                    if (projectedSize > threshold)
                    {
                        newLevel = i;
                        break;
                    }
                }
            }
            else
            {
                // Distance-based fallback
                for (int i = 0; i < lod.Levels.Length; i++)
                {
                    if (dist < lod.Levels[i].MaxDistance)
                    {
                        newLevel = i;
                        break;
                    }
                }
            }

            // Apply hysteresis to prevent flickering at boundaries
            if (newLevel != lod.ActiveLevel)
            {
                float threshold = lod.Levels[lod.ActiveLevel].MaxDistance;
                float margin = lod.HysteresisMargin;

                // Only switch if we've moved past the margin
                bool shouldSwitch = newLevel < lod.ActiveLevel
                    ? dist < threshold - margin   // Moving closer (upgrade)
                    : dist > threshold + margin;   // Moving farther (downgrade)

                if (shouldSwitch)
                {
                    lod.ActiveLevel = newLevel;
                    model.ModelPath = lod.Levels[newLevel].ModelPath;
                    TransitionsThisFrame++;
                }
            }

            // Track billboard impostors
            if (lod.ActiveLevel >= lod.Levels.Length - 1 && lod.Levels[^1].IsBillboard)
                BillboardCount++;

            // Track level distribution
            if (lod.ActiveLevel < LevelDistribution.Length)
                LevelDistribution[lod.ActiveLevel]++;
        });
    }

    // ─── Screen-Space LOD ───

    /// <summary>Compute screen-space projected size in pixels.</summary>
    private float ComputeScreenSpaceSize(float worldSize, float distance)
    {
        if (distance <= 0.01f) return ScreenHeightPixels;
        float projectedHeight = worldSize / (2f * distance * MathF.Tan(FieldOfViewRadians * 0.5f));
        return projectedHeight * ScreenHeightPixels;
    }

    // ─── Chunk Streaming ───

    /// <summary>Configure chunk streaming parameters.</summary>
    public void ConfigureStreaming(float chunkSize, int loadRadius)
    {
        _chunkSize = chunkSize;
        _loadRadius = loadRadius;
    }

    /// <summary>Update chunk loading based on camera position.</summary>
    public void UpdateChunkStreaming(Vector3 cameraPosition,
        Action<int, int>? onLoadChunk = null,
        Action<int, int>? onUnloadChunk = null)
    {
        int camChunkX = (int)MathF.Floor(cameraPosition.X / _chunkSize);
        int camChunkZ = (int)MathF.Floor(cameraPosition.Z / _chunkSize);

        // Track which chunks should be loaded
        var neededChunks = new HashSet<(int, int)>();
        for (int x = camChunkX - _loadRadius; x <= camChunkX + _loadRadius; x++)
        {
            for (int z = camChunkZ - _loadRadius; z <= camChunkZ + _loadRadius; z++)
            {
                neededChunks.Add((x, z));

                if (!_loadedChunks.ContainsKey((x, z)))
                {
                    _loadedChunks[(x, z)] = true;
                    onLoadChunk?.Invoke(x, z);
                }
            }
        }

        // Unload distant chunks
        var toUnload = _loadedChunks.Keys
            .Where(k => !neededChunks.Contains(k))
            .ToList();

        foreach (var chunk in toUnload)
        {
            _loadedChunks.Remove(chunk);
            onUnloadChunk?.Invoke(chunk.Item1, chunk.Item2);
        }
    }

    /// <summary>Check if a chunk is loaded.</summary>
    public bool IsChunkLoaded(int x, int z) => _loadedChunks.ContainsKey((x, z));

    /// <summary>Get chunk coordinates for a world position.</summary>
    public (int x, int z) WorldToChunk(Vector3 worldPos) =>
        ((int)MathF.Floor(worldPos.X / _chunkSize), (int)MathF.Floor(worldPos.Z / _chunkSize));
}

