// ═══════════════════════════════════════════════════════════════
// Terrain System — Phase 59
// Runtime terrain rendering with heightmap chunks, LOD,
// multi-texture blending, and foliage instancing.
// ═══════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Numerics;
using Engine.Services;

namespace Engine.WorldGen;

// ─────────────────────────────────────────────────
// Terrain Chunk
// ─────────────────────────────────────────────────

public class TerrainChunk
{
    public int ChunkX { get; set; }
    public int ChunkZ { get; set; }
    public int Resolution { get; set; }         // Vertices per edge
    public float[,] Heights { get; set; } = null!;
    public Vector4[,] SplatWeights { get; set; } = null!; // RGBA = grass/dirt/rock/sand blend
    public bool IsDirty { get; set; } = true;
    public int LODLevel { get; set; }
    public float DistanceToCamera { get; set; }

    /// <summary>World-space bounding box min corner.</summary>
    public Vector3 WorldMin { get; set; }
    /// <summary>World-space bounding box max corner.</summary>
    public Vector3 WorldMax { get; set; }
}

// ─────────────────────────────────────────────────
// Terrain System
// ─────────────────────────────────────────────────

public class TerrainSystem
{
    private GeneratedMap? _map;
    private readonly Dictionary<(int, int), TerrainChunk> _chunks = new();
    private int _chunkSize = 32;        // Tiles per chunk edge
    private int _chunkRes = 33;         // Vertices per chunk edge (chunkSize + 1)
    private float _tileSize = 4f;

    // LOD thresholds (distance → LOD level)
    private readonly float[] _lodDistances = { 200f, 400f, 800f, 1600f };

    // ─── Statistics ───
    public int ActiveChunks => _chunks.Count;
    public int VisibleChunks { get; private set; }
    public int TotalTriangles { get; private set; }

    // ─── Initialization ───

    /// <summary>Initialize terrain from a generated map.</summary>
    public void Initialize(GeneratedMap map)
    {
        _map = map;
        _tileSize = map.Settings.TileSize;
        _chunks.Clear();

        int chunksX = (map.Settings.Width + _chunkSize - 1) / _chunkSize;
        int chunksZ = (map.Settings.Height + _chunkSize - 1) / _chunkSize;

        Console.WriteLine($"[TERRAIN] Initializing {chunksX}x{chunksZ} chunks ({chunksX * chunksZ} total)");

        for (int cx = 0; cx < chunksX; cx++)
        {
            for (int cz = 0; cz < chunksZ; cz++)
            {
                var chunk = CreateChunk(cx, cz, map);
                _chunks[(cx, cz)] = chunk;
            }
        }

        Console.WriteLine($"[TERRAIN] {_chunks.Count} chunks created");
    }

    /// <summary>Create a single terrain chunk from map data.</summary>
    private TerrainChunk CreateChunk(int cx, int cz, GeneratedMap map)
    {
        int startX = cx * _chunkSize;
        int startZ = cz * _chunkSize;
        int endX = Math.Min(startX + _chunkSize, map.Settings.Width - 1);
        int endZ = Math.Min(startZ + _chunkSize, map.Settings.Height - 1);
        int resX = endX - startX + 1;
        int resZ = endZ - startZ + 1;

        var heights = new float[resX, resZ];
        var splat = new Vector4[resX, resZ];

        float minH = float.MaxValue, maxH = float.MinValue;

        for (int x = 0; x < resX; x++)
        {
            for (int z = 0; z < resZ; z++)
            {
                int mx = startX + x, mz = startZ + z;
                if (mx < map.Settings.Width && mz < map.Settings.Height)
                {
                    heights[x, z] = map.HeightMap[mx, mz];
                    minH = MathF.Min(minH, heights[x, z]);
                    maxH = MathF.Max(maxH, heights[x, z]);

                    // Compute splat weights from biome + tile type
                    splat[x, z] = ComputeSplatWeights(map, mx, mz);
                }
            }
        }

        return new TerrainChunk
        {
            ChunkX = cx,
            ChunkZ = cz,
            Resolution = resX,
            Heights = heights,
            SplatWeights = splat,
            WorldMin = new Vector3(startX * _tileSize, minH, startZ * _tileSize),
            WorldMax = new Vector3(endX * _tileSize, maxH, endZ * _tileSize),
        };
    }

