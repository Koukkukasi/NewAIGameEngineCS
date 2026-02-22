using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Prop scatter system. Automatically places environment props (rocks, bushes, debris)
/// based on terrain-aware rules. Uses GPU instancing for rendering.
/// </summary>
public class PropScatterSystem
{
    private readonly World _world;
    private readonly List<ScatterRule> _rules = new();
    private readonly List<ScatteredProp> _instances = new();
    private bool _dirty;
    
    public PropScatterSystem(World world)
    {
        _world = world;
    }
    
    // ═══════════════════════════════════════════════════
    // RULES
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Add a scatter rule: what prop to place and where.
    /// </summary>
    public void AddRule(ScatterRule rule)
    {
        _rules.Add(rule);
        _dirty = true;
    }
    
    /// <summary>
    /// Add common preset rules for a battlefield.
    /// </summary>
    public void AddBattlefieldPreset()
    {
        // Rocks on steep slopes
        AddRule(new ScatterRule
        {
            PropModel = "assets/models/props/boulder.glb",
            MinSlope = 25f, MaxSlope = 90f,
            MinHeight = 0f, MaxHeight = 100f,
            Density = 0.02f,
            MinScale = 0.5f, MaxScale = 2.0f,
            RandomRotation = true,
            ExclusionRadius = 5f,
        });
        
        // Bushes on flat grassy areas
        AddRule(new ScatterRule
        {
            PropModel = "assets/models/foliage/shrub_summer.glb",
            MinSlope = 0f, MaxSlope = 15f,
            MinHeight = 0.5f, MaxHeight = 15f,
            Density = 0.05f,
            MinScale = 0.7f, MaxScale = 1.3f,
            RandomRotation = true,
            ExclusionRadius = 3f,
        });
        
        // Tall grass patches
        AddRule(new ScatterRule
        {
            PropModel = "assets/models/foliage/tall_grass_summer.glb",
            MinSlope = 0f, MaxSlope = 20f,
            MinHeight = 0f, MaxHeight = 10f,
            Density = 0.15f,
            MinScale = 0.8f, MaxScale = 1.5f,
            RandomRotation = true,
            ExclusionRadius = 1f,
        });
        
        // Scattered trees
        AddRule(new ScatterRule
        {
            PropModel = "assets/models/foliage/oak_tree_summer.glb",
            MinSlope = 0f, MaxSlope = 20f,
            MinHeight = 1f, MaxHeight = 25f,
            Density = 0.008f,
            MinScale = 0.8f, MaxScale = 1.4f,
            RandomRotation = true,
            ExclusionRadius = 15f,
        });
        
        // Pine trees at higher elevations
        AddRule(new ScatterRule
        {
            PropModel = "assets/models/foliage/pine_tree_summer.glb",
            MinSlope = 0f, MaxSlope = 30f,
            MinHeight = 10f, MaxHeight = 50f,
            Density = 0.01f,
            MinScale = 0.9f, MaxScale = 1.6f,
            RandomRotation = true,
            ExclusionRadius = 10f,
        });
        
        // Wildflowers in meadows
        AddRule(new ScatterRule
        {
            PropModel = "assets/models/foliage/wildflower.glb",
            MinSlope = 0f, MaxSlope = 10f,
            MinHeight = 0.5f, MaxHeight = 8f,
            Density = 0.08f,
            MinScale = 0.6f, MaxScale = 1.2f,
            RandomRotation = true,
            ExclusionRadius = 1.5f,
        });
        
        Console.WriteLine("[PropScatter] Added battlefield preset (6 rules)");
    }
    
