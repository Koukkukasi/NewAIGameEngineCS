using System;
using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// Pre-built map archetype templates. Each configures the ProceduralMapGenerator
/// with style-specific noise, vegetation, and structure placement rules.
/// </summary>
public static class MapTemplates
{
    /// <summary>
    /// Get a template by name. Returns configuration for the procedural map generator.
    /// </summary>
    public static MapTemplate GetTemplate(string name) => name.ToLowerInvariant() switch
    {
        "steppe" => Steppe(),
        "bocage" => Bocage(),
        "urban_ruins" => UrbanRuins(),
        "desert" => Desert(),
        "winter" => Winter(),
        "forest" => Forest(),
        "coastal" => Coastal(),
        _ => Steppe()
    };

    public static string[] AvailableTemplates => new[]
    {
        "steppe", "bocage", "urban_ruins", "desert", "winter", "forest", "coastal"
    };

    // ═══════════════════════════════════════════════════
    // TEMPLATES
    // ═══════════════════════════════════════════════════

    public static MapTemplate Steppe() => new()
    {
        Name = "Open Steppe",
        Description = "Flat grasslands with gentle rolling hills, sparse trees, long sight lines",
        MapSize = 512,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 4, Persistence = 0.35f, Lacunarity = 2.0f,
            Scale = 0.005f, HeightMultiplier = 8f, BaseHeight = 2f
        },
        TreeDensity = 0.003f,
        BushDensity = 0.02f,
        RockDensity = 0.005f,
        GrassDensity = 0.2f,
        RoadCount = 2,
        BuildingCount = 3,
        FortificationCount = 4,
        PrimaryTree = "oak_tree",
        Season = "summer",
        SkyPreset = "clear_day",
        AmbientColor = new Vector3(0.4f, 0.45f, 0.35f),
        SunColor = new Vector3(1f, 0.95f, 0.85f),
        FogDensity = 0.0005f,
        FogColor = new Vector3(0.7f, 0.75f, 0.8f),
    };

    public static MapTemplate Bocage() => new()
    {
        Name = "Bocage (Hedgerow Country)",
        Description = "Dense hedgerows, narrow lanes, small fields. Normandy-style close terrain",
        MapSize = 256,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 5, Persistence = 0.4f, Lacunarity = 2.2f,
            Scale = 0.008f, HeightMultiplier = 12f, BaseHeight = 3f
        },
        TreeDensity = 0.03f,
        BushDensity = 0.08f,  // Very dense hedges
        RockDensity = 0.01f,
        GrassDensity = 0.15f,
        RoadCount = 4,        // Many narrow lanes
        BuildingCount = 8,    // Small farms
        FortificationCount = 6,
        PrimaryTree = "oak_tree",
        SecondaryTree = "birch_tree",
        HedgeFrequency = 0.12f,  // Dense hedgerow grid
        Season = "summer",
        SkyPreset = "overcast",
        AmbientColor = new Vector3(0.35f, 0.4f, 0.35f),
        SunColor = new Vector3(0.8f, 0.8f, 0.75f),
        FogDensity = 0.002f,
        FogColor = new Vector3(0.65f, 0.7f, 0.65f),
    };

    public static MapTemplate UrbanRuins() => new()
    {
        Name = "Urban Ruins",
        Description = "Destroyed city blocks with rubble, broken buildings, and defensive positions",
        MapSize = 256,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 3, Persistence = 0.3f, Lacunarity = 2.0f,
            Scale = 0.003f, HeightMultiplier = 4f, BaseHeight = 1f
        },
        TreeDensity = 0.002f,
        BushDensity = 0.005f,
        RockDensity = 0.03f,  // Lots of rubble
        GrassDensity = 0.03f,
        RoadCount = 6,        // Street grid
        BuildingCount = 20,   // Many buildings
        FortificationCount = 10,
        PrimaryTree = "dead_tree",
        BuildingStyle = "ruins",
        Season = "summer",
        SkyPreset = "hazy",
        AmbientColor = new Vector3(0.4f, 0.38f, 0.35f),
        SunColor = new Vector3(0.9f, 0.85f, 0.7f),
        FogDensity = 0.003f,
        FogColor = new Vector3(0.55f, 0.5f, 0.45f),
    };

    public static MapTemplate Desert() => new()
    {
        Name = "Desert",
        Description = "Sandy dunes with rocky outcrops, oasis patches, palm trees",
        MapSize = 512,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 3, Persistence = 0.3f, Lacunarity = 2.5f,
            Scale = 0.004f, HeightMultiplier = 15f, BaseHeight = 0.5f
        },
        TreeDensity = 0.001f,
        BushDensity = 0.003f,
        RockDensity = 0.015f,
        GrassDensity = 0.01f,
        RoadCount = 1,
        BuildingCount = 2,
        FortificationCount = 3,
        PrimaryTree = "palm_tree",
        Season = "summer",
        SkyPreset = "clear_hot",
        AmbientColor = new Vector3(0.5f, 0.45f, 0.35f),
        SunColor = new Vector3(1f, 0.95f, 0.8f),
        FogDensity = 0.001f,
        FogColor = new Vector3(0.85f, 0.8f, 0.7f),
        GroundTint = new Vector3(0.8f, 0.7f, 0.5f),
    };

    public static MapTemplate Winter() => new()
    {
        Name = "Winter Battleground",
        Description = "Snow-covered terrain with frozen rivers, pine forests, reduced visibility",
        MapSize = 384,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 5, Persistence = 0.45f, Lacunarity = 2.1f,
            Scale = 0.006f, HeightMultiplier = 18f, BaseHeight = 2f
        },
        TreeDensity = 0.02f,
        BushDensity = 0.01f,
        RockDensity = 0.008f,
        GrassDensity = 0.0f,  // No grass in winter
        RoadCount = 2,
        BuildingCount = 5,
        FortificationCount = 5,
        PrimaryTree = "pine_tree",
        SecondaryTree = "dead_tree",
        Season = "winter",
        SkyPreset = "overcast_cold",
        AmbientColor = new Vector3(0.4f, 0.42f, 0.5f),
        SunColor = new Vector3(0.7f, 0.72f, 0.8f),
        FogDensity = 0.004f,
        FogColor = new Vector3(0.8f, 0.82f, 0.85f),
        GroundTint = new Vector3(0.9f, 0.92f, 0.95f),
    };

    public static MapTemplate Forest() => new()
    {
        Name = "Dense Forest",
        Description = "Thick mixed forest with clearings, streams, and logging roads",
        MapSize = 384,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 5, Persistence = 0.45f, Lacunarity = 2.0f,
            Scale = 0.007f, HeightMultiplier = 20f, BaseHeight = 3f
        },
        TreeDensity = 0.06f,  // Very dense
        BushDensity = 0.04f,
        RockDensity = 0.01f,
        GrassDensity = 0.1f,
        RoadCount = 2,
        BuildingCount = 2,
        FortificationCount = 4,
        PrimaryTree = "pine_tree",
        SecondaryTree = "oak_tree",
        Season = "summer",
        SkyPreset = "dappled",
        AmbientColor = new Vector3(0.3f, 0.4f, 0.3f),
        SunColor = new Vector3(0.9f, 0.95f, 0.85f),
        FogDensity = 0.003f,
        FogColor = new Vector3(0.5f, 0.6f, 0.5f),
    };

    public static MapTemplate Coastal() => new()
    {
        Name = "Coastal Assault",
        Description = "Beach landing zone with cliffs, bunkers, and inland bocage",
        MapSize = 384,
        TileSize = 2f,
        TerrainNoise = new NoiseConfig
        {
            Octaves = 4, Persistence = 0.4f, Lacunarity = 2.0f,
            Scale = 0.005f, HeightMultiplier = 25f, BaseHeight = -2f
        },
        TreeDensity = 0.01f,
        BushDensity = 0.02f,
        RockDensity = 0.02f,
        GrassDensity = 0.05f,
        RoadCount = 2,
        BuildingCount = 4,
        FortificationCount = 8,
        PrimaryTree = "oak_tree",
        Season = "summer",
        SkyPreset = "coastal_grey",
        AmbientColor = new Vector3(0.35f, 0.4f, 0.45f),
        SunColor = new Vector3(0.85f, 0.88f, 0.9f),
        FogDensity = 0.002f,
        FogColor = new Vector3(0.6f, 0.65f, 0.7f),
        WaterLevel = 0f,
    };
}

