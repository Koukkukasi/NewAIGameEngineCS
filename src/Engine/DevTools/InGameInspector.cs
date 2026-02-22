using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Arch.Core;

namespace Engine.DevTools;

/// <summary>
/// In-game entity inspector for debugging ECS components at runtime.
/// Provides hierarchical view of entities, components, and values.
/// </summary>
public class InGameInspector
{
    // Singleton
    private static InGameInspector? _instance;
    public static InGameInspector Instance => _instance ??= new InGameInspector();
    
    // State
    public bool IsVisible { get; set; } = false;
    public Entity? SelectedEntity { get; set; }
    public World? World { get; set; }
    
    // UI Configuration
    public float PanelWidth { get; set; } = 400f;
    public float PanelHeight { get; set; } = 600f;
    public Vector2 PanelPosition { get; set; } = new Vector2(10, 100);
    
    // Filters
    public string EntityFilter { get; set; } = "";
    public string ComponentFilter { get; set; } = "";
    public bool ShowOnlySelected { get; set; } = false;
    
    // Cache
    private readonly List<EntityInfo> _entityCache = new();
    private readonly Dictionary<Entity, List<ComponentInfo>> _componentCache = new();
    private float _cacheRefreshTimer = 0;
    private const float CACHE_REFRESH_INTERVAL = 0.5f;
    
    /// <summary>
    /// Toggle inspector visibility (bind to hotkey, e.g. F12).
    /// </summary>
    public void Toggle() => IsVisible = !IsVisible;
    
    /// <summary>
    /// Update cache and handle input.
    /// </summary>
    public void Update(float deltaTime)
    {
        if (!IsVisible || World == null) return;
        
        _cacheRefreshTimer += deltaTime;
        if (_cacheRefreshTimer >= CACHE_REFRESH_INTERVAL)
        {
            RefreshCache();
            _cacheRefreshTimer = 0;
        }
    }
    
    private void RefreshCache()
    {
        if (World == null) return;
        
        _entityCache.Clear();
        
        var query = new QueryDescription();
        World.Query(in query, (Entity entity) =>
        {
            var info = new EntityInfo
            {
                Entity = entity,
                Id = entity.Id,
                ComponentCount = GetComponentCount(entity),
                Name = TryGetEntityName(entity)
            };
            
            // Apply filter
            if (string.IsNullOrEmpty(EntityFilter) || 
                info.Name.Contains(EntityFilter, StringComparison.OrdinalIgnoreCase) ||
                info.Id.ToString().Contains(EntityFilter))
            {
                _entityCache.Add(info);
            }
        });
        
        // Sort by ID
        _entityCache.Sort((a, b) => a.Id.CompareTo(b.Id));
    }
    
    private int GetComponentCount(Entity entity)
    {
        // Estimate based on archetype - actual implementation would query archetype
        return 5; // Placeholder
    }
    
    private string TryGetEntityName(Entity entity)
    {
        if (World == null) return $"Entity_{entity.Id}";
        
        // Try to get meaningful name from components
        try
        {
            if (World.Has<Shared.Components.Player>(entity))
            {
                var player = World.Get<Shared.Components.Player>(entity);
                return $"Player_{player.Name}";
            }
            if (World.Has<Shared.Components.Enemy>(entity))
                return $"Enemy_{entity.Id}";
            if (World.Has<Shared.Components.VoidCrystal>(entity))
            {
                var crystal = World.Get<Shared.Components.VoidCrystal>(entity);
                return $"Crystal_Team{crystal.TeamId}";
            }
            if (World.Has<Shared.Components.Projectile>(entity))
                return $"Projectile_{entity.Id}";
        }
        catch { }
        
        return $"Entity_{entity.Id}";
    }
    
    /// <summary>
    /// Get component data for selected entity.
    /// </summary>
    public List<ComponentInfo> GetSelectedComponents()
    {
        if (SelectedEntity == null || World == null)
            return new List<ComponentInfo>();
        
        var entity = SelectedEntity.Value;
        
        if (!_componentCache.TryGetValue(entity, out var components))
        {
            components = InspectEntityComponents(entity);
            _componentCache[entity] = components;
        }
        
        return components;
    }
    
    private List<ComponentInfo> InspectEntityComponents(Entity entity)
    {
        var result = new List<ComponentInfo>();
        if (World == null) return result;
        
        // Common game components to inspect
        TryAddComponent<Shared.Components.Transform>(entity, result);
        TryAddComponent<Shared.Components.Health>(entity, result);
        TryAddComponent<Shared.Components.Player>(entity, result);
        TryAddComponent<Shared.Components.Enemy>(entity, result);
        TryAddComponent<Shared.Components.Faction>(entity, result);
        TryAddComponent<Shared.Components.Projectile>(entity, result);
        TryAddComponent<Shared.Components.VoidCrystal>(entity, result);
        
        return result;
    }
    
