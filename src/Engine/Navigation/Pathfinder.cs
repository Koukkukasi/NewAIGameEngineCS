using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Navigation;

/// <summary>
/// A* pathfinder on a grid-based navigation mesh derived from terrain heightmap.
/// Supports terrain cost (slope penalty), obstacle avoidance, and path smoothing.
/// </summary>
public class Pathfinder
{
    private readonly NavGrid _grid;
    
    public Pathfinder(NavGrid grid)
    {
        _grid = grid;
    }
    
    /// <summary>
    /// Find a path from start to goal in world coordinates.
    /// Returns list of waypoints (world positions), or empty if no path.
    /// </summary>
    public List<Vector3> FindPath(Vector3 start, Vector3 goal)
    {
        var startNode = _grid.WorldToGrid(start);
        var goalNode = _grid.WorldToGrid(goal);
        
        if (!_grid.IsWalkable(startNode.x, startNode.z) || !_grid.IsWalkable(goalNode.x, goalNode.z))
            return new List<Vector3>();
        
        var openSet = new PriorityQueue<(int x, int z), float>();
        var cameFrom = new Dictionary<(int, int), (int, int)>();
        var gScore = new Dictionary<(int, int), float>();
        var fScore = new Dictionary<(int, int), float>();
        
        gScore[startNode] = 0;
        fScore[startNode] = Heuristic(startNode, goalNode);
        openSet.Enqueue(startNode, fScore[startNode]);
        
        // 8-directional movement
        var neighbors = new (int dx, int dz, float cost)[]
        {
            (-1, 0, 1f), (1, 0, 1f), (0, -1, 1f), (0, 1, 1f),
            (-1, -1, 1.414f), (1, -1, 1.414f), (-1, 1, 1.414f), (1, 1, 1.414f)
        };
        
        int iterations = 0;
        int maxIterations = _grid.Width * _grid.Depth; // Safety limit
        
        while (openSet.Count > 0 && iterations < maxIterations)
        {
            iterations++;
            var current = openSet.Dequeue();
            
            if (current == goalNode)
            {
                // Reconstruct and smooth path
                var path = ReconstructPath(cameFrom, current);
                return SmoothPath(path);
            }
            
            foreach (var (dx, dz, baseCost) in neighbors)
            {
                int nx = current.x + dx;
                int nz = current.z + dz;
                
                if (!_grid.IsWalkable(nx, nz)) continue;
                
                // Cost includes base movement + slope penalty
                float terrainCost = _grid.GetCost(nx, nz);
                float tentativeG = gScore.GetValueOrDefault(current, float.MaxValue) + baseCost * terrainCost;
                
                var neighbor = (nx, nz);
                if (tentativeG < gScore.GetValueOrDefault(neighbor, float.MaxValue))
                {
                    cameFrom[neighbor] = current;
                    gScore[neighbor] = tentativeG;
                    fScore[neighbor] = tentativeG + Heuristic(neighbor, goalNode);
                    openSet.Enqueue(neighbor, fScore[neighbor]);
                }
            }
        }
        
        return new List<Vector3>(); // No path found
    }
    
    private float Heuristic((int x, int z) a, (int x, int z) b)
    {
        // Octile distance (better for 8-direction)
        int dx = Math.Abs(a.x - b.x);
        int dz = Math.Abs(a.z - b.z);
        return Math.Max(dx, dz) + 0.414f * Math.Min(dx, dz);
    }
    
    private List<Vector3> ReconstructPath(Dictionary<(int, int), (int, int)> cameFrom, (int x, int z) current)
    {
        var path = new List<Vector3>();
        while (cameFrom.ContainsKey(current))
        {
            path.Add(_grid.GridToWorld(current.x, current.z));
            current = cameFrom[current];
        }
        path.Add(_grid.GridToWorld(current.x, current.z));
        path.Reverse();
        return path;
    }
    
    /// <summary>
    /// Smooth path by removing unnecessary intermediate waypoints using line-of-sight checks.
    /// </summary>
    private List<Vector3> SmoothPath(List<Vector3> path)
    {
        if (path.Count <= 2) return path;
        
        var smoothed = new List<Vector3> { path[0] };
        int current = 0;
        
        while (current < path.Count - 1)
        {
            int farthest = current + 1;
            
            // Find farthest visible waypoint
            for (int i = path.Count - 1; i > current + 1; i--)
            {
                if (HasLineOfSight(path[current], path[i]))
                {
                    farthest = i;
                    break;
                }
            }
            
            smoothed.Add(path[farthest]);
            current = farthest;
        }
        
        return smoothed;
    }
    
