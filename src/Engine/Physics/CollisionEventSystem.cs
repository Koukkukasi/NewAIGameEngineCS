// ═══════════════════════════════════════════════════════════════
// Collision Event System — Phase 47
// Overlap detection, trigger volumes, and collision event dispatch
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Core;

namespace Engine.Physics;

// ─────────────────────────────────────────────────
// Trigger Volume Component
// ─────────────────────────────────────────────────

public struct TriggerVolume
{
    public TriggerShape Shape;
    public float Radius;           // For sphere triggers
    public Vector3 HalfExtents;    // For box triggers
    public string Tag;             // Identifier: "damage_zone", "pickup_area", "spawn_zone", etc.
    public bool IsActive;
    public int LayerMask;          // Bitfield for collision layers

    public TriggerVolume(float radius, string tag = "")
    {
        Shape = TriggerShape.Sphere;
        Radius = radius;
        HalfExtents = new Vector3(radius);
        Tag = tag;
        IsActive = true;
        LayerMask = -1; // All layers
    }

    public TriggerVolume(Vector3 halfExtents, string tag = "")
    {
        Shape = TriggerShape.Box;
        Radius = halfExtents.Length();
        HalfExtents = halfExtents;
        Tag = tag;
        IsActive = true;
        LayerMask = -1;
    }
}

public enum TriggerShape { Sphere, Box }

// ─────────────────────────────────────────────────
// Collision Listener Component (opt-in)
// ─────────────────────────────────────────────────

public struct CollisionListener
{
    public CollisionLayer Layer;
    public CollisionLayer CollidesWith;

    public CollisionListener(CollisionLayer layer = CollisionLayer.Default, CollisionLayer collidesWith = CollisionLayer.All)
    {
        Layer = layer;
        CollidesWith = collidesWith;
    }
}

[Flags]
public enum CollisionLayer
{
    None       = 0,
    Default    = 1 << 0,
    Player     = 1 << 1,
    Enemy      = 1 << 2,
    Projectile = 1 << 3,
    Terrain    = 1 << 4,
    Trigger    = 1 << 5,
    Vehicle    = 1 << 6,
    Pickup     = 1 << 7,
    All        = ~0,
}

// ─────────────────────────────────────────────────
// Contact Pair Tracking
// ─────────────────────────────────────────────────

internal struct ContactPair : IEquatable<ContactPair>
{
    public int EntityIdA;
    public int EntityIdB;

    public ContactPair(int a, int b)
    {
        // Always store smaller ID first for consistent hashing
        EntityIdA = Math.Min(a, b);
        EntityIdB = Math.Max(a, b);
    }

    public bool Equals(ContactPair other) => EntityIdA == other.EntityIdA && EntityIdB == other.EntityIdB;
    public override int GetHashCode() => HashCode.Combine(EntityIdA, EntityIdB);
    public override bool Equals(object? obj) => obj is ContactPair cp && Equals(cp);
}

// ─────────────────────────────────────────────────
// Collision Event System
// ─────────────────────────────────────────────────

public class CollisionEventSystem
{
    private readonly World _world;
    private readonly HashSet<ContactPair> _activeContacts = new();
    private readonly HashSet<ContactPair> _currentFrameContacts = new();
    private readonly List<ContactPair> _toRemove = new();
    private float _updateTimer = 0;
    private const float UpdateInterval = 0.05f;  // 20Hz overlap checks (not every frame)

    // Stats
    public int ActiveContactCount => _activeContacts.Count;
    public int TriggerCount { get; private set; } = 0;

    public CollisionEventSystem(World world)
    {
        _world = world;
        Console.WriteLine("[COLLISION] Collision event system initialized");
    }

    public void Update(float dt)
    {
        _updateTimer += dt;
        if (_updateTimer < UpdateInterval) return;
        _updateTimer = 0;

        _currentFrameContacts.Clear();
        TriggerCount = 0;

        // Pass 1: Check trigger volume overlaps
        CheckTriggerOverlaps();

        // Pass 2: Check entity-entity proximity collisions (for entities with CollisionListener)
        CheckProximityCollisions();

        // Pass 3: Detect Enter/Exit transitions
        DispatchPhaseTransitions();
    }

    // ─── Trigger Volume Overlaps ───

    private void CheckTriggerOverlaps()
    {
        var triggerQuery = new QueryDescription().WithAll<Transform, TriggerVolume>();
        var entityQuery = new QueryDescription().WithAll<Transform>();

        // Collect all triggers
        var triggers = new List<(Entity entity, Transform transform, TriggerVolume trigger)>();
        _world.Query(triggerQuery, (Entity entity, ref Transform t, ref TriggerVolume tv) =>
        {
            if (tv.IsActive)
            {
                triggers.Add((entity, t, tv));
                TriggerCount++;
            }
        });

        // Test each trigger against all entities
        foreach (var (trigEntity, trigTransform, trigger) in triggers)
        {
            _world.Query(entityQuery, (Entity other, ref Transform otherT) =>
            {
                if (other == trigEntity) return;  // Don't self-collide

                bool overlaps = trigger.Shape switch
                {
                    TriggerShape.Sphere => SphereOverlap(trigTransform.Position, trigger.Radius, otherT.Position),
                    TriggerShape.Box => BoxOverlap(trigTransform.Position, trigger.HalfExtents, otherT.Position),
                    _ => false,
                };

                if (overlaps)
                {
                    var pair = new ContactPair(trigEntity.Id, other.Id);
                    _currentFrameContacts.Add(pair);

                    if (!_activeContacts.Contains(pair))
                    {
                        // New overlap — Enter
                        EventBus.Publish(new TriggerEnterEvent(trigEntity, other, trigger.Tag));
                        EventBus.Publish(new CollisionEvent(
                            trigEntity, other,
                            otherT.Position, Vector3.UnitY, 0f,
                            CollisionPhase.Enter));
                    }
                }
            });
        }
    }

