// ═══════════════════════════════════════════════════════════════
// Scene Graph — Phase 43a
// Parent-child transform hierarchy with dirty-flag optimization
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using Arch.Core;

namespace Engine.Scene;

// ─────────────────────────────────────────────────
// Components
// ─────────────────────────────────────────────────

/// <summary>Local transform relative to parent. World = Parent.World * Local.</summary>
public struct LocalTransform
{
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public bool IsDirty;

    public LocalTransform(Vector3 pos)
    {
        Position = pos;
        Rotation = Quaternion.Identity;
        Scale = Vector3.One;
        IsDirty = true;
    }

    public LocalTransform(Vector3 pos, Quaternion rot, Vector3 scale)
    {
        Position = pos;
        Rotation = rot;
        Scale = scale;
        IsDirty = true;
    }

    public Matrix4x4 ToMatrix()
    {
        return Matrix4x4.CreateScale(Scale) *
               Matrix4x4.CreateFromQuaternion(Rotation) *
               Matrix4x4.CreateTranslation(Position);
    }
}

/// <summary>Reference to parent entity.</summary>
public struct Parent
{
    public Entity Value;
    public Parent(Entity parent) { Value = parent; }
}

/// <summary>List of child entities.</summary>
public struct Children
{
    public List<Entity> List;
    public int Count => List?.Count ?? 0;

    public Children() { List = new List<Entity>(); }

    public void Add(Entity child)
    {
        List ??= new List<Entity>();
        if (!List.Contains(child))
            List.Add(child);
    }

    public void Remove(Entity child)
    {
        List?.Remove(child);
    }
}

/// <summary>Cached world transform (computed by SceneGraphSystem).</summary>
public struct WorldTransform
{
    public Matrix4x4 Matrix;
    public Vector3 WorldPosition;
    public Quaternion WorldRotation;
    public Vector3 WorldScale;

    public static WorldTransform Identity => new()
    {
        Matrix = Matrix4x4.Identity,
        WorldPosition = Vector3.Zero,
        WorldRotation = Quaternion.Identity,
        WorldScale = Vector3.One,
    };
}

// ─────────────────────────────────────────────────
// Scene Graph System
// ─────────────────────────────────────────────────

public class SceneGraphSystem
{
    private readonly World _world;

    public SceneGraphSystem(World world)
    {
        _world = world;
    }

    /// <summary>Attach a child entity to a parent. Sets up Parent/Children/LocalTransform/WorldTransform.</summary>
    public void Attach(Entity child, Entity parent, Vector3 localPosition = default)
    {
        // Ensure parent has Children component
        if (!_world.Has<Children>(parent))
            _world.Add(parent, new Children());

        ref var children = ref _world.Get<Children>(parent);
        children.Add(child);

        // Set child's parent and local transform
        if (_world.Has<Parent>(child))
            _world.Set(child, new Parent(parent));
        else
            _world.Add(child, new Parent(parent));

        if (!_world.Has<LocalTransform>(child))
            _world.Add(child, new LocalTransform(localPosition));

        if (!_world.Has<WorldTransform>(child))
            _world.Add(child, WorldTransform.Identity);
    }

    /// <summary>Detach a child from its parent.</summary>
    public void Detach(Entity child)
    {
        if (!_world.Has<Parent>(child)) return;

        var parent = _world.Get<Parent>(child).Value;
        if (_world.Has<Children>(parent))
        {
            ref var children = ref _world.Get<Children>(parent);
            children.Remove(child);
        }

        _world.Remove<Parent>(child);
    }

    /// <summary>Update world transforms for all entities in the hierarchy.</summary>
    public void Update()
    {
        // Process root entities (have Children but no Parent)
        var rootQuery = new QueryDescription().WithAll<Children, WorldTransform>().WithNone<Parent>();
        _world.Query(rootQuery, (Entity entity, ref Children children, ref WorldTransform wt) =>
        {
            // Root world transform = identity or from Transform component
            if (_world.Has<Shared.Components.Transform>(entity))
            {
                var t = _world.Get<Shared.Components.Transform>(entity);
                wt.WorldPosition = t.Position;
                wt.WorldRotation = t.Rotation;
                wt.WorldScale = t.Scale;
                wt.Matrix = Matrix4x4.CreateScale(t.Scale) *
                            Matrix4x4.CreateFromQuaternion(t.Rotation) *
                            Matrix4x4.CreateTranslation(t.Position);
            }

            // Recurse into children
            if (children.List != null)
            {
                foreach (var child in children.List)
                    UpdateChild(child, wt.Matrix);
            }
        });
    }

    private void UpdateChild(Entity entity, Matrix4x4 parentMatrix)
    {
        if (!_world.IsAlive(entity)) return;
        if (!_world.Has<LocalTransform>(entity) || !_world.Has<WorldTransform>(entity)) return;

        ref var local = ref _world.Get<LocalTransform>(entity);
        ref var world = ref _world.Get<WorldTransform>(entity);

        var localMatrix = local.ToMatrix();
        world.Matrix = localMatrix * parentMatrix;

        // Decompose world matrix
        Matrix4x4.Decompose(world.Matrix, out var scale, out var rot, out var pos);
        world.WorldPosition = pos;
        world.WorldRotation = rot;
        world.WorldScale = scale;

        local.IsDirty = false;

        // Recurse into this entity's children
        if (_world.Has<Children>(entity))
        {
            var children = _world.Get<Children>(entity);
            if (children.List != null)
            {
                foreach (var child in children.List)
                    UpdateChild(child, world.Matrix);
            }
        }
    }

    /// <summary>Destroy an entity and all its children recursively.</summary>
    public void DestroyHierarchy(Entity entity)
    {
        if (!_world.IsAlive(entity)) return;

        if (_world.Has<Children>(entity))
        {
            var children = _world.Get<Children>(entity);
            if (children.List != null)
            {
                foreach (var child in children.List.ToArray())
                    DestroyHierarchy(child);
            }
        }

        Detach(entity);
        _world.Destroy(entity);
    }

    /// <summary>Find all root entities (no parent).</summary>
    public List<Entity> GetRoots()
    {
        var roots = new List<Entity>();
        var query = new QueryDescription().WithAll<Children>().WithNone<Parent>();
        _world.Query(query, (Entity e) => roots.Add(e));
        return roots;
    }
}
