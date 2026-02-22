using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Fog of war system. Maintains a visibility grid per faction,
/// updating unit visibility based on vision radius and line of sight.
/// Scouts provide the largest vision radius; tanks see less; infantry sees locally.
/// </summary>
public class FogOfWarSystem : ISystem
{
    private readonly World _world;
    
    // Visibility grids (one per faction)
    private readonly float[,] _redVision;   // Axis visibility
    private readonly float[,] _blueVision;  // Allied visibility
    
    public int GridWidth { get; }
    public int GridHeight { get; }
    public float CellSize { get; }
    public float OriginX { get; }
    public float OriginZ { get; }
    
    /// <summary>
    /// Fog decay rate per second (how fast unrevealed areas return to fog).
    /// </summary>
    public float FogDecayRate { get; set; } = 0.3f;
    
    /// <summary>
    /// Whether fog of war is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;
    
    public FogOfWarSystem(World world, int gridWidth, int gridHeight, float cellSize, float originX, float originZ)
    {
        _world = world;
        GridWidth = gridWidth;
        GridHeight = gridHeight;
        CellSize = cellSize;
        OriginX = originX;
        OriginZ = originZ;
        
        _redVision = new float[gridWidth, gridHeight];
        _blueVision = new float[gridWidth, gridHeight];
        
        Console.WriteLine($"[FOW] 🌫️ Fog of War initialized: {gridWidth}x{gridHeight} grid, {cellSize}m cells, origin ({originX},{originZ})");
    }
    
    public void Update(float dt)
    {
        if (!Enabled || dt <= 0 || dt > 0.5f) return;
        
        // Decay fog (previously visible areas gradually fog over)
        DecayFog(dt);
        
        // Update vision for all combat entities with Faction + Transform
        var query = new QueryDescription().WithAll<Transform, Faction, Health>();
        
        _world.Query(in query, (Entity entity, ref Transform transform, ref Faction faction, ref Health health) =>
        {
            if (health.IsDead) return;
            
            // Determine vision radius based on unit type
            float visionRadius = 800f; // Default tank vision
            
            if (_world.Has<TankComponent>(entity))
            {
                ref var tank = ref _world.Get<TankComponent>(entity);
                if (tank.IsDestroyed) return;
                
                if (tank.IsScout)
                    visionRadius = tank.ScoutScanRange; // 2500m for scouts
                else if (tank.IsInfantry)
                    visionRadius = tank.GunRange * 1.2f; // Infantry sees just past gun range
                else
                    visionRadius = tank.GunRange * 0.8f; // Tanks see ~80% of gun range in fog
            }
            
            // Use VisionComponent override if present
            if (_world.Has<VisionComponent>(entity))
            {
                ref var vision = ref _world.Get<VisionComponent>(entity);
                if (!vision.CanSee) return;
                visionRadius = vision.GetEffectiveRadius();
            }
            
            string factionStr = faction.Type == FactionType.Blue ? "Blue" : "Red";
            RevealArea(transform.Position, visionRadius, factionStr);
        });
    }
    
    /// <summary>
    /// Reveal a circular area around a position for a given faction.
    /// </summary>
    private void RevealArea(Vector3 worldPos, float radius, string faction)
    {
        var grid = faction == "Blue" ? _blueVision : _redVision;
        
        int cx = (int)((worldPos.X - OriginX) / CellSize);
        int cz = (int)((worldPos.Z - OriginZ) / CellSize);
        int cellRadius = (int)(radius / CellSize) + 1;
        
        for (int z = cz - cellRadius; z <= cz + cellRadius; z++)
        {
            for (int x = cx - cellRadius; x <= cx + cellRadius; x++)
            {
                if (x < 0 || x >= GridWidth || z < 0 || z >= GridHeight) continue;
                
                float dx = (x - cx) * CellSize;
                float dz = (z - cz) * CellSize;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                
                if (dist <= radius)
                {
                    // Smooth falloff at edge
                    float visibility = dist < radius * 0.7f ? 1f : 1f - (dist - radius * 0.7f) / (radius * 0.3f);
                    grid[x, z] = MathF.Max(grid[x, z], visibility);
                }
            }
        }
    }
    
    /// <summary>
    /// Decay fog over time.
    /// </summary>
    private void DecayFog(float dt)
    {
        float decay = FogDecayRate * dt;
        
        for (int z = 0; z < GridHeight; z++)
        {
            for (int x = 0; x < GridWidth; x++)
            {
                _redVision[x, z] = MathF.Max(0, _redVision[x, z] - decay);
                _blueVision[x, z] = MathF.Max(0, _blueVision[x, z] - decay);
            }
        }
    }
    
    /// <summary>
    /// Check if a position is visible to a specific faction (0 = fog, 1 = fully visible).
    /// Used by AI to determine target visibility.
    /// </summary>
    public float GetVisibility(Vector3 worldPos, FactionType faction)
    {
        var grid = faction == FactionType.Blue ? _blueVision : _redVision;
        
        int gx = (int)((worldPos.X - OriginX) / CellSize);
        int gz = (int)((worldPos.Z - OriginZ) / CellSize);
        
        if (gx < 0 || gx >= GridWidth || gz < 0 || gz >= GridHeight) return 0f;
        return grid[gx, gz];
    }
    
    /// <summary>
    /// Check if a position is visible to a faction (string variant for backward compat).
    /// </summary>
    public float GetVisibility(Vector3 worldPos, string faction)
    {
        var grid = faction == "Blue" ? _blueVision : _redVision;
        
        int gx = (int)((worldPos.X - OriginX) / CellSize);
        int gz = (int)((worldPos.Z - OriginZ) / CellSize);
        
        if (gx < 0 || gx >= GridWidth || gz < 0 || gz >= GridHeight) return 0f;
        return grid[gx, gz];
    }
    
    /// <summary>
    /// Get the raw visibility grid for GPU upload (fog overlay shader).
    /// </summary>
    public float[,] GetVisionGrid(FactionType faction)
    {
        return faction == FactionType.Blue ? _blueVision : _redVision;
    }
    
    /// <summary>
    /// Get the raw visibility grid for GPU upload (string variant).
    /// </summary>
    public float[,] GetVisionGrid(string faction)
    {
        return faction == "Blue" ? _blueVision : _redVision;
    }
}