    // ─── Proximity Collisions (for entities with CollisionListener) ───

    private void CheckProximityCollisions()
    {
        var query = new QueryDescription().WithAll<Transform, CollisionListener>();

        var listeners = new List<(Entity entity, Transform transform, CollisionListener listener)>();
        _world.Query(query, (Entity entity, ref Transform t, ref CollisionListener cl) =>
        {
            listeners.Add((entity, t, cl));
        });

        // O(n²) but capped — only collision listeners participate
        for (int i = 0; i < listeners.Count; i++)
        {
            for (int j = i + 1; j < listeners.Count; j++)
            {
                var a = listeners[i];
                var b = listeners[j];

                // Check layer compatibility
                if ((a.listener.Layer & b.listener.CollidesWith) == 0 &&
                    (b.listener.Layer & a.listener.CollidesWith) == 0)
                    continue;

                // Simple sphere overlap using entity scale as radius
                float radiusA = MathF.Max(a.transform.Scale.X, MathF.Max(a.transform.Scale.Y, a.transform.Scale.Z)) * 0.5f;
                float radiusB = MathF.Max(b.transform.Scale.X, MathF.Max(b.transform.Scale.Y, b.transform.Scale.Z)) * 0.5f;

                if (SphereOverlap(a.transform.Position, radiusA + radiusB, b.transform.Position))
                {
                    var pair = new ContactPair(a.entity.Id, b.entity.Id);
                    _currentFrameContacts.Add(pair);

                    if (!_activeContacts.Contains(pair))
                    {
                        var midpoint = (a.transform.Position + b.transform.Position) * 0.5f;
                        var normal = Vector3.Normalize(b.transform.Position - a.transform.Position);
                        var dist = Vector3.Distance(a.transform.Position, b.transform.Position);

                        EventBus.Publish(new CollisionEvent(
                            a.entity, b.entity,
                            midpoint, normal,
                            (radiusA + radiusB) - dist,
                            CollisionPhase.Enter));
                    }
                }
            }
        }
    }

    // ─── Phase Transitions ───

    private void DispatchPhaseTransitions()
    {
        // Detect exits: contacts that existed last frame but not this frame
        _toRemove.Clear();
        foreach (var pair in _activeContacts)
        {
            if (!_currentFrameContacts.Contains(pair))
            {
                _toRemove.Add(pair);

                // Fire exit event
                EventBus.Publish(new CollisionEvent(
                    default, default,  // Entities may no longer exist
                    Vector3.Zero, Vector3.UnitY, 0f,
                    CollisionPhase.Exit));
            }
        }

        foreach (var pair in _toRemove)
            _activeContacts.Remove(pair);

        // Detect stays and register enters
        foreach (var pair in _currentFrameContacts)
        {
            if (_activeContacts.Contains(pair))
            {
                // Already active — Stay phase (no event — too noisy)
            }
            else
            {
                // New contact — register
                _activeContacts.Add(pair);
            }
        }
    }

    // ─── Geometry Helpers ───

    private static bool SphereOverlap(Vector3 center, float radius, Vector3 point)
    {
        return Vector3.DistanceSquared(center, point) <= radius * radius;
    }

    private static bool BoxOverlap(Vector3 boxCenter, Vector3 halfExtents, Vector3 point)
    {
        var d = Vector3.Abs(point - boxCenter);
        return d.X <= halfExtents.X && d.Y <= halfExtents.Y && d.Z <= halfExtents.Z;
    }

    // ─── Utility ───

    /// <summary>Check if a point is inside any trigger volume with the given tag.</summary>
    public bool IsInsideTrigger(Vector3 point, string tag = "")
    {
        bool inside = false;
        var query = new QueryDescription().WithAll<Transform, TriggerVolume>();

        _world.Query(query, (ref Transform t, ref TriggerVolume tv) =>
        {
            if (!tv.IsActive) return;
            if (!string.IsNullOrEmpty(tag) && tv.Tag != tag) return;

            bool overlap = tv.Shape switch
            {
                TriggerShape.Sphere => SphereOverlap(t.Position, tv.Radius, point),
                TriggerShape.Box => BoxOverlap(t.Position, tv.HalfExtents, point),
                _ => false,
            };

            if (overlap) inside = true;
        });

        return inside;
    }

    /// <summary>Create a damage zone trigger that automatically damages entities inside.</summary>
    public Entity CreateDamageZone(Vector3 position, float radius, float damagePerSecond, string tag = "damage_zone")
    {
        var entity = _world.Create(
            new Transform(position),
            new TriggerVolume(radius, tag),
            new DamageZone { DamagePerSecond = damagePerSecond, Radius = radius }
        );
        return entity;
    }
}

// ─────────────────────────────────────────────────
// Damage Zone Component
// ─────────────────────────────────────────────────

public struct DamageZone
{
    public float DamagePerSecond;
    public float Radius;
    public float Duration;         // 0 = permanent
    public float TimeAlive;
    public bool AffectsPlayer;
    public bool AffectsEnemies;

    public DamageZone()
    {
        DamagePerSecond = 10f;
        Radius = 5f;
        Duration = 0;
        TimeAlive = 0;
        AffectsPlayer = true;
        AffectsEnemies = true;
    }
}
