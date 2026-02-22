using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// Spline-based road and river network generator.
/// Creates smooth paths across terrain with automatic terrain modification.
/// </summary>
public class RoadRiverNetwork
{
    private readonly List<SplinePath> _roads = new();
    private readonly List<SplinePath> _rivers = new();
    
    /// <summary>Road width in world units.</summary>
    public float RoadWidth { get; set; } = 4f;
    
    /// <summary>River width in world units.</summary>
    public float RiverWidth { get; set; } = 6f;
    
    /// <summary>How much terrain is flattened under roads (0-1).</summary>
    public float RoadFlattenStrength { get; set; } = 0.9f;
    
    /// <summary>How deep rivers carve into terrain.</summary>
    public float RiverCarveDepth { get; set; } = 2f;
    
    /// <summary>Water surface Y-level for rivers.</summary>
    public float WaterLevel { get; set; } = 0.5f;
    
    // ═══════════════════════════════════════════════════
    // PATH CREATION
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Add a road defined by control points. Catmull-Rom spline interpolation.
    /// </summary>
    public void AddRoad(Vector3[] controlPoints, RoadType type = RoadType.Dirt)
    {
        var path = new SplinePath
        {
            ControlPoints = controlPoints,
            Type = type,
            Width = type == RoadType.Highway ? RoadWidth * 2 : RoadWidth,
            IsRiver = false
        };
        path.BakedPoints = BakeSpline(controlPoints, 50);
        _roads.Add(path);
        Console.WriteLine($"[Roads] Added {type} road with {controlPoints.Length} control points, {path.BakedPoints.Length} baked");
    }
    
    /// <summary>
    /// Add a river defined by control points. Flows downhill, carves channel.
    /// </summary>
    public void AddRiver(Vector3[] controlPoints, float width = 6f)
    {
        var path = new SplinePath
        {
            ControlPoints = controlPoints,
            Width = width,
            IsRiver = true
        };
        path.BakedPoints = BakeSpline(controlPoints, 60);
        _rivers.Add(path);
        Console.WriteLine($"[Roads] Added river with {controlPoints.Length} control points");
    }
    
    /// <summary>
    /// Generate a random road network on the terrain.
    /// </summary>
    public void GenerateRoadNetwork(float[,] heightmap, float tileSize, float origin,
        int roadCount, int seed = 42)
    {
        var rng = new Random(seed);
        int size = heightmap.GetLength(0);
        float mapSize = size * tileSize;
        
        for (int r = 0; r < roadCount; r++)
        {
            // Create road across the map with some waypoints
            int segments = rng.Next(3, 6);
            var points = new Vector3[segments];
            
            // Start from one edge
            bool horizontal = rng.Next(2) == 0;
            for (int i = 0; i < segments; i++)
            {
                float t = (float)i / (segments - 1);
                float x, z;
                
                if (horizontal)
                {
                    x = t * mapSize + origin;
                    z = (0.2f + 0.6f * (float)rng.NextDouble()) * mapSize + origin;
                }
                else
                {
                    x = (0.2f + 0.6f * (float)rng.NextDouble()) * mapSize + origin;
                    z = t * mapSize + origin;
                }
                
                // Add some meander
                if (i > 0 && i < segments - 1)
                {
                    x += ((float)rng.NextDouble() - 0.5f) * mapSize * 0.15f;
                    z += ((float)rng.NextDouble() - 0.5f) * mapSize * 0.15f;
                }
                
                int hx = Math.Clamp((int)((x - origin) / tileSize), 0, size - 1);
                int hz = Math.Clamp((int)((z - origin) / tileSize), 0, size - 1);
                float y = heightmap[hx, hz];
                
                points[i] = new Vector3(x, y, z);
            }
            
            AddRoad(points, r == 0 ? RoadType.Paved : RoadType.Dirt);
        }
    }
    
    // ═══════════════════════════════════════════════════
    // TERRAIN MODIFICATION
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Apply road/river effects to the heightmap: flatten under roads, carve river channels.
    /// </summary>
    public void ApplyToTerrain(float[,] heightmap, float tileSize, float origin)
    {
        int w = heightmap.GetLength(0);
        int h = heightmap.GetLength(1);
        
        // Process roads: flatten terrain
        foreach (var road in _roads)
        {
            foreach (var point in road.BakedPoints)
            {
                int cx = (int)((point.X - origin) / tileSize);
                int cz = (int)((point.Z - origin) / tileSize);
                int radius = (int)(road.Width / tileSize) + 1;
                
                for (int z = cz - radius; z <= cz + radius; z++)
                {
                    for (int x = cx - radius; x <= cx + radius; x++)
                    {
                        if (x < 0 || x >= w || z < 0 || z >= h) continue;
                        
                        float dist = MathF.Sqrt(
                            MathF.Pow((x - cx) * tileSize, 2) +
                            MathF.Pow((z - cz) * tileSize, 2));
                        
                        if (dist < road.Width)
                        {
                            float blend = (1f - dist / road.Width) * RoadFlattenStrength;
                            heightmap[x, z] = heightmap[x, z] * (1f - blend) + point.Y * blend;
                        }
                    }
                }
            }
        }
        
        // Process rivers: carve channels
        foreach (var river in _rivers)
        {
            foreach (var point in river.BakedPoints)
            {
                int cx = (int)((point.X - origin) / tileSize);
                int cz = (int)((point.Z - origin) / tileSize);
                int radius = (int)(river.Width / tileSize) + 2;
                
                for (int z = cz - radius; z <= cz + radius; z++)
                {
                    for (int x = cx - radius; x <= cx + radius; x++)
                    {
                        if (x < 0 || x >= w || z < 0 || z >= h) continue;
                        
                        float dist = MathF.Sqrt(
                            MathF.Pow((x - cx) * tileSize, 2) +
                            MathF.Pow((z - cz) * tileSize, 2));
                        
                        if (dist < river.Width * 0.5f)
                        {
                            // River bed (flat bottom)
                            heightmap[x, z] = MathF.Min(heightmap[x, z],
                                point.Y - RiverCarveDepth);
                        }
                        else if (dist < river.Width)
                        {
                            // River banks (slope from terrain to bed)
                            float t = (dist - river.Width * 0.5f) / (river.Width * 0.5f);
                            float bankHeight = point.Y - RiverCarveDepth * (1f - t);
                            heightmap[x, z] = MathF.Min(heightmap[x, z], bankHeight);
                        }
                    }
                }
            }
        }
        
        Console.WriteLine($"[Roads] Applied {_roads.Count} roads and {_rivers.Count} rivers to terrain");
    }
    
