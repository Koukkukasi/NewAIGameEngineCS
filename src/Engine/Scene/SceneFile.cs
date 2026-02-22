using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Engine.Scene;

/// <summary>
/// JSON-serializable scene file format. Replaces hardcoded entity spawning.
/// </summary>
public class SceneFile
{
    public string Name { get; set; } = "Untitled";
    public string Description { get; set; } = "";
    public int Version { get; set; } = 1;
    
    /// <summary>Terrain configuration for this scene.</summary>
    public TerrainDef? Terrain { get; set; }
    
    /// <summary>Camera setup.</summary>
    public CameraDef? Camera { get; set; }
    
    /// <summary>All entities in the scene.</summary>
    public List<EntityDef> Entities { get; set; } = new();
    
    /// <summary>Spawn groups — reusable entity templates spawned at multiple positions.</summary>
    public List<SpawnGroupDef> SpawnGroups { get; set; } = new();
    
    // --- Serialization ---
    
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(), new Vector3Converter(), new Vector4Converter(), new QuaternionConverter() }
    };
    
    public string ToJson() => JsonSerializer.Serialize(this, _jsonOptions);
    
    public static SceneFile FromJson(string json) => 
        JsonSerializer.Deserialize<SceneFile>(json, _jsonOptions) ?? new SceneFile();
    
    public void SaveToFile(string path)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, ToJson());
        Console.WriteLine($"[SceneFile] Saved scene '{Name}' to {path} ({Entities.Count} entities)");
    }
    
    public static SceneFile LoadFromFile(string path)
    {
        var json = System.IO.File.ReadAllText(path);
        var scene = FromJson(json);
        Console.WriteLine($"[SceneFile] Loaded scene '{scene.Name}' from {path} ({scene.Entities.Count} entities)");
        return scene;
    }
}

// ═══════════════════════════════════════════════════════
// ENTITY DEFINITION — what an entity is in the scene file
// ═══════════════════════════════════════════════════════

public class EntityDef
{
    /// <summary>Human-readable name for editor/debugging.</summary>
    public string? Name { get; set; }
    
    /// <summary>Entity category for filtering in editor.</summary>
    public string Category { get; set; } = "prop";
    
    // --- Transform ---
    public float[] Position { get; set; } = { 0, 0, 0 };
    public float[] Rotation { get; set; } = { 0, 0, 0 }; // Euler degrees (yaw, pitch, roll)
    public float[] Scale { get; set; } = { 1, 1, 1 };
    
    // --- Visual ---
    public string? MeshId { get; set; }           // MeshRenderer mesh ID
    public string? ModelPath { get; set; }         // ModelComponent GLB path
    public float[]? Color { get; set; }            // RGBA [r,g,b,a]
    public string? ShaderId { get; set; }          // "default", "unlit", "ocean"
    
    // --- PBR Material ---
    public float? Roughness { get; set; }
    public float? Metallic { get; set; }
    public float[]? Emissive { get; set; }
    
    // --- Gameplay ---
    public float? Health { get; set; }
    public string? Faction { get; set; }           // "Red", "Blue", "Neutral"
    public TankDef? Tank { get; set; }             // Tank-specific component data
    public WeaponDef? Weapon { get; set; }
    public AIDef? AI { get; set; }
    
    // --- Helpers ---
    public Vector3 GetPosition() => new(Position[0], Position[1], Position[2]);
    public Vector3 GetScale() => new(Scale[0], Scale[1], Scale[2]);
    public Vector4 GetColor() => Color != null ? new(Color[0], Color[1], Color[2], Color.Length > 3 ? Color[3] : 1f) : Vector4.One;
    public Quaternion GetRotation() => Quaternion.CreateFromYawPitchRoll(
        Rotation[0] * MathF.PI / 180f,
        Rotation[1] * MathF.PI / 180f,
        Rotation[2] * MathF.PI / 180f);
}

// ═══════════════════════════════════════════════════════
// SUB-DEFINITIONS — typed component data
// ═══════════════════════════════════════════════════════

public class TerrainDef
{
    public float TileSize { get; set; } = 20f;
    public int Subdivisions { get; set; } = 200;
    public string? HeightmapPath { get; set; }     // Optional heightmap image
    public List<HillDef>? Hills { get; set; }
    
