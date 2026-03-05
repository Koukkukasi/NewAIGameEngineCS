using System;
using System.Numerics;

namespace Engine.WorldGen;

/// <summary>
/// Biome registry for themed dungeon arenas.
/// 4 biomes with distinct tile palettes, hazards, lighting, and atmospherics. 🌍
/// </summary>
public static class BiomeRegistry
{
    public static DungeonBiomeConfig GetBiome(DungeonBiome type) => type switch
    {
        DungeonBiome.Dungeon => new DungeonBiomeConfig
        {
            Name = "Stone Dungeon",
            Type = DungeonBiome.Dungeon,
            FloorColor = new Vector4(0.35f, 0.3f, 0.25f, 1),
            WallColor = new Vector4(0.45f, 0.4f, 0.35f, 1),
            AccentColor = new Vector4(0.8f, 0.6f, 0.2f, 1),
            AmbientLight = new Vector3(0.2f, 0.18f, 0.15f),
            FogColor = new Vector4(0.1f, 0.08f, 0.06f, 1),
            FogDensity = 0.015f,
            SkyTint = new Vector4(0.05f, 0.03f, 0.02f, 1),
            HazardType = HazardType.None,
            HazardDamage = 0,
            RoomDensity = 0.6f,
            CorridorWidth = 2
        },
        DungeonBiome.Inferno => new DungeonBiomeConfig
        {
            Name = "Inferno Caverns",
            Type = DungeonBiome.Inferno,
            FloorColor = new Vector4(0.2f, 0.1f, 0.05f, 1),
            WallColor = new Vector4(0.3f, 0.15f, 0.05f, 1),
            AccentColor = new Vector4(1f, 0.4f, 0f, 1),
            AmbientLight = new Vector3(0.4f, 0.15f, 0.05f),
            FogColor = new Vector4(0.3f, 0.1f, 0.02f, 1),
            FogDensity = 0.02f,
            SkyTint = new Vector4(0.4f, 0.1f, 0f, 1),
            HazardType = HazardType.Lava,
            HazardDamage = 15f,
            HazardChance = 0.12f,
            RoomDensity = 0.4f,
            CorridorWidth = 3
        },
        DungeonBiome.Glacier => new DungeonBiomeConfig
        {
            Name = "Frozen Glacier",
            Type = DungeonBiome.Glacier,
            FloorColor = new Vector4(0.7f, 0.85f, 0.95f, 1),
            WallColor = new Vector4(0.5f, 0.7f, 0.9f, 1),
            AccentColor = new Vector4(0.3f, 0.8f, 1f, 1),
            AmbientLight = new Vector3(0.3f, 0.35f, 0.5f),
            FogColor = new Vector4(0.6f, 0.75f, 0.9f, 1),
            FogDensity = 0.01f,
            SkyTint = new Vector4(0.5f, 0.7f, 0.95f, 1),
            HazardType = HazardType.Ice,
            HazardDamage = 0,
            HazardChance = 0.2f,
            FrictionMultiplier = 0.3f,
            RoomDensity = 0.5f,
            CorridorWidth = 3
        },
        DungeonBiome.Verdant => new DungeonBiomeConfig
        {
            Name = "Verdant Forest",
            Type = DungeonBiome.Verdant,
            FloorColor = new Vector4(0.15f, 0.35f, 0.1f, 1),
            WallColor = new Vector4(0.3f, 0.25f, 0.15f, 1),
            AccentColor = new Vector4(0.2f, 0.9f, 0.3f, 1),
            AmbientLight = new Vector3(0.15f, 0.3f, 0.12f),
            FogColor = new Vector4(0.1f, 0.25f, 0.08f, 1),
            FogDensity = 0.025f,
            SkyTint = new Vector4(0.2f, 0.4f, 0.15f, 1),
            HazardType = HazardType.Fog,
            HazardDamage = 0,
            HazardChance = 0.15f,
            VisibilityReduction = 0.5f,
            RoomDensity = 0.7f,
            CorridorWidth = 2
        },
        _ => GetBiome(DungeonBiome.Dungeon)
    };

    public static DungeonBiome GetBiomeForRound(int round) => (DungeonBiome)((round - 1) % 4);
}

public enum DungeonBiome
{
    Dungeon = 0,
    Inferno = 1,
    Glacier = 2,
    Verdant = 3
}

public enum HazardType
{
    None,
    Lava,
    Ice,
    Fog
}

public class DungeonBiomeConfig
{
    public string Name { get; set; } = "Unknown";
    public DungeonBiome Type { get; set; }
    public Vector4 FloorColor { get; set; }
    public Vector4 WallColor { get; set; }
    public Vector4 AccentColor { get; set; }
    public Vector3 AmbientLight { get; set; }
    public Vector4 FogColor { get; set; }
    public float FogDensity { get; set; }
    public Vector4 SkyTint { get; set; }
    public HazardType HazardType { get; set; }
    public float HazardDamage { get; set; }
    public float HazardChance { get; set; } = 0.1f;
    public float FrictionMultiplier { get; set; } = 1.0f;
    public float VisibilityReduction { get; set; } = 0f;
    public float RoomDensity { get; set; } = 0.5f;
    public int CorridorWidth { get; set; } = 2;
}
