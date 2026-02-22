using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Arch.Core;
using Shared.Components;

namespace Engine.Editor;

/// <summary>
/// Runtime map editor. Provides entity placement, terrain brushes, and scene save/load.
/// Integrates with the existing SceneFile format.
/// </summary>
public class MapEditor
{
    private readonly World _world;
    
    // Editor state
    public bool IsActive { get; set; }
    public EditorMode Mode { get; set; } = EditorMode.Select;
    public EditorTool Tool { get; set; } = EditorTool.Place;
    
    // Selection
    public Entity? SelectedEntity { get; set; }
    public Vector3 CursorWorldPos { get; set; }
    
    // Placement
    public string PlacementPrefab { get; set; } = "tank";
    public float PlacementRotation { get; set; }
    public float PlacementScale { get; set; } = 1f;
    
    // Terrain brush
    public float BrushRadius { get; set; } = 10f;
    public float BrushStrength { get; set; } = 5f;
    public TerrainBrush BrushType { get; set; } = TerrainBrush.Raise;
    
    // Gizmo state
    public TransformAxis ActiveAxis { get; set; } = TransformAxis.None;
    public bool IsDragging { get; set; }
    private Vector3 _dragStartPos;
    
    // Undo stack
    private readonly Stack<EditorAction> _undoStack = new(64);
    private readonly Stack<EditorAction> _redoStack = new(64);
    
    // Entity palette
    public readonly List<string> Palette = new()
    {
        "tank", "at_gun", "building_village_1f", "building_village_2f",
        "building_urban_1f", "building_ruins_1f", "bunker", "pillbox",
        "sandbag_wall", "barbed_wire", "tank_trap", "trench",
        "oak_tree", "pine_tree", "boulder", "wreck"
    };
    
    public MapEditor(World world)
    {
        _world = world;
    }
    
    // ═══════════════════════════════════════════════════
    // ENTITY OPERATIONS
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Place a new entity at the cursor position.
    /// </summary>
    public Entity PlaceEntity(string prefab, Vector3 position, float rotation = 0)
    {
        var entity = _world.Create(
            new Transform
            {
                Position = position,
                Rotation = Quaternion.CreateFromYawPitchRoll(rotation, 0, 0),
                Scale = Vector3.One * PlacementScale
            },
            new ModelComponent { ModelPath = $"assets/models/{prefab}.glb" }
        );
        
        _undoStack.Push(new EditorAction
        {
            Type = ActionType.Create,
            EntityId = entity.Id,
            Position = position,
            PrefabName = prefab
        });
        _redoStack.Clear();
        
        Console.WriteLine($"[MapEditor] Placed {prefab} at {position}");
        return entity;
    }
    
    /// <summary>
    /// Delete the selected entity.
    /// </summary>
    public void DeleteSelected()
    {
        if (SelectedEntity == null) return;
        var entity = SelectedEntity.Value;
        
        if (_world.IsAlive(entity) && _world.Has<Transform>(entity))
        {
            var pos = _world.Get<Transform>(entity).Position;
            _undoStack.Push(new EditorAction
            {
                Type = ActionType.Delete,
                EntityId = entity.Id,
                Position = pos
            });
            
            _world.Destroy(entity);
            SelectedEntity = null;
            Console.WriteLine("[MapEditor] Deleted entity");
        }
    }
    
    /// <summary>
    /// Move the selected entity to a new position.
    /// </summary>
    public void MoveSelected(Vector3 newPosition)
    {
        if (SelectedEntity == null) return;
        var entity = SelectedEntity.Value;
        
        if (_world.IsAlive(entity) && _world.Has<Transform>(entity))
        {
            ref var transform = ref _world.Get<Transform>(entity);
            var oldPos = transform.Position;
            transform.Position = newPosition;
            
            _undoStack.Push(new EditorAction
            {
                Type = ActionType.Move,
                EntityId = entity.Id,
                Position = oldPos,
                NewPosition = newPosition
            });
        }
    }
    
    /// <summary>
    /// Rotate the selected entity.
    /// </summary>
    public void RotateSelected(float yawDegrees)
    {
        if (SelectedEntity == null) return;
        var entity = SelectedEntity.Value;
        
        if (_world.IsAlive(entity) && _world.Has<Transform>(entity))
        {
            ref var transform = ref _world.Get<Transform>(entity);
            transform.Rotation *= Quaternion.CreateFromYawPitchRoll(
                yawDegrees * MathF.PI / 180f, 0, 0);
        }
    }
    
    /// <summary>
    /// Scale the selected entity.
    /// </summary>
    public void ScaleSelected(float factor)
    {
        if (SelectedEntity == null) return;
        var entity = SelectedEntity.Value;
        
        if (_world.IsAlive(entity) && _world.Has<Transform>(entity))
        {
            ref var transform = ref _world.Get<Transform>(entity);
            transform.Scale *= factor;
        }
    }
    
