// ═══════════════════════════════════════════════════════════════
// Save/Load System — Phase 48
// World state serialization and save slot management
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Arch.Core;

namespace Engine.Services;

// ─────────────────────────────────────────────────
// Save Metadata
// ─────────────────────────────────────────────────

public class SaveMetadata
{
    public string SlotName { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string SceneName { get; set; } = "";
    public float PlayTime { get; set; } = 0f;
    public int EntityCount { get; set; } = 0;
    public string Version { get; set; } = "1.0";
    public Vector3 CameraPosition { get; set; }
    public string Description { get; set; } = "";
}

// ─────────────────────────────────────────────────
// World Snapshot (Serializable)
// ─────────────────────────────────────────────────

public class WorldSnapshot
{
    public SaveMetadata Metadata { get; set; } = new();
    public List<EntitySnapshot> Entities { get; set; } = new();
    public Dictionary<string, string> GlobalState { get; set; } = new();  // key → JSON value
}

public class EntitySnapshot
{
    public int OriginalId { get; set; }
    public Dictionary<string, JsonElement> Components { get; set; } = new();  // TypeName → serialized data
}

// ─────────────────────────────────────────────────
// Save System
// ─────────────────────────────────────────────────

public class SaveSystem
{
    private string _saveDirectory;
    private const int MaxSlots = 10;
    private readonly JsonSerializerOptions _jsonOptions;

    // Component types that should be serialized
    private static readonly Dictionary<string, Type> _serializableTypes = new();

    // Component types to SKIP (transient effects, runtime-only)
    private static readonly HashSet<Type> _excludedTypes = new();

    public static SaveSystem Instance { get; } = new();

    public SaveSystem()
    {
        _saveDirectory = Path.Combine(AppContext.BaseDirectory, "saves");
        Directory.CreateDirectory(_saveDirectory);

        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters =
            {
                new Vector3Converter(),
                new Vector4Converter(),
                new QuaternionConverter(),
            }
        };

        RegisterDefaultTypes();
    }

    // ─── Type Registration ───

    public void RegisterType<T>(string name) where T : struct
    {
        _serializableTypes[name] = typeof(T);
    }

    public void ExcludeType<T>() where T : struct
    {
        _excludedTypes.Add(typeof(T));
    }

    private void RegisterDefaultTypes()
    {
        RegisterType<Shared.Components.Transform>("Transform");
        RegisterType<Shared.Components.Health>("Health");
        RegisterType<Shared.Components.Faction>("Faction");
        RegisterType<Shared.Components.Player>("Player");
        RegisterType<Shared.Components.Enemy>("Enemy");
        RegisterType<Shared.Components.ModelComponent>("ModelComponent");
        RegisterType<Shared.Components.MeshRenderer>("MeshRenderer");

        // Exclude transient components
        ExcludeType<Shared.Components.Particle>();
        ExcludeType<Shared.Components.Projectile>();
    }

    // ─── Save ───