// ═══════════════════════════════════════════════════
// DATA STRUCTURES
// ═══════════════════════════════════════════════════

public class MapTemplate
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    
    // Size
    public int MapSize { get; set; } = 256;
    public float TileSize { get; set; } = 2f;
    
    // Terrain noise
    public NoiseConfig TerrainNoise { get; set; } = new();
    
    // Vegetation density (per cell probability)
    public float TreeDensity { get; set; }
    public float BushDensity { get; set; }
    public float RockDensity { get; set; }
    public float GrassDensity { get; set; }
    public float HedgeFrequency { get; set; }
    
    // Structure placement
    public int RoadCount { get; set; }
    public int BuildingCount { get; set; }
    public int FortificationCount { get; set; }
    
    // Asset references
    public string PrimaryTree { get; set; } = "oak_tree";
    public string SecondaryTree { get; set; } = "";
    public string BuildingStyle { get; set; } = "village";
    public string Season { get; set; } = "summer";
    
    // Lighting
    public string SkyPreset { get; set; } = "clear_day";
    public Vector3 AmbientColor { get; set; } = new(0.4f);
    public Vector3 SunColor { get; set; } = Vector3.One;
    public float FogDensity { get; set; }
    public Vector3 FogColor { get; set; } = new(0.7f);
    public Vector3 GroundTint { get; set; } = new(0.3f, 0.4f, 0.25f);
    public float WaterLevel { get; set; } = -999f;
}

public struct NoiseConfig
{
    public int Octaves;
    public float Persistence;
    public float Lacunarity;
    public float Scale;
    public float HeightMultiplier;
    public float BaseHeight;
}