    /// <summary>Compute texture blend weights for a terrain point.</summary>
    private static Vector4 ComputeSplatWeights(GeneratedMap map, int x, int z)
    {
        // Channel mapping: R=grass, G=dirt, B=rock, A=sand
        float grass = 0, dirt = 0, rock = 0, sand = 0;
        var tile = map.TileMap[x, z];
        var biome = map.BiomeMap[x, z];
        float h = map.HeightMap[x, z] / map.Settings.HeightScale;

        switch (tile)
        {
            case TerrainTile.Grass: grass = 1f; break;
            case TerrainTile.Dirt: dirt = 0.7f; grass = 0.3f; break;
            case TerrainTile.Road: dirt = 0.9f; rock = 0.1f; break;
            case TerrainTile.Rock: rock = 0.8f; dirt = 0.2f; break;
            case TerrainTile.Sand: sand = 0.9f; dirt = 0.1f; break;
            case TerrainTile.Mud: dirt = 0.6f; grass = 0.2f; sand = 0.2f; break;
            case TerrainTile.Forest: grass = 0.7f; dirt = 0.3f; break;
            case TerrainTile.Water: sand = 0.5f; dirt = 0.5f; break;
        }

        // Height-based blending — rocky at high altitudes
        if (h > 0.7f)
        {
            float rockBlend = (h - 0.7f) / 0.3f;
            rock = MathF.Min(1f, rock + rockBlend * 0.6f);
            grass *= (1f - rockBlend * 0.5f);
        }

        // Slope-based blending — steep = rocky
        if (x > 0 && x < map.Settings.Width - 1 && z > 0 && z < map.Settings.Height - 1)
        {
            float slope = MathF.Abs(map.HeightMap[x + 1, z] - map.HeightMap[x - 1, z]) +
                          MathF.Abs(map.HeightMap[x, z + 1] - map.HeightMap[x, z - 1]);
            if (slope > 3f)
            {
                float slopeBlend = MathF.Min(1f, (slope - 3f) / 5f);
                rock = MathF.Min(1f, rock + slopeBlend * 0.5f);
                grass *= (1f - slopeBlend * 0.4f);
            }
        }

        // Normalize
        float total = grass + dirt + rock + sand;
        if (total > 0.001f)
            return new Vector4(grass / total, dirt / total, rock / total, sand / total);
        return new Vector4(1, 0, 0, 0);
    }

    // ─── Runtime Updates ───

    /// <summary>Update LOD levels based on camera position.</summary>
    public void Update(Vector3 cameraPosition)
    {
        VisibleChunks = 0;
        TotalTriangles = 0;

        foreach (var chunk in _chunks.Values)
        {
            // Distance from camera to chunk center
            var chunkCenter = (chunk.WorldMin + chunk.WorldMax) * 0.5f;
            chunk.DistanceToCamera = Vector3.Distance(cameraPosition, chunkCenter);

            // Determine LOD
            int newLOD = 0;
            for (int i = 0; i < _lodDistances.Length; i++)
            {
                if (chunk.DistanceToCamera > _lodDistances[i])
                    newLOD = i + 1;
            }

            if (newLOD != chunk.LODLevel)
            {
                chunk.LODLevel = newLOD;
                chunk.IsDirty = true;
            }

            VisibleChunks++;
            int lodStep = 1 << chunk.LODLevel;
            int vertsPerEdge = (chunk.Resolution + lodStep - 1) / lodStep;
            TotalTriangles += (vertsPerEdge - 1) * (vertsPerEdge - 1) * 2;
        }
    }

    // ─── Height Queries ───

    /// <summary>Get terrain height at a world position.</summary>
    public float GetHeightAt(float worldX, float worldZ)
    {
        if (_map == null) return 0f;
        return _map.GetHeightAt(worldX, worldZ);
    }