    private void TryAddComponent<T>(Entity entity, List<ComponentInfo> result) where T : struct
    {
        if (World == null || !World.Has<T>(entity)) return;
        
        var component = World.Get<T>(entity);
        var info = new ComponentInfo
        {
            Name = typeof(T).Name,
            TypeName = typeof(T).FullName ?? typeof(T).Name,
            Fields = new List<InspectorFieldInfo>()
        };
        
        // Inspect all public fields
        foreach (var field in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var value = field.GetValue(component);
            info.Fields.Add(new InspectorFieldInfo
            {
                Name = field.Name,
                TypeName = field.FieldType.Name,
                Value = FormatValue(value),
                IsEditable = IsEditableType(field.FieldType)
            });
        }
        
        // Inspect all public properties
        foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead) continue;
            try
            {
                var value = prop.GetValue(component);
                info.Fields.Add(new InspectorFieldInfo
                {
                    Name = prop.Name,
                    TypeName = prop.PropertyType.Name,
                    Value = FormatValue(value),
                    IsEditable = false // Properties not directly editable
                });
            }
            catch { }
        }
        
        result.Add(info);
    }
    
    private string FormatValue(object? value)
    {
        if (value == null) return "null";
        
        return value switch
        {
            Vector3 v3 => $"({v3.X:F2}, {v3.Y:F2}, {v3.Z:F2})",
            Vector2 v2 => $"({v2.X:F2}, {v2.Y:F2})",
            Quaternion q => $"({q.X:F2}, {q.Y:F2}, {q.Z:F2}, {q.W:F2})",
            float f => f.ToString("F3"),
            double d => d.ToString("F3"),
            bool b => b ? "true" : "false",
            Enum e => e.ToString(),
            _ => value.ToString() ?? "?"
        };
    }
    
    private bool IsEditableType(Type type)
    {
        return type == typeof(float) ||
               type == typeof(int) ||
               type == typeof(bool) ||
               type == typeof(string) ||
               type == typeof(Vector3) ||
               type == typeof(Vector2);
    }
    
    /// <summary>
    /// Get entity list for UI rendering.
    /// </summary>
    public IReadOnlyList<EntityInfo> GetEntityList() => _entityCache;
    
    /// <summary>
    /// Select entity by clicking in world.
    /// </summary>
    public void SelectEntityAtPosition(Vector3 worldPosition, float radius = 2f)
    {
        if (World == null) return;
        
        Entity? closest = null;
        float closestDist = float.MaxValue;
        
        var query = new QueryDescription().WithAll<Shared.Components.Transform>();
        World.Query(in query, (Entity entity, ref Shared.Components.Transform transform) =>
        {
            float dist = Vector3.Distance(transform.Position, worldPosition);
            if (dist < radius && dist < closestDist)
            {
                closestDist = dist;
                closest = entity;
            }
        });
        
        SelectedEntity = closest;
        
        if (closest != null)
            _componentCache.Remove(closest.Value); // Force refresh
    }
    
    /// <summary>
    /// Generate debug text output.
    /// </summary>
    public string GetDebugText()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("=== IN-GAME INSPECTOR ===");
        sb.AppendLine($"Entities: {_entityCache.Count}");
        
        if (SelectedEntity != null)
        {
            sb.AppendLine($"\nSELECTED: {TryGetEntityName(SelectedEntity.Value)}");
            foreach (var comp in GetSelectedComponents())
            {
                sb.AppendLine($"  [{comp.Name}]");
                foreach (var field in comp.Fields)
                {
                    sb.AppendLine($"    {field.Name}: {field.Value}");
                }
            }
        }
        
        return sb.ToString();
    }
}

public class EntityInfo
{
    public Entity Entity { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int ComponentCount { get; set; }
}

public class ComponentInfo
{
    public string Name { get; set; } = "";
    public string TypeName { get; set; } = "";
    public List<InspectorFieldInfo> Fields { get; set; } = new();
}

public class InspectorFieldInfo
{
    public string Name { get; set; } = "";
    public string TypeName { get; set; } = "";
    public string Value { get; set; } = "";
    public bool IsEditable { get; set; }
    public FieldInfo? FieldRef { get; set; }
}