    // ═══════════════════════════════════════════════════
    // TERRAIN BRUSHES
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Apply terrain brush at world position.
    /// </summary>
    public void ApplyBrush(float[,] heightmap, float tileSize, float originOffset, float dt)
    {
        int w = heightmap.GetLength(0);
        int d = heightmap.GetLength(1);
        
        int cx = (int)((CursorWorldPos.X - originOffset) / tileSize);
        int cz = (int)((CursorWorldPos.Z - originOffset) / tileSize);
        int brushCells = (int)(BrushRadius / tileSize) + 1;
        
        for (int z = cz - brushCells; z <= cz + brushCells; z++)
        {
            for (int x = cx - brushCells; x <= cx + brushCells; x++)
            {
                if (x < 0 || x >= w || z < 0 || z >= d) continue;
                
                float dist = MathF.Sqrt(
                    MathF.Pow((x - cx) * tileSize, 2) +
                    MathF.Pow((z - cz) * tileSize, 2));
                if (dist > BrushRadius) continue;
                
                // Smooth falloff
                float strength = (1f - dist / BrushRadius) * BrushStrength * dt;
                
                switch (BrushType)
                {
                    case TerrainBrush.Raise:
                        heightmap[x, z] += strength;
                        break;
                    case TerrainBrush.Lower:
                        heightmap[x, z] -= strength;
                        break;
                    case TerrainBrush.Smooth:
                        float avg = GetNeighborAverage(heightmap, x, z, w, d);
                        heightmap[x, z] += (avg - heightmap[x, z]) * strength * 0.5f;
                        break;
                    case TerrainBrush.Flatten:
                        heightmap[x, z] += (heightmap[cx, cz] - heightmap[x, z]) * strength * 0.3f;
                        break;
                }
            }
        }
    }
    
    private static float GetNeighborAverage(float[,] h, int x, int z, int w, int d)
    {
        float sum = 0; int count = 0;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, nz = z + dz;
                if (nx >= 0 && nx < w && nz >= 0 && nz < d)
                { sum += h[nx, nz]; count++; }
            }
        return count > 0 ? sum / count : h[x, z];
    }
    
    // ═══════════════════════════════════════════════════
    // UNDO / REDO
    // ═══════════════════════════════════════════════════
    
    public void Undo()
    {
        if (_undoStack.Count == 0) return;
        var action = _undoStack.Pop();
        _redoStack.Push(action);
        
        switch (action.Type)
        {
            case ActionType.Move:
                // Find entity and move back
                var query = new QueryDescription().WithAll<Transform>();
                _world.Query(in query, (Entity e, ref Transform t) =>
                {
                    if (e.Id == action.EntityId)
                        t.Position = action.Position;
                });
                break;
        }
        Console.WriteLine($"[MapEditor] Undo: {action.Type}");
    }
    
    public void Redo()
    {
        if (_redoStack.Count == 0) return;
        var action = _redoStack.Pop();
        _undoStack.Push(action);
        Console.WriteLine($"[MapEditor] Redo: {action.Type}");
    }
    
    // ═══════════════════════════════════════════════════
    // SAVE / LOAD
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Save current scene to JSON (SceneFile format).
    /// </summary>
    public void SaveScene(string path)
    {
        var entities = new List<object>();
        var query = new QueryDescription().WithAll<Transform, ModelComponent>();
        
        _world.Query(in query, (ref Transform transform, ref ModelComponent model) =>
        {
            entities.Add(new
            {
                prefab = Path.GetFileNameWithoutExtension(model.ModelPath),
                position = new[] { transform.Position.X, transform.Position.Y, transform.Position.Z },
                rotation = new[] { transform.Rotation.X, transform.Rotation.Y, transform.Rotation.Z, transform.Rotation.W },
                scale = new[] { transform.Scale.X, transform.Scale.Y, transform.Scale.Z }
            });
        });
        
        var scene = new { version = 2, entities };
        var json = JsonSerializer.Serialize(scene, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
        Console.WriteLine($"[MapEditor] Saved {entities.Count} entities to {path}");
    }
    
    /// <summary>
    /// Pick the entity nearest to a screen ray.
    /// </summary>
    public Entity? PickEntity(Vector3 rayOrigin, Vector3 rayDir, float maxDist = 500f)
    {
        Entity? closest = null;
        float closestDist = maxDist;
        
        var query = new QueryDescription().WithAll<Transform>();
        _world.Query(in query, (Entity entity, ref Transform transform) =>
        {
            // Simple sphere test against entity position
            var toEntity = transform.Position - rayOrigin;
            float proj = Vector3.Dot(toEntity, rayDir);
            if (proj < 0) return;
            
            var closestPoint = rayOrigin + rayDir * proj;
            float dist = Vector3.Distance(closestPoint, transform.Position);
            float radius = transform.Scale.Length() * 2f;
            
            if (dist < radius && proj < closestDist)
            {
                closest = entity;
                closestDist = proj;
            }
        });
        
        SelectedEntity = closest;
        return closest;
    }
}

// ═══════════════════════════════════════════════════
// ENUMS & DATA
// ═══════════════════════════════════════════════════

public enum EditorMode { Select, Place, Terrain, Paint }
public enum EditorTool { Place, Move, Rotate, Scale, Delete }
public enum TerrainBrush { Raise, Lower, Smooth, Flatten }
public enum TransformAxis { None, X, Y, Z, XZ }

public struct EditorAction
{
    public ActionType Type;
    public int EntityId;
    public Vector3 Position;
    public Vector3 NewPosition;
    public string? PrefabName;
}

public enum ActionType { Create, Delete, Move, Rotate, Scale }
