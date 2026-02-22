// ═══════════════════════════════════════════════════════════════
// Entity Inspector — Phase 45
// Runtime entity browser/editor for debugging
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Reflection;
using Arch.Core;

namespace Engine.DevTools;

// ─────────────────────────────────────────────────
// Inspector Data Structures
// ─────────────────────────────────────────────────

public class InspectorEntityInfo
{
    public Entity Entity { get; set; }
    public string Label { get; set; } = "";
    public List<InspectorComponentInfo> Components { get; set; } = new();
    public bool IsExpanded { get; set; } = false;
}

public class InspectorComponentInfo
{
    public string TypeName { get; set; } = "";
    public Type ComponentType { get; set; } = typeof(object);
    public List<InspectorFieldInfo> Fields { get; set; } = new();
    public bool IsExpanded { get; set; } = true;
}

// InspectorFieldInfo is defined in InGameInspector.cs — reused here

// ─────────────────────────────────────────────────
// Entity Inspector
// ─────────────────────────────────────────────────

public class EntityInspector
{
    private World? _world;
    private bool _isVisible = false;
    private Entity _selectedEntity;
    private string _searchFilter = "";
    private string _componentFilter = "";
    private readonly List<InspectorEntityInfo> _entityList = new();
    private int _scrollOffset = 0;
    private readonly int _maxVisibleEntities = 30;
    private float _refreshTimer = 0;
    private const float RefreshInterval = 0.5f;  // Refresh entity list every 0.5s

    // ─── Known component types for reflection ───
    private static readonly Type[] KnownComponents = {
        typeof(Shared.Components.Transform),
        typeof(Shared.Components.Health),
        typeof(Shared.Components.Faction),
        typeof(Shared.Components.MeshRenderer),
        typeof(Shared.Components.ModelComponent),
    };

    public bool IsVisible => _isVisible;
    public Entity SelectedEntity => _selectedEntity;
    public int EntityCount => _entityList.Count;

    public static EntityInspector Instance { get; } = new();

    public void Initialize(World world)
    {
        _world = world;
        Console.WriteLine("[INSPECTOR] Entity inspector initialized (F3 to toggle)");
    }

    public void Toggle() => _isVisible = !_isVisible;
    public void Show() => _isVisible = true;
    public void Hide() => _isVisible = false;

    // ─── Update ───

    public void Update(float dt)
    {
        if (!_isVisible || _world == null) return;

        _refreshTimer += dt;
        if (_refreshTimer >= RefreshInterval)
        {
            _refreshTimer = 0;
            RefreshEntityList();
        }
    }

