// ═══════════════════════════════════════════════════════════════
// Prefab System — Phase 43b
// Reusable entity templates with hierarchical spawning
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Text.Json;
using Arch.Core;

namespace Engine.Scene;

// ─────────────────────────────────────────────────
// Prefab Definition
// ─────────────────────────────────────────────────

public class PrefabDefinition
{
    public string Name { get; set; } = "";
    public string? ModelPath { get; set; }
    public Vector3 Scale { get; set; } = Vector3.One;
    public Dictionary<string, object> Components { get; set; } = new();
    public List<PrefabChild> Children { get; set; } = new();
    public string? MaterialName { get; set; }
    public string? Tags { get; set; }
}

public class PrefabChild
{
    public string PrefabName { get; set; } = "";
    public Vector3 LocalPosition { get; set; }
    public Quaternion LocalRotation { get; set; } = Quaternion.Identity;
    public Vector3 LocalScale { get; set; } = Vector3.One;
}

// ─────────────────────────────────────────────────
// Prefab Library
// ─────────────────────────────────────────────────

public class PrefabLibrary
{
    private readonly Dictionary<string, PrefabDefinition> _prefabs = new();
    private World? _world;
    private SceneGraphSystem? _sceneGraph;

    public static PrefabLibrary Instance { get; } = new();

    public void Initialize(World world, SceneGraphSystem sceneGraph)
    {
        _world = world;
        _sceneGraph = sceneGraph;
        RegisterDefaults();
    }

    private void RegisterDefaults()
    {
        // ─── Tank Prefabs ───
        Register(new PrefabDefinition
        {
            Name = "tank_tiger",
            ModelPath = "Assets/Models/tank_tiger_i_hull.glb",
            Scale = new Vector3(10),
            MaterialName = "tank_hull_axis",
            Children = {
                new PrefabChild { PrefabName = "tank_turret_tiger", LocalPosition = new(0, 1.2f, -0.5f) },
                new PrefabChild { PrefabName = "tank_track_left", LocalPosition = new(-1.8f, 0, 0) },
                new PrefabChild { PrefabName = "tank_track_right", LocalPosition = new(1.8f, 0, 0) },
            }
        });

        Register(new PrefabDefinition
        {
            Name = "tank_turret_tiger",
            ModelPath = "Assets/Models/tank_tiger_i_turret.glb",
            Scale = Vector3.One,
            MaterialName = "tank_hull_axis",
        });

        Register(new PrefabDefinition
        {
            Name = "tank_track_left",
            ModelPath = "Assets/Models/tank_tiger_i_track.glb",
            Scale = Vector3.One,
            MaterialName = "tank_track",
        });

        Register(new PrefabDefinition { Name = "tank_track_right", ModelPath = "Assets/Models/tank_tiger_i_track.glb", Scale = Vector3.One, MaterialName = "tank_track" });

        // ─── Building Prefabs ───
        Register(new PrefabDefinition { Name = "building_village", ModelPath = "Assets/Models/building_village_1f.glb", Scale = new(6), MaterialName = "stone" });
        Register(new PrefabDefinition { Name = "building_urban", ModelPath = "Assets/Models/building_urban_1f.glb", Scale = new(6), MaterialName = "concrete" });
        Register(new PrefabDefinition { Name = "building_ruins", ModelPath = "Assets/Models/building_ruins_1f.glb", Scale = new(5), MaterialName = "stone" });

        // ─── Fortification Prefabs ───
        Register(new PrefabDefinition { Name = "bunker", ModelPath = "Assets/Models/bunker.glb", Scale = new(6), MaterialName = "concrete" });
        Register(new PrefabDefinition { Name = "pillbox", ModelPath = "Assets/Models/pillbox.glb", Scale = new(4), MaterialName = "concrete" });
        Register(new PrefabDefinition { Name = "trench", ModelPath = "Assets/Models/trench.glb", Scale = new(4), MaterialName = "earth" });
        Register(new PrefabDefinition { Name = "sandbag_wall", ModelPath = "Assets/Models/sandbag_wall.glb", Scale = new(3), MaterialName = "sand" });

        // ─── Environment Prefabs ───
        Register(new PrefabDefinition { Name = "tree_oak", ModelPath = "Assets/Models/env_tree_oak.glb", Scale = new(10), MaterialName = "bark" });
        Register(new PrefabDefinition { Name = "tree_pine", ModelPath = "Assets/Models/env_tree_pine.glb", Scale = new(10), MaterialName = "bark" });
        Register(new PrefabDefinition { Name = "boulder", ModelPath = "Assets/Models/env_boulder.glb", Scale = new(3), MaterialName = "stone" });
        Register(new PrefabDefinition { Name = "wreck", ModelPath = "Assets/Models/env_wreck.glb", Scale = new(5), MaterialName = "rust" });

        Console.WriteLine($"[PREFAB] Library initialized — {_prefabs.Count} prefabs");
    }

    public void Register(PrefabDefinition prefab)
    {
        _prefabs[prefab.Name] = prefab;
    }

    public PrefabDefinition? Get(string name)
    {
        return _prefabs.TryGetValue(name, out var p) ? p : null;
    }

    /// <summary>Instantiate a prefab at position, creating entities + children.</summary>
    public Entity? Instantiate(string prefabName, Vector3 position, Quaternion? rotation = null)
    {
        if (_world == null || _sceneGraph == null) return null;
        var prefab = Get(prefabName);
        if (prefab == null)
        {
            Console.WriteLine($"[PREFAB] Unknown: {prefabName}");
            return null;
        }

        return SpawnRecursive(prefab, position, rotation ?? Quaternion.Identity, null);
    }

    private Entity SpawnRecursive(PrefabDefinition prefab, Vector3 position, Quaternion rotation, Entity? parent)
    {
        // Create entity with Transform + ModelComponent
        var entity = _world!.Create(
            new Shared.Components.Transform(position) { Rotation = rotation, Scale = prefab.Scale },
            new Shared.Components.ModelComponent(prefab.ModelPath ?? "", System.Numerics.Vector4.One)
        );

        // Attach to parent if applicable
        if (parent.HasValue)
            _sceneGraph!.Attach(entity, parent.Value, position);

        // Spawn children
        foreach (var childDef in prefab.Children)
        {
            var childPrefab = Get(childDef.PrefabName);
            if (childPrefab == null) continue;

            SpawnRecursive(childPrefab, childDef.LocalPosition, childDef.LocalRotation, entity);
        }

        return entity;
    }

    /// <summary>Load prefabs from JSON file.</summary>
    public void LoadFromJson(string path)
    {
        if (!System.IO.File.Exists(path)) return;
        try
        {
            var json = System.IO.File.ReadAllText(path);
            var prefabs = JsonSerializer.Deserialize<List<PrefabDefinition>>(json);
            if (prefabs != null)
            {
                foreach (var p in prefabs) Register(p);
                Console.WriteLine($"[PREFAB] Loaded {prefabs.Count} prefabs from {path}");
            }
        }
        catch (Exception ex) { Console.WriteLine($"[PREFAB] Load error: {ex.Message}"); }
    }

    /// <summary>Save all prefabs to JSON.</summary>
    public void SaveToJson(string path)
    {
        var json = JsonSerializer.Serialize(_prefabs.Values.ToList(), new JsonSerializerOptions { WriteIndented = true });
        System.IO.File.WriteAllText(path, json);
    }

    public IEnumerable<string> GetAllNames() => _prefabs.Keys;
    public int Count => _prefabs.Count;
}