    private bool HasLineOfSight(Vector3 a, Vector3 b)
    {
        var start = _grid.WorldToGrid(a);
        var end = _grid.WorldToGrid(b);
        
        // Bresenham's line algorithm
        int dx = Math.Abs(end.x - start.x);
        int dz = Math.Abs(end.z - start.z);
        int sx = start.x < end.x ? 1 : -1;
        int sz = start.z < end.z ? 1 : -1;
        int err = dx - dz;
        int x = start.x, z = start.z;
        
        while (x != end.x || z != end.z)
        {
            if (!_grid.IsWalkable(x, z)) return false;
            
            int e2 = 2 * err;
            if (e2 > -dz) { err -= dz; x += sx; }
            if (e2 < dx) { err += dx; z += sz; }
        }
        
        return true;
    }
}

/// <summary>
/// Grid-based navigation mesh. Stores walkability and movement cost per cell.
/// Built from terrain heightmap data.
/// </summary>
public class NavGrid
{
    public int Width { get; }
    public int Depth { get; }
    public float CellSize { get; }
    public float OriginX { get; }
    public float OriginZ { get; }
    
    private readonly byte[] _walkable;   // 0 = blocked, 1 = walkable
    private readonly float[] _cost;      // Movement cost multiplier per cell
    private readonly float[] _heights;   // Height at each cell for Y position
    
    /// <summary>
    /// Maximum slope angle (degrees) that is walkable.
    /// </summary>
    public float MaxSlopeAngle { get; set; } = 45f;
    
    /// <summary>
    /// Slope cost multiplier: steeper terrain costs more to traverse.
    /// </summary>
    public float SlopeCostFactor { get; set; } = 3f;
    
    public NavGrid(int width, int depth, float cellSize, float originX, float originZ)
    {
        Width = width;
        Depth = depth;
        CellSize = cellSize;
        OriginX = originX;
        OriginZ = originZ;
        
        _walkable = new byte[width * depth];
        _cost = new float[width * depth];
        _heights = new float[width * depth];
        
        // Default: all walkable, cost 1.0
        Array.Fill(_walkable, (byte)1);
        Array.Fill(_cost, 1.0f);
    }
    
    /// <summary>
    /// Build navigation grid from a terrain heightmap.
    /// Calculates walkability based on slope and sets movement costs.
    /// </summary>
    public void BuildFromHeightmap(float[,] heights, float tileSize)
    {
        int hWidth = heights.GetLength(0);
        int hDepth = heights.GetLength(1);
        
        for (int z = 0; z < Depth && z < hDepth; z++)
        {
            for (int x = 0; x < Width && x < hWidth; x++)
            {
                int idx = z * Width + x;
                float h = heights[x, z];
                _heights[idx] = h;
                
                // Calculate slope
                float hR = x < hWidth - 1 ? heights[x + 1, z] : h;
                float hU = z < hDepth - 1 ? heights[x, z + 1] : h;
                float slopeX = MathF.Abs(hR - h) / tileSize;
                float slopeZ = MathF.Abs(hU - h) / tileSize;
                float slopeAngle = MathF.Atan(MathF.Max(slopeX, slopeZ)) * (180f / MathF.PI);
                
                // Mark steep terrain as unwalkable
                if (slopeAngle > MaxSlopeAngle)
                {
                    _walkable[idx] = 0;
                    _cost[idx] = float.MaxValue;
                }
                else
                {
                    _walkable[idx] = 1;
                    // Increase cost with slope
                    _cost[idx] = 1f + (slopeAngle / MaxSlopeAngle) * SlopeCostFactor;
                }
            }
        }
    }
    
    /// <summary>
    /// Mark a rectangular area as blocked (e.g., buildings).
    /// </summary>
    public void SetBlocked(int gx, int gz, int width, int depth)
    {
        for (int z = gz; z < gz + depth && z < Depth; z++)
        {
            for (int x = gx; x < gx + width && x < Width; x++)
            {
                if (x >= 0 && z >= 0)
                {
                    int idx = z * Width + x;
                    _walkable[idx] = 0;
                    _cost[idx] = float.MaxValue;
                }
            }
        }
    }
    
    public bool IsWalkable(int x, int z)
    {
        if (x < 0 || x >= Width || z < 0 || z >= Depth) return false;
        return _walkable[z * Width + x] != 0;
    }
    
    public float GetCost(int x, int z)
    {
        if (x < 0 || x >= Width || z < 0 || z >= Depth) return float.MaxValue;
        return _cost[z * Width + x];
    }
    
    public (int x, int z) WorldToGrid(Vector3 worldPos)
    {
        int gx = (int)MathF.Floor((worldPos.X - OriginX) / CellSize);
        int gz = (int)MathF.Floor((worldPos.Z - OriginZ) / CellSize);
        return (Math.Clamp(gx, 0, Width - 1), Math.Clamp(gz, 0, Depth - 1));
    }
    
    public Vector3 GridToWorld(int gx, int gz)
    {
        float wx = gx * CellSize + OriginX + CellSize * 0.5f;
        float wz = gz * CellSize + OriginZ + CellSize * 0.5f;
        int idx = Math.Clamp(gz * Width + gx, 0, _heights.Length - 1);
        float wy = _heights[idx];
        return new Vector3(wx, wy, wz);
    }
}