    private void RefreshEntityList()
    {
        _entityList.Clear();
        int count = 0;

        // Query all entities with Transform (most common)
        var query = new QueryDescription().WithAll<Shared.Components.Transform>();
        _world!.Query(query, (Entity entity, ref Shared.Components.Transform transform) =>
        {
            if (count >= 1000) return;  // Cap for performance

            string label = $"Entity {entity.Id}";

            // Try to find a distinguishing component for the label
            if (_world.Has<Shared.Components.TankComponent>(entity))
            {
                var tc = _world.Get<Shared.Components.TankComponent>(entity);
                label = $"🚙 {tc.Type} (P{tc.PlatoonId})";
            }
            else if (_world.Has<Shared.Components.ModelComponent>(entity))
            {
                var mc = _world.Get<Shared.Components.ModelComponent>(entity);
                label = $"📦 {System.IO.Path.GetFileNameWithoutExtension(mc.ModelPath)}";
            }
            else if (_world.Has<Shared.Components.Camera>(entity))
            {
                label = "📷 Camera";
            }
            else if (_world.Has<Shared.Components.MeshRenderer>(entity))
            {
                var mr = _world.Get<Shared.Components.MeshRenderer>(entity);
                label = $"🔷 {mr.MeshId}";
            }

            // Apply search filter
            if (!string.IsNullOrEmpty(_searchFilter))
            {
                if (!label.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            var info = new InspectorEntityInfo
            {
                Entity = entity,
                Label = label,
            };

            // Inspect components if this is the selected entity
            if (entity == _selectedEntity)
            {
                info.IsExpanded = true;
                info.Components = InspectComponents(entity);
            }

            _entityList.Add(info);
            count++;
        });
    }

    private List<InspectorComponentInfo> InspectComponents(Entity entity)
    {
        var components = new List<InspectorComponentInfo>();

        // Use reflection to check known component types
        foreach (var compType in KnownComponents)
        {
            try
            {
                // Use Arch's Has<T> via reflection
                var hasMethod = typeof(WorldQueryExtensions).GetMethod("Has")?.MakeGenericMethod(compType);
                if (hasMethod != null)
                {
                    var has = (bool?) hasMethod.Invoke(null, new object[] { _world!, entity });
                    if (has == true)
                    {
                        var compInfo = new InspectorComponentInfo
                        {
                            TypeName = compType.Name,
                            ComponentType = compType,
                        };

                        // Get component value and reflect fields
                        var getMethod = typeof(WorldQueryExtensions).GetMethod("Get")?.MakeGenericMethod(compType);
                        if (getMethod != null)
                        {
                            var compValue = getMethod.Invoke(null, new object[] { _world!, entity });
                            if (compValue != null)
                            {
                                foreach (var field in compType.GetFields(BindingFlags.Public | BindingFlags.Instance))
                                {
                                    compInfo.Fields.Add(new InspectorFieldInfo
                                    {
                                        Name = field.Name,
                                        TypeName = field.FieldType.Name,
                                        Value = field.GetValue(compValue)?.ToString() ?? "null",
                                        FieldRef = field,
                                        IsEditable = !field.IsInitOnly,
                                    });
                                }
                                foreach (var prop in compType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                                {
                                    compInfo.Fields.Add(new InspectorFieldInfo
                                    {
                                        Name = prop.Name,
                                        TypeName = prop.PropertyType.Name,
                                        Value = prop.GetValue(compValue)?.ToString() ?? "null",
                                        IsEditable = prop.CanWrite,
                                    });
                                }
                            }
                        }

                        components.Add(compInfo);
                    }
                }
            }
            catch { /* Skip inaccessible components */ }
        }

        return components;
    }

    // ─── Selection ───

    public void Select(Entity entity)
    {
        _selectedEntity = entity;
        RefreshEntityList();
    }

    public void Deselect()
    {
        _selectedEntity = Entity.Null;
    }

    public void SelectNext()
    {
        if (_entityList.Count == 0) return;
        var currentIdx = _entityList.FindIndex(e => e.Entity == _selectedEntity);
        var nextIdx = (currentIdx + 1) % _entityList.Count;
        _selectedEntity = _entityList[nextIdx].Entity;
    }

    public void SelectPrevious()
    {
        if (_entityList.Count == 0) return;
        var currentIdx = _entityList.FindIndex(e => e.Entity == _selectedEntity);
        var prevIdx = currentIdx <= 0 ? _entityList.Count - 1 : currentIdx - 1;
        _selectedEntity = _entityList[prevIdx].Entity;
    }

    // ─── Entity Operations ───

    public Entity? CloneSelected()
    {
        if (_world == null || _selectedEntity == Entity.Null) return null;
        if (!_world.IsAlive(_selectedEntity)) return null;

        // Clone with Transform offset
        if (_world.Has<Shared.Components.Transform>(_selectedEntity))
        {
            var t = _world.Get<Shared.Components.Transform>(_selectedEntity);
            var newPos = t.Position + new Vector3(5, 0, 0);  // Offset clone

            if (_world.Has<Shared.Components.ModelComponent>(_selectedEntity))
            {
                var mc = _world.Get<Shared.Components.ModelComponent>(_selectedEntity);
                var clone = _world.Create(
                    new Shared.Components.Transform(newPos) { Rotation = t.Rotation, Scale = t.Scale },
                    new Shared.Components.ModelComponent(mc.ModelPath, mc.Color));
                Console.WriteLine($"[INSPECTOR] Cloned entity {_selectedEntity.Id} → {clone.Id}");
                return clone;
            }
        }
        return null;
    }

    public void DestroySelected()
    {
        if (_world == null || _selectedEntity == Entity.Null) return;
        if (!_world.IsAlive(_selectedEntity)) return;

        Console.WriteLine($"[INSPECTOR] Destroyed entity {_selectedEntity.Id}");
        _world.Destroy(_selectedEntity);
        _selectedEntity = Entity.Null;
        RefreshEntityList();
    }

    // ─── Render Data ───

    public IReadOnlyList<InspectorEntityInfo> GetVisibleEntities()
    {
        int start = Math.Clamp(_scrollOffset, 0, Math.Max(0, _entityList.Count - _maxVisibleEntities));
        int end = Math.Min(start + _maxVisibleEntities, _entityList.Count);
        return _entityList.GetRange(start, end - start);
    }

    public void SetSearchFilter(string filter) => _searchFilter = filter;
    public void SetComponentFilter(string filter) => _componentFilter = filter;
    public void ScrollUp() => _scrollOffset = Math.Max(0, _scrollOffset - 1);
    public void ScrollDown() => _scrollOffset = Math.Min(_entityList.Count - 1, _scrollOffset + 1);
}

// ─────────────────────────────────────────────────
// World query helpers for dynamic Has/Get via reflection
// ─────────────────────────────────────────────────
public static class WorldQueryExtensions
{
    public static bool Has<T>(World world, Entity entity) => world.Has<T>(entity);
    public static T Get<T>(World world, Entity entity) => world.Get<T>(entity);
}