    public bool Save(World world, string slotName, string sceneName = "", float playTime = 0f)
    {
        try
        {
            var snapshot = CaptureSnapshot(world, slotName, sceneName, playTime);
            var json = JsonSerializer.Serialize(snapshot, _jsonOptions);
            var path = GetSlotPath(slotName);
            File.WriteAllText(path, json);

            Console.WriteLine($"[SAVE] Saved {snapshot.Entities.Count} entities to '{slotName}' ({json.Length / 1024}KB)");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SAVE] ERROR saving '{slotName}': {ex.Message}");
            return false;
        }
    }

    public WorldSnapshot CaptureSnapshot(World world, string slotName, string sceneName, float playTime)
    {
        var snapshot = new WorldSnapshot
        {
            Metadata = new SaveMetadata
            {
                SlotName = slotName,
                SceneName = sceneName,
                PlayTime = playTime,
                Timestamp = DateTime.UtcNow,
                Version = "1.0",
            }
        };

        int entityCount = 0;

        // Iterate all entities with Transform (most relevant entities)
        var query = new QueryDescription().WithAll<Shared.Components.Transform>();
        world.Query(query, (Entity entity, ref Shared.Components.Transform transform) =>
        {
            var entitySnap = new EntitySnapshot { OriginalId = entity.Id };

            // Serialize each registered component type
            foreach (var kvp in _serializableTypes)
            {
                try
                {
                    var compType = kvp.Value;
                    if (_excludedTypes.Contains(compType)) continue;

                    // Use reflection to check Has<T> and Get<T>
                    var hasMethod = typeof(WorldExtensions).GetMethod("Has")?.MakeGenericMethod(compType);
                    if (hasMethod != null)
                    {
                        var has = (bool?)hasMethod.Invoke(null, new object[] { world, entity });
                        if (has == true)
                        {
                            var getMethod = typeof(WorldExtensions).GetMethod("Get")?.MakeGenericMethod(compType);
                            if (getMethod != null)
                            {
                                var component = getMethod.Invoke(null, new object[] { world, entity });
                                if (component != null)
                                {
                                    var jsonElement = JsonSerializer.SerializeToElement(component, compType, _jsonOptions);
                                    entitySnap.Components[kvp.Key] = jsonElement;
                                }
                            }
                        }
                    }
                }
                catch { /* Skip components that fail serialization */ }
            }

            if (entitySnap.Components.Count > 0)
            {
                snapshot.Entities.Add(entitySnap);
                entityCount++;
            }
        });

        snapshot.Metadata.EntityCount = entityCount;

        // Try to capture camera position
        var camQuery = new QueryDescription().WithAll<Shared.Components.Transform, Shared.Components.Camera>();
        world.Query(camQuery, (ref Shared.Components.Transform t, ref Shared.Components.Camera c) =>
        {
            snapshot.Metadata.CameraPosition = t.Position;
        });

        return snapshot;
    }

    // ─── Load ───

    public bool Load(World world, string slotName)
    {
        try
        {
            var path = GetSlotPath(slotName);
            if (!File.Exists(path))
            {
                Console.WriteLine($"[SAVE] Slot '{slotName}' not found");
                return false;
            }

            var json = File.ReadAllText(path);
            var snapshot = JsonSerializer.Deserialize<WorldSnapshot>(json, _jsonOptions);
            if (snapshot == null) return false;

            RestoreSnapshot(world, snapshot);
            Console.WriteLine($"[SAVE] Loaded {snapshot.Entities.Count} entities from '{slotName}'");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SAVE] ERROR loading '{slotName}': {ex.Message}");
            return false;
        }
    }

    public void RestoreSnapshot(World world, WorldSnapshot snapshot)
    {
        // Note: Caller is responsible for clearing the world if desired
        foreach (var entitySnap in snapshot.Entities)
        {
            // Start with Transform since most entities need it
            if (entitySnap.Components.TryGetValue("Transform", out var transformJson))
            {
                var transform = JsonSerializer.Deserialize<Shared.Components.Transform>(
                    transformJson.GetRawText(), _jsonOptions);

                var entity = world.Create(transform);

                // Add remaining components
                foreach (var kvp in entitySnap.Components)
                {
                    if (kvp.Key == "Transform") continue;
                    if (!_serializableTypes.TryGetValue(kvp.Key, out var compType)) continue;

                    try
                    {
                        var component = JsonSerializer.Deserialize(kvp.Value.GetRawText(), compType, _jsonOptions);
                        if (component != null)
                        {
                            // Use reflection to call world.Add<T>(entity, component)
                            var addMethod = typeof(WorldExtensions).GetMethod("Add")?.MakeGenericMethod(compType);
                            addMethod?.Invoke(null, new object[] { world, entity, component });
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[SAVE] Warning: Failed to restore component '{kvp.Key}': {ex.Message}");
                    }
                }
            }
        }
    }

    // ─── Slot Management ───

    public List<SaveMetadata> GetAllSlots()
    {
        var slots = new List<SaveMetadata>();
        foreach (var file in Directory.GetFiles(_saveDirectory, "*.json"))
        {
            try
            {
                var json = File.ReadAllText(file);
                var snapshot = JsonSerializer.Deserialize<WorldSnapshot>(json, _jsonOptions);
                if (snapshot?.Metadata != null)
                    slots.Add(snapshot.Metadata);
            }
            catch { /* Skip corrupt saves */ }
        }
        return slots.OrderByDescending(s => s.Timestamp).ToList();
    }

    public bool SlotExists(string slotName) => File.Exists(GetSlotPath(slotName));

    public bool DeleteSlot(string slotName)
    {
        var path = GetSlotPath(slotName);
        if (File.Exists(path))
        {
            File.Delete(path);
            Console.WriteLine($"[SAVE] Deleted slot '{slotName}'");
            return true;
        }
        return false;
    }

    public void AutoSave(World world, string sceneName, float playTime)
    {
        Save(world, "autosave", sceneName, playTime);
    }

    public void QuickSave(World world, string sceneName, float playTime)
    {
        Save(world, "quicksave", sceneName, playTime);
    }

    public bool QuickLoad(World world)
    {
        return Load(world, "quicksave");
    }

    private string GetSlotPath(string slotName) =>
        Path.Combine(_saveDirectory, $"{slotName}.json");

    /// <summary>Set custom save directory.</summary>
    public void SetSaveDirectory(string path)
    {
        _saveDirectory = path;
        Directory.CreateDirectory(_saveDirectory);
    }

    // ─── Global State ───

    private readonly Dictionary<string, string> _globalState = new();

    public void SetGlobalState(string key, object value)
    {
        _globalState[key] = JsonSerializer.Serialize(value, _jsonOptions);
    }

    public T? GetGlobalState<T>(string key)
    {
        if (_globalState.TryGetValue(key, out var json))
            return JsonSerializer.Deserialize<T>(json, _jsonOptions);
        return default;
    }
}