    // ═══════════════════════════════════════════════════
    // GENERATION
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Generate all prop instances from rules using heightmap data.
    /// </summary>
    public void Generate(float[,] heightmap, float tileSize, float originOffset,
        List<Vector3>? exclusionPoints = null, float exclusionRadiusFromPoints = 20f)
    {
        _instances.Clear();
        var rng = new Random(42);
        
        int width = heightmap.GetLength(0);
        int depth = heightmap.GetLength(1);
        
        foreach (var rule in _rules)
        {
            int placed = 0;
            
            for (int z = 1; z < depth - 1; z++)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    // Density check
                    if (rng.NextDouble() > rule.Density) continue;
                    
                    float h = heightmap[x, z];
                    
                    // Height filter
                    if (h < rule.MinHeight || h > rule.MaxHeight) continue;
                    
                    // Slope calculation
                    float hR = heightmap[x + 1, z];
                    float hU = heightmap[x, z + 1];
                    float slopeX = MathF.Abs(hR - h) / tileSize;
                    float slopeZ = MathF.Abs(hU - h) / tileSize;
                    float slopeAngle = MathF.Atan(MathF.Max(slopeX, slopeZ)) * (180f / MathF.PI);
                    
                    // Slope filter
                    if (slopeAngle < rule.MinSlope || slopeAngle > rule.MaxSlope) continue;
                    
                    // World position with jitter
                    float wx = (x + (float)rng.NextDouble() * 0.8f) * tileSize + originOffset;
                    float wz = (z + (float)rng.NextDouble() * 0.8f) * tileSize + originOffset;
                    var pos = new Vector3(wx, h, wz);
                    
                    // Exclusion point check (roads, buildings, spawn areas)
                    if (exclusionPoints != null)
                    {
                        bool excluded = false;
                        foreach (var ep in exclusionPoints)
                        {
                            if (Vector3.Distance(pos, ep) < exclusionRadiusFromPoints)
                            {
                                excluded = true;
                                break;
                            }
                        }
                        if (excluded) continue;
                    }
                    
                    // Self-exclusion (minimum distance between same-type props)
                    bool tooClose = false;
                    for (int i = _instances.Count - 1; i >= Math.Max(0, _instances.Count - 50); i--)
                    {
                        if (_instances[i].Model == rule.PropModel &&
                            Vector3.Distance(_instances[i].Position, pos) < rule.ExclusionRadius)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (tooClose) continue;
                    
                    // Create instance
                    float scale = rule.MinScale + (float)rng.NextDouble() * (rule.MaxScale - rule.MinScale);
                    float rotation = rule.RandomRotation ? (float)rng.NextDouble() * MathF.PI * 2 : 0;
                    
                    _instances.Add(new ScatteredProp
                    {
                        Model = rule.PropModel,
                        Position = pos,
                        Rotation = rotation,
                        Scale = scale
                    });
                    placed++;
                }
            }
            
            Console.WriteLine($"[PropScatter] {rule.PropModel}: placed {placed} instances");
        }
        
        _dirty = true;
        Console.WriteLine($"[PropScatter] Total: {_instances.Count} props generated");
    }
    
    /// <summary>
    /// Spawn entities in the ECS world from generated instances.
    /// </summary>
    public void SpawnEntities()
    {
        int spawned = 0;
        foreach (var prop in _instances)
        {
            _world.Create(
                new Transform
                {
                    Position = prop.Position,
                    Rotation = Quaternion.CreateFromYawPitchRoll(prop.Rotation, 0, 0),
                    Scale = Vector3.One * prop.Scale
                },
                new ModelComponent { ModelPath = prop.Model }
            );
            spawned++;
        }
        Console.WriteLine($"[PropScatter] Spawned {spawned} entities");
    }
    
    /// <summary>Get all generated instances for GPU instancing.</summary>
    public IReadOnlyList<ScatteredProp> GetInstances() => _instances;
    
    /// <summary>Get instances grouped by model for instanced rendering.</summary>
    public Dictionary<string, List<ScatteredProp>> GetGroupedInstances()
    {
        var groups = new Dictionary<string, List<ScatteredProp>>();
        foreach (var prop in _instances)
        {
            if (!groups.ContainsKey(prop.Model))
                groups[prop.Model] = new List<ScatteredProp>();
            groups[prop.Model].Add(prop);
        }
        return groups;
    }
}

// ═══════════════════════════════════════════════════
// DATA STRUCTURES
// ═══════════════════════════════════════════════════

/// <summary>
/// Rule for scattering a prop type across the terrain.
/// </summary>
public struct ScatterRule
{
    /// <summary>Model path for the prop.</summary>
    public string PropModel;
    
    /// <summary>Minimum terrain slope (degrees) for placement.</summary>
    public float MinSlope;
    
    /// <summary>Maximum terrain slope (degrees) for placement.</summary>
    public float MaxSlope;
    
    /// <summary>Minimum terrain height for placement.</summary>
    public float MinHeight;
    
    /// <summary>Maximum terrain height for placement.</summary>
    public float MaxHeight;
    
    /// <summary>Placement probability per cell (0-1). Higher = more props.</summary>
    public float Density;
    
    /// <summary>Minimum random scale.</summary>
    public float MinScale;
    
    /// <summary>Maximum random scale.</summary>
    public float MaxScale;
    
    /// <summary>Whether to apply random Y-axis rotation.</summary>
    public bool RandomRotation;
    
    /// <summary>Minimum distance between same-type props.</summary>
    public float ExclusionRadius;
}

/// <summary>
/// A single scattered prop instance.
/// </summary>
public struct ScatteredProp
{
    public string Model;
    public Vector3 Position;
    public float Rotation;
    public float Scale;
}