    /// <summary>Get terrain normal at a world position.</summary>
    public Vector3 GetNormalAt(float worldX, float worldZ)
    {
        if (_map == null) return Vector3.UnitY;
        float e = _tileSize * 0.5f;
        float hL = GetHeightAt(worldX - e, worldZ);
        float hR = GetHeightAt(worldX + e, worldZ);
        float hD = GetHeightAt(worldX, worldZ - e);
        float hU = GetHeightAt(worldX, worldZ + e);
        return Vector3.Normalize(new Vector3(hL - hR, 2f * e, hD - hU));
    }

    /// <summary>Get splat weights at a world position.</summary>
    public Vector4 GetSplatAt(float worldX, float worldZ)
    {
        if (_map == null) return new Vector4(1, 0, 0, 0);
        int gx = Math.Clamp((int)(worldX / _tileSize), 0, _map.Settings.Width - 1);
        int gz = Math.Clamp((int)(worldZ / _tileSize), 0, _map.Settings.Height - 1);
        return ComputeSplatWeights(_map, gx, gz);
    }

    /// <summary>Project an entity onto the terrain surface.</summary>
    public Vector3 ProjectOnTerrain(Vector3 worldPos)
    {
        float h = GetHeightAt(worldPos.X, worldPos.Z);
        return new Vector3(worldPos.X, h, worldPos.Z);
    }

    /// <summary>Check if a world position is underwater.</summary>
    public bool IsUnderwater(float worldX, float worldZ)
    {
        if (_map == null) return false;
        return GetHeightAt(worldX, worldZ) < _map.Settings.WaterLevel;
    }

    /// <summary>Get the biome at a world position.</summary>
    public BiomeType GetBiomeAt(float worldX, float worldZ)
    {
        if (_map == null) return BiomeType.Grassland;
        int gx = Math.Clamp((int)(worldX / _tileSize), 0, _map.Settings.Width - 1);
        int gz = Math.Clamp((int)(worldZ / _tileSize), 0, _map.Settings.Height - 1);
        return _map.BiomeMap[gx, gz];
    }

    /// <summary>Get all chunks visible to a camera frustum (simplified).</summary>
    public IEnumerable<TerrainChunk> GetVisibleChunks(Vector3 cameraPos, float viewDistance)
    {
        foreach (var chunk in _chunks.Values)
        {
            if (chunk.DistanceToCamera <= viewDistance)
                yield return chunk;
        }
    }

    /// <summary>Get all dirty chunks that need mesh rebuilding.</summary>
    public IEnumerable<TerrainChunk> GetDirtyChunks()
    {
        foreach (var chunk in _chunks.Values)
        {
            if (chunk.IsDirty)
                yield return chunk;
        }
    }

    /// <summary>Mark a chunk as clean after mesh rebuild.</summary>
    public void MarkClean(TerrainChunk chunk) => chunk.IsDirty = false;

    // ─── Terrain Modification ───