    /// <summary>
    /// Get road/river segments for mesh generation. Returns centerline + width data.
    /// </summary>
    public List<RoadSegment> GetRoadMeshData()
    {
        var segments = new List<RoadSegment>();
        
        foreach (var road in _roads)
        {
            for (int i = 0; i < road.BakedPoints.Length - 1; i++)
            {
                var p0 = road.BakedPoints[i];
                var p1 = road.BakedPoints[i + 1];
                var dir = Vector3.Normalize(p1 - p0);
                var right = Vector3.Cross(dir, Vector3.UnitY);
                
                segments.Add(new RoadSegment
                {
                    Start = p0, End = p1,
                    Width = road.Width,
                    Right = right,
                    Type = road.Type,
                    IsRiver = false
                });
            }
        }
        
        foreach (var river in _rivers)
        {
            for (int i = 0; i < river.BakedPoints.Length - 1; i++)
            {
                var p0 = river.BakedPoints[i];
                var p1 = river.BakedPoints[i + 1];
                var dir = Vector3.Normalize(p1 - p0);
                var right = Vector3.Cross(dir, Vector3.UnitY);
                
                segments.Add(new RoadSegment
                {
                    Start = p0, End = p1,
                    Width = river.Width,
                    Right = right,
                    IsRiver = true
                });
            }
        }
        
        return segments;
    }
    
    /// <summary>
    /// Get bridge locations where roads cross rivers.
    /// </summary>
    public List<Vector3> FindBridgeLocations()
    {
        var bridges = new List<Vector3>();
        
        foreach (var road in _roads)
        {
            foreach (var river in _rivers)
            {
                for (int i = 0; i < road.BakedPoints.Length; i++)
                {
                    for (int j = 0; j < river.BakedPoints.Length; j++)
                    {
                        float dist = Vector3.Distance(road.BakedPoints[i], river.BakedPoints[j]);
                        if (dist < river.Width * 0.8f)
                        {
                            bridges.Add(road.BakedPoints[i]);
                            goto nextRoad; // One bridge per road-river pair
                        }
                    }
                }
                nextRoad:;
            }
        }
        
        Console.WriteLine($"[Roads] Found {bridges.Count} bridge locations");
        return bridges;
    }
    
    /// <summary>Get all road paths for exclusion zones.</summary>
    public List<Vector3> GetAllRoadPoints()
    {
        var points = new List<Vector3>();
        foreach (var road in _roads)
            points.AddRange(road.BakedPoints);
        return points;
    }
    
    // ═══════════════════════════════════════════════════
    // CATMULL-ROM SPLINE
    // ═══════════════════════════════════════════════════
    
    private static Vector3[] BakeSpline(Vector3[] controlPoints, int samplesPerSegment)
    {
        if (controlPoints.Length < 2) return controlPoints;
        
        var result = new List<Vector3>();
        
        for (int i = 0; i < controlPoints.Length - 1; i++)
        {
            var p0 = controlPoints[Math.Max(0, i - 1)];
            var p1 = controlPoints[i];
            var p2 = controlPoints[Math.Min(controlPoints.Length - 1, i + 1)];
            var p3 = controlPoints[Math.Min(controlPoints.Length - 1, i + 2)];
            
            for (int s = 0; s < samplesPerSegment; s++)
            {
                float t = (float)s / samplesPerSegment;
                result.Add(CatmullRom(p0, p1, p2, p3, t));
            }
        }
        
        result.Add(controlPoints[^1]);
        return result.ToArray();
    }
    
    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3
        );
    }
}

// ═══════════════════════════════════════════════════
// DATA STRUCTURES
// ═══════════════════════════════════════════════════

public class SplinePath
{
    public Vector3[] ControlPoints = Array.Empty<Vector3>();
    public Vector3[] BakedPoints = Array.Empty<Vector3>();
    public float Width;
    public RoadType Type;
    public bool IsRiver;
}

public struct RoadSegment
{
    public Vector3 Start, End, Right;
    public float Width;
    public RoadType Type;
    public bool IsRiver;
}

public enum RoadType { Dirt, Paved, Highway, Trail }
