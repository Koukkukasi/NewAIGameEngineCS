using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// Destructible terrain system. Creates craters from explosions by modifying
/// the heightmap, generating rubble entities, and updating the navigation grid.
/// </summary>
public class DestructibleTerrain
{
    private readonly float[,] _heightmap;
    private readonly float _tileSize;
    private readonly float _origin;
    private readonly List<Crater> _craters = new();
    
    /// <summary>Scorch texture radius multiplier relative to crater radius.</summary>
    public float ScorchRadiusMultiplier { get; set; } = 1.5f;
    
    /// <summary>Number of rubble pieces to spawn per crater.</summary>
    public int RubblePerCrater { get; set; } = 5;
    
    public IReadOnlyList<Crater> Craters => _craters;
    
    public DestructibleTerrain(float[,] heightmap, float tileSize, float origin)
    {
        _heightmap = heightmap;
        _tileSize = tileSize;
        _origin = origin;
    }
    
    /// <summary>
    /// Create a crater at the given world position from an explosion.
    /// Modifies the heightmap, creates scorch data, and returns rubble positions.
    /// </summary>
    public CraterResult CreateCrater(Vector3 worldPos, float radius, float depth)
    {
        int w = _heightmap.GetLength(0);
        int h = _heightmap.GetLength(1);
        
        int cx = (int)((worldPos.X - _origin) / _tileSize);
        int cz = (int)((worldPos.Z - _origin) / _tileSize);
        int cellRadius = (int)(radius / _tileSize) + 1;
        
        float originalHeight = 0;
        if (cx >= 0 && cx < w && cz >= 0 && cz < h)
            originalHeight = _heightmap[cx, cz];
        
        var result = new CraterResult();
        float totalDisplaced = 0;
        
        // Deform heightmap — crater bowl shape
        for (int z = cz - cellRadius; z <= cz + cellRadius; z++)
        {
            for (int x = cx - cellRadius; x <= cx + cellRadius; x++)
            {
                if (x < 0 || x >= w || z < 0 || z >= h) continue;
                
                float dx = (x - cx) * _tileSize;
                float dz = (z - cz) * _tileSize;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                
                if (dist > radius) continue;
                
                // Smooth crater profile: parabolic bowl
                float t = dist / radius;
                float craterDepth = depth * (1f - t * t);
                
                float oldH = _heightmap[x, z];
                _heightmap[x, z] -= craterDepth;
                totalDisplaced += (oldH - _heightmap[x, z]);
            }
        }
        
        // Create raised crater rim (displaced earth)
        float rimRadius = radius * 1.3f;
        int rimCells = (int)(rimRadius / _tileSize) + 1;
        float rimHeight = totalDisplaced / (2f * MathF.PI * rimRadius / _tileSize) * 0.3f;
        
        for (int z = cz - rimCells; z <= cz + rimCells; z++)
        {
            for (int x = cx - rimCells; x <= cx + rimCells; x++)
            {
                if (x < 0 || x >= w || z < 0 || z >= h) continue;
                
                float dx = (x - cx) * _tileSize;
                float dz = (z - cz) * _tileSize;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                
                if (dist < radius || dist > rimRadius) continue;
                
                float t = (dist - radius) / (rimRadius - radius);
                float rim = rimHeight * MathF.Sin(t * MathF.PI);
                _heightmap[x, z] += rim;
            }
        }
        
        // Generate rubble positions around crater rim
        var rng = new Random(_craters.Count * 7 + 1);
        for (int i = 0; i < RubblePerCrater; i++)
        {
            float angle = (float)rng.NextDouble() * MathF.PI * 2;
            float r = radius * (0.8f + (float)rng.NextDouble() * 0.6f);
            float rx = worldPos.X + MathF.Cos(angle) * r;
            float rz = worldPos.Z + MathF.Sin(angle) * r;
            int hx = Math.Clamp((int)((rx - _origin) / _tileSize), 0, w - 1);
            int hz = Math.Clamp((int)((rz - _origin) / _tileSize), 0, h - 1);
            
            result.RubblePositions.Add(new Vector3(rx, _heightmap[hx, hz], rz));
            result.RubbleScales.Add(0.3f + (float)rng.NextDouble() * 0.7f);
        }
        
        var crater = new Crater
        {
            Position = worldPos,
            Radius = radius,
            Depth = depth,
            ScorchRadius = radius * ScorchRadiusMultiplier,
            OriginalHeight = originalHeight,
            Time = 0
        };
        _craters.Add(crater);
        result.Crater = crater;
        
        Console.WriteLine($"[DestructibleTerrain] Crater at ({worldPos.X:F0},{worldPos.Z:F0}), r={radius:F1}, d={depth:F1}");
        return result;
    }
    
    /// <summary>
    /// Check if a world position is inside any crater.
    /// </summary>
    public bool IsInCrater(Vector3 pos, out Crater crater)
    {
        foreach (var c in _craters)
        {
            float dist = Vector2.Distance(
                new Vector2(pos.X, pos.Z),
                new Vector2(c.Position.X, c.Position.Z));
            if (dist < c.Radius)
            {
                crater = c;
                return true;
            }
        }
        crater = default;
        return false;
    }
    
    /// <summary>
    /// Get height at world position from the modified heightmap.
    /// </summary>
    public float GetHeight(float worldX, float worldZ)
    {
        int w = _heightmap.GetLength(0);
        int h = _heightmap.GetLength(1);
        int x = Math.Clamp((int)((worldX - _origin) / _tileSize), 0, w - 1);
        int z = Math.Clamp((int)((worldZ - _origin) / _tileSize), 0, h - 1);
        return _heightmap[x, z];
    }
    
    /// <summary>
    /// Get all craters for rendering scorch marks.
    /// </summary>
    public IReadOnlyList<Crater> GetScorchData() => _craters;
}

// ═══════════════════════════════════════════════════
// DATA
// ═══════════════════════════════════════════════════

public struct Crater
{
    public Vector3 Position;
    public float Radius;
    public float Depth;
    public float ScorchRadius;
    public float OriginalHeight;
    public float Time;
}

public class CraterResult
{
    public Crater Crater;
    public List<Vector3> RubblePositions = new();
    public List<float> RubbleScales = new();
}