    /// <summary>Procedural terrain settings.</summary>
    public ProceduralTerrainDef? Procedural { get; set; }
}

public class ProceduralTerrainDef
{
    public float Frequency { get; set; } = 0.005f;
    public float Amplitude { get; set; } = 30f;
    public int Octaves { get; set; } = 4;
    public int Seed { get; set; } = 42;
}

public class HillDef
{
    public float[] Position { get; set; } = { 0, 0, 0 };
    public float Radius { get; set; } = 150f;
    public float PeakHeight { get; set; } = 15f;
    public string? ModelPath { get; set; }
}

public class CameraDef
{
    public float[] Position { get; set; } = { 0, 40, -60 };
    public float FieldOfView { get; set; } = 50f;
    public float NearPlane { get; set; } = 1f;
    public float FarPlane { get; set; } = 50000f;
    public float Yaw { get; set; } = 90f;
    public float Pitch { get; set; } = -20f;
    public float[] FollowOffset { get; set; } = { -30, 40, -60 };
    public string? FollowTarget { get; set; }  // Name of entity to follow
}

public class TankDef
{
    public string Type { get; set; } = "PanzerIV";
    public int PlatoonId { get; set; } = 1;
    public float MaxSpeed { get; set; } = 8f;
    public float TurnRate { get; set; } = 1.5f;
    public float TurretTurnRate { get; set; } = 2f;
    public float GunRange { get; set; } = 400f;
    public float GunDamage { get; set; } = 85f;
    public float ReloadTime { get; set; } = 3f;
    public float ArmorFront { get; set; } = 80f;
    public float ArmorSide { get; set; } = 40f;
    public float Penetration { get; set; } = 120f;
    public string Commander { get; set; } = "Balanced";
    public string? CommanderName { get; set; }
    public string TacState { get; set; } = "Advance";
}

public class WeaponDef
{
    public string Type { get; set; } = "MainGun";
    public float Range { get; set; } = 400f;
    public float Damage { get; set; } = 85f;
    public float ReloadTime { get; set; } = 3f;
    public float ProjectileSpeed { get; set; } = 250f;
}

public class AIDef
{
    public bool IsInFormation { get; set; } = true;
    public bool HasFormationTarget { get; set; }
    public float[]? FormationTarget { get; set; }
}

/// <summary>
/// Spawn group — a template that spawns multiple instances at given positions.
/// </summary>
public class SpawnGroupDef
{
    public string Name { get; set; } = "";
    public EntityDef Template { get; set; } = new();
    public List<float[]> Positions { get; set; } = new(); // Each entry is [x, y, z]
}

// ═══════════════════════════════════════════════════════
// JSON CONVERTERS for System.Numerics types
// ═══════════════════════════════════════════════════════

public class Vector3Converter : JsonConverter<Vector3>
{
    public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var arr = JsonSerializer.Deserialize<float[]>(ref reader, options)!;
        return new Vector3(arr[0], arr.Length > 1 ? arr[1] : 0, arr.Length > 2 ? arr[2] : 0);
    }
    public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, new[] { value.X, value.Y, value.Z }, options);
}

public class Vector4Converter : JsonConverter<Vector4>
{
    public override Vector4 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var arr = JsonSerializer.Deserialize<float[]>(ref reader, options)!;
        return new Vector4(arr[0], arr.Length > 1 ? arr[1] : 0, arr.Length > 2 ? arr[2] : 0, arr.Length > 3 ? arr[3] : 1);
    }
    public override void Write(Utf8JsonWriter writer, Vector4 value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, new[] { value.X, value.Y, value.Z, value.W }, options);
}

public class QuaternionConverter : JsonConverter<Quaternion>
{
    public override Quaternion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var arr = JsonSerializer.Deserialize<float[]>(ref reader, options)!;
        return new Quaternion(arr[0], arr.Length > 1 ? arr[1] : 0, arr.Length > 2 ? arr[2] : 0, arr.Length > 3 ? arr[3] : 1);
    }
    public override void Write(Utf8JsonWriter writer, Quaternion value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, new[] { value.X, value.Y, value.Z, value.W }, options);
}