    /// <summary>Raise/lower terrain at a world position (for editor sculpting).</summary>
    public void ModifyHeight(float worldX, float worldZ, float radius, float strength)
    {
        if (_map == null) return;
        int centerX = (int)(worldX / _tileSize);
        int centerZ = (int)(worldZ / _tileSize);
        int r = (int)(radius / _tileSize) + 1;

        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int gx = centerX + dx, gz = centerZ + dz;
                if (gx < 0 || gx >= _map.Settings.Width || gz < 0 || gz >= _map.Settings.Height) continue;

                float dist = MathF.Sqrt(dx * dx + dz * dz) * _tileSize;
                if (dist > radius) continue;

                float falloff = 1f - (dist / radius);
                falloff = falloff * falloff; // Smooth falloff
                _map.HeightMap[gx, gz] += strength * falloff;

                // Mark affected chunks dirty
                int cx = gx / _chunkSize, cz2 = gz / _chunkSize;
                if (_chunks.TryGetValue((cx, cz2), out var chunk))
                {
                    chunk.IsDirty = true;
                    // Update height in chunk
                    int lx = gx - cx * _chunkSize, lz = gz - cz2 * _chunkSize;
                    if (lx >= 0 && lx < chunk.Heights.GetLength(0) &&
                        lz >= 0 && lz < chunk.Heights.GetLength(1))
                    {
                        chunk.Heights[lx, lz] = _map.HeightMap[gx, gz];
                    }
                }
            }
        }
    }

    /// <summary>Flatten terrain at a world position to a target height.</summary>
    public void FlattenHeight(float worldX, float worldZ, float radius, float targetHeight, float blend = 0.5f)
    {
        if (_map == null) return;
        int centerX = (int)(worldX / _tileSize);
        int centerZ = (int)(worldZ / _tileSize);
        int r = (int)(radius / _tileSize) + 1;

        for (int dx = -r; dx <= r; dx++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                int gx = centerX + dx, gz = centerZ + dz;
                if (gx < 0 || gx >= _map.Settings.Width || gz < 0 || gz >= _map.Settings.Height) continue;

                float dist = MathF.Sqrt(dx * dx + dz * dz) * _tileSize;
                if (dist > radius) continue;

                float falloff = (1f - dist / radius);
                falloff = falloff * falloff;
                _map.HeightMap[gx, gz] = _map.HeightMap[gx, gz] * (1f - falloff * blend) +
                                          targetHeight * falloff * blend;

                int cx = gx / _chunkSize, cz2 = gz / _chunkSize;
                if (_chunks.TryGetValue((cx, cz2), out var chunk))
                {
                    chunk.IsDirty = true;
                    int lx = gx - cx * _chunkSize, lz = gz - cz2 * _chunkSize;
                    if (lx >= 0 && lx < chunk.Heights.GetLength(0) &&
                        lz >= 0 && lz < chunk.Heights.GetLength(1))
                        chunk.Heights[lx, lz] = _map.HeightMap[gx, gz];
                }
            }
        }
    }

    /// <summary>Smooth terrain at a world position.</summary>
    public void SmoothHeight(float worldX, float worldZ, float radius, float strength = 0.3f)
    {
        if (_map == null) return;
        int centerX = (int)(worldX / _tileSize);
        int centerZ = (int)(worldZ / _tileSize);
        int r = (int)(radius / _tileSize) + 1;

        // First pass: compute averaged heights
        var averaged = new Dictionary<(int, int), float>();
        for (int ddx = -r; ddx <= r; ddx++)
        {
            for (int ddz = -r; ddz <= r; ddz++)
            {
                int gx = centerX + ddx, gz = centerZ + ddz;
                if (gx < 1 || gx >= _map.Settings.Width - 1 || gz < 1 || gz >= _map.Settings.Height - 1) continue;

                float dist = MathF.Sqrt(ddx * ddx + ddz * ddz) * _tileSize;
                if (dist > radius) continue;

                float avg = (
                    _map.HeightMap[gx - 1, gz] + _map.HeightMap[gx + 1, gz] +
                    _map.HeightMap[gx, gz - 1] + _map.HeightMap[gx, gz + 1]
                ) * 0.25f;

                float falloff = (1f - dist / radius) * strength;
                averaged[(gx, gz)] = _map.HeightMap[gx, gz] * (1f - falloff) + avg * falloff;
            }
        }

        // Second pass: apply
        foreach (var ((gx, gz), h) in averaged)
        {
            _map.HeightMap[gx, gz] = h;
            int cx = gx / _chunkSize, cz2 = gz / _chunkSize;
            if (_chunks.TryGetValue((cx, cz2), out var chunk))
            {
                chunk.IsDirty = true;
                int lx = gx - cx * _chunkSize, lz = gz - cz2 * _chunkSize;
                if (lx >= 0 && lx < chunk.Heights.GetLength(0) &&
                    lz >= 0 && lz < chunk.Heights.GetLength(1))
                    chunk.Heights[lx, lz] = h;
            }
        }
    }
}
