using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// Terrain chunk streaming system. Splits large terrain into chunks that are
/// loaded/unloaded based on camera distance. Supports per-chunk LOD.
/// </summary>
public class TerrainChunkSystem
{
    private readonly Dictionary<(int, int), TerrainChunk> _chunks = new();
    private readonly float[,] _fullHeightmap;
    private readonly float _tileSize;
    private readonly float _origin;
    
    /// <summary>Size of each chunk in heightmap cells.</summary>
    public int ChunkSize { get; }
    
    /// <summary>Maximum distance from camera to load chunks.</summary>
    public float LoadDistance { get; set; } = 500f;
    
    /// <summary>Distance at which chunks are unloaded.</summary>
    public float UnloadDistance { get; set; } = 600f;
    
    /// <summary>LOD 0 distance (full detail).</summary>
    public float LOD0Distance { get; set; } = 100f;
    
    /// <summary>LOD 1 distance (half detail).</summary>
    public float LOD1Distance { get; set; } = 250f;
    
    // Stats
    public int LoadedChunks => _chunks.Count;
    public int ActiveChunks { get; private set; }
    public int TotalChunks { get; }
    
    public TerrainChunkSystem(float[,] heightmap, float tileSize, float origin, int chunkSize = 64)
    {
        _fullHeightmap = heightmap;
        _tileSize = tileSize;
        _origin = origin;
        ChunkSize = chunkSize;
        
        int mapW = heightmap.GetLength(0);
        int mapH = heightmap.GetLength(1);
        TotalChunks = ((mapW + chunkSize - 1) / chunkSize) * ((mapH + chunkSize - 1) / chunkSize);
        
        Console.WriteLine($"[TerrainChunks] Map {mapW}x{mapH}, chunk size {chunkSize}, total {TotalChunks} chunks");
    }
    
    /// <summary>
    /// Update chunk loading/unloading based on camera position.
    /// </summary>
    public void Update(Vector3 cameraPos)
    {
        int mapW = _fullHeightmap.GetLength(0);
        int mapH = _fullHeightmap.GetLength(1);
        
        // Determine which chunk the camera is in
        int camChunkX = (int)((cameraPos.X - _origin) / (_tileSize * ChunkSize));
        int camChunkZ = (int)((cameraPos.Z - _origin) / (_tileSize * ChunkSize));
        
        int chunkRadius = (int)(LoadDistance / (ChunkSize * _tileSize)) + 1;
        int chunksX = (mapW + ChunkSize - 1) / ChunkSize;
        int chunksZ = (mapH + ChunkSize - 1) / ChunkSize;
        
        ActiveChunks = 0;
        
        // Load chunks within range
        for (int cz = camChunkZ - chunkRadius; cz <= camChunkZ + chunkRadius; cz++)
        {
            for (int cx = camChunkX - chunkRadius; cx <= camChunkX + chunkRadius; cx++)
            {
                if (cx < 0 || cx >= chunksX || cz < 0 || cz >= chunksZ) continue;
                
                var key = (cx, cz);
                float chunkCenterX = (cx * ChunkSize + ChunkSize * 0.5f) * _tileSize + _origin;
                float chunkCenterZ = (cz * ChunkSize + ChunkSize * 0.5f) * _tileSize + _origin;
                float dist = Vector2.Distance(
                    new Vector2(cameraPos.X, cameraPos.Z),
                    new Vector2(chunkCenterX, chunkCenterZ));
                
                if (dist < LoadDistance)
                {
                    if (!_chunks.ContainsKey(key))
                    {
                        LoadChunk(cx, cz);
                    }
                    
                    // Update LOD
                    var chunk = _chunks[key];
                    int newLOD = dist < LOD0Distance ? 0 : dist < LOD1Distance ? 1 : 2;
                    if (chunk.LODLevel != newLOD)
                    {
                        chunk.LODLevel = newLOD;
                        chunk.MeshDirty = true;
                    }
                    chunk.IsActive = true;
                    ActiveChunks++;
                }
            }
        }
        
        // Unload distant chunks
        var toRemove = new List<(int, int)>();
        foreach (var (key, chunk) in _chunks)
        {
            float chunkCenterX = (key.Item1 * ChunkSize + ChunkSize * 0.5f) * _tileSize + _origin;
            float chunkCenterZ = (key.Item2 * ChunkSize + ChunkSize * 0.5f) * _tileSize + _origin;
            float dist = Vector2.Distance(
                new Vector2(cameraPos.X, cameraPos.Z),
                new Vector2(chunkCenterX, chunkCenterZ));
            
            if (dist > UnloadDistance)
            {
                toRemove.Add(key);
            }
            else
            {
                chunk.IsActive = dist < LoadDistance;
            }
        }
        
        foreach (var key in toRemove)
        {
            _chunks.Remove(key);
        }
    }
    