// ─────────────────────────────────────────────────
// World Extensions for reflection-based Add
// ─────────────────────────────────────────────────

public static class WorldExtensions
{
    public static bool Has<T>(World world, Entity entity) => world.Has<T>(entity);
    public static T Get<T>(World world, Entity entity) => world.Get<T>(entity);
    public static void Add<T>(World world, Entity entity, T component) => world.Add(entity, component);
}

// ─────────────────────────────────────────────────
// JSON Converters for System.Numerics types
// ─────────────────────────────────────────────────

public class Vector3Converter : JsonConverter<Vector3>
{
    public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Read(); // StartObject
        float x = 0, y = 0, z = 0;
        while (reader.TokenType != JsonTokenType.EndObject)
        {
            var prop = reader.GetString();
            reader.Read();
            switch (prop)
            {
                case "X": x = reader.GetSingle(); break;
                case "Y": y = reader.GetSingle(); break;
                case "Z": z = reader.GetSingle(); break;
            }
            reader.Read();
        }
        return new Vector3(x, y, z);
    }

    public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("X", value.X);
        writer.WriteNumber("Y", value.Y);
        writer.WriteNumber("Z", value.Z);
        writer.WriteEndObject();
    }
}

public class Vector4Converter : JsonConverter<Vector4>
{
    public override Vector4 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Read();
        float x = 0, y = 0, z = 0, w = 0;
        while (reader.TokenType != JsonTokenType.EndObject)
        {
            var prop = reader.GetString();
            reader.Read();
            switch (prop)
            {
                case "X": x = reader.GetSingle(); break;
                case "Y": y = reader.GetSingle(); break;
                case "Z": z = reader.GetSingle(); break;
                case "W": w = reader.GetSingle(); break;
            }
            reader.Read();
        }
        return new Vector4(x, y, z, w);
    }

    public override void Write(Utf8JsonWriter writer, Vector4 value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("X", value.X);
        writer.WriteNumber("Y", value.Y);
        writer.WriteNumber("Z", value.Z);
        writer.WriteNumber("W", value.W);
        writer.WriteEndObject();
    }
}

public class QuaternionConverter : JsonConverter<Quaternion>
{
    public override Quaternion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Read();
        float x = 0, y = 0, z = 0, w = 1;
        while (reader.TokenType != JsonTokenType.EndObject)
        {
            var prop = reader.GetString();
            reader.Read();
            switch (prop)
            {
                case "X": x = reader.GetSingle(); break;
                case "Y": y = reader.GetSingle(); break;
                case "Z": z = reader.GetSingle(); break;
                case "W": w = reader.GetSingle(); break;
            }
            reader.Read();
        }
        return new Quaternion(x, y, z, w);
    }

    public override void Write(Utf8JsonWriter writer, Quaternion value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("X", value.X);
        writer.WriteNumber("Y", value.Y);
        writer.WriteNumber("Z", value.Z);
        writer.WriteNumber("W", value.W);
        writer.WriteEndObject();
    }
}