    /// <summary>
    /// Get all active chunks for rendering.
    /// </summary>
    public IEnumerable<TerrainChunk> GetActiveChunks()
    {
        foreach (var chunk in _chunks.Values)
        {
            if (chunk.IsActive) yield return chunk;
        }
    }
    
    /// <summary>
    /// Get the height at a world position, querying the appropriate chunk.
    /// </summary>
    public float GetHeight(float worldX, float worldZ)
    {
        int x = (int)((worldX - _origin) / _tileSize);
        int z = (int)((worldZ - _origin) / _tileSize);
        
        int mapW = _fullHeightmap.GetLength(0);
        int mapH = _fullHeightmap.GetLength(1);
        x = Math.Clamp(x, 0, mapW - 1);
        z = Math.Clamp(z, 0, mapH - 1);
        
        return _fullHeightmap[x, z];
    }
    
    private void LoadChunk(int chunkX, int chunkZ)
    {
        int mapW = _fullHeightmap.GetLength(0);
        int mapH = _fullHeightmap.GetLength(1);
        
        int startX = chunkX * ChunkSize;
        int startZ = chunkZ * ChunkSize;
        int endX = Math.Min(startX + ChunkSize + 1, mapW);
        int endZ = Math.Min(startZ + ChunkSize + 1, mapH);
        int w = endX - startX;
        int h = endZ - startZ;
        
        // Extract chunk heightmap
        var chunkHeights = new float[w, h];
        for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
                chunkHeights[x, z] = _fullHeightmap[startX + x, startZ + z];
        
        // Calculate bounding box
        float minH = float.MaxValue, maxH = float.MinValue;
        for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
            {
                minH = MathF.Min(minH, chunkHeights[x, z]);
                maxH = MathF.Max(maxH, chunkHeights[x, z]);
            }
        
        var chunk = new TerrainChunk
        {
            ChunkX = chunkX, ChunkZ = chunkZ,
            Heights = chunkHeights,
            WorldOriginX = startX * _tileSize + _origin,
            WorldOriginZ = startZ * _tileSize + _origin,
            WorldWidth = (w - 1) * _tileSize,
            WorldDepth = (h - 1) * _tileSize,
            MinHeight = minH, MaxHeight = maxH,
            TileSize = _tileSize,
            LODLevel = 0,
            IsActive = true,
            MeshDirty = true
        };
        
        _chunks[(chunkX, chunkZ)] = chunk;
    }
    
    /// <summary>
    /// Generate mesh vertices for a chunk at its current LOD level.
    /// LOD 0 = every vertex, LOD 1 = every 2nd, LOD 2 = every 4th.
    /// </summary>
    public static float[] GenerateChunkMesh(TerrainChunk chunk)
    {
        int step = 1 << chunk.LODLevel; // 1, 2, 4
        int w = chunk.Heights.GetLength(0);
        int h = chunk.Heights.GetLength(1);
        
        var verts = new List<float>();
        
        for (int z = 0; z < h - step; z += step)
        {
            for (int x = 0; x < w - step; x += step)
            {
                float x0 = chunk.WorldOriginX + x * chunk.TileSize;
                float z0 = chunk.WorldOriginZ + z * chunk.TileSize;
                float x1 = x0 + step * chunk.TileSize;
                float z1 = z0 + step * chunk.TileSize;
                
                float h00 = chunk.Heights[x, z];
                float h10 = chunk.Heights[Math.Min(x + step, w - 1), z];
                float h01 = chunk.Heights[x, Math.Min(z + step, h - 1)];
                float h11 = chunk.Heights[Math.Min(x + step, w - 1), Math.Min(z + step, h - 1)];
                
                // Triangle 1
                AddVertex(verts, x0, h00, z0); AddVertex(verts, x1, h10, z0); AddVertex(verts, x0, h01, z1);
                // Triangle 2
                AddVertex(verts, x1, h10, z0); AddVertex(verts, x1, h11, z1); AddVertex(verts, x0, h01, z1);
            }
        }
        
        chunk.VertexCount = verts.Count / 3;
        chunk.MeshDirty = false;
        return verts.ToArray();
    }
    
    private static void AddVertex(List<float> verts, float x, float y, float z)
    {
        verts.Add(x); verts.Add(y); verts.Add(z);
    }
}

/// <summary>A single terrain chunk.</summary>
public class TerrainChunk
{
    public int ChunkX, ChunkZ;
    public float[,] Heights = null!;
    public float WorldOriginX, WorldOriginZ;
    public float WorldWidth, WorldDepth;
    public float MinHeight, MaxHeight;
    public float TileSize;
    public int LODLevel;
    public bool IsActive;
    public bool MeshDirty;
    public int VertexCount;
    
    // GPU handles (set by renderer)
    public uint VAO, VBO;
    public bool GPUReady;
}
