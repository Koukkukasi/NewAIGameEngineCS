using Arch.Core;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities;
using BepuUtilities.Memory;
using Engine.Physics;
using Shared.Components;
using System.Numerics;

namespace Engine.ECS.Systems;

public class PhysicsSystem : IDisposable, ISystem
{
    private World _world;
    private Simulation _simulation;
    private BufferPool _bufferPool;
    private ThreadDispatcher _threadDispatcher;
    private System.Collections.Generic.HashSet<StaticHandle> _diamondHandles = new();
    private System.Collections.Generic.Dictionary<int, Entity> _handleToEntity = new();
    private System.Collections.Generic.Dictionary<int, Entity> _staticToEntity = new();
    
    private QueryDescription _bodyQuery = new QueryDescription().WithAll<Transform, RigidBody, Collider>();

    public PhysicsSystem(World world)
    {
        _world = world;
        _bufferPool = new BufferPool();
        _threadDispatcher = new ThreadDispatcher(Math.Max(1, Environment.ProcessorCount - 1));
        
        // Maritime mode: zero gravity (ships float). Tank mode: normal gravity.
        bool isNaval = GameEngine.Instance?.IsMaritimeMode == true;
        var gravity = isNaval ? Vector3.Zero : new Vector3(0, -10, 0);
        
        _simulation = Simulation.Create(
            _bufferPool, 
            new NarrowPhaseCallbacks(), 
            new PoseIntegratorCallbacks(gravity, 0.15f, 0.15f),
            new SolveDescription(8, 1));
    }

    public void Update(float dt)
    {
        // 1. Sync Entities -> Physics
        _world.Query(in _bodyQuery, (Entity e, ref Transform t, ref RigidBody b, ref Collider c) =>
        {
            if (!b.IsCreated)
            {
                CreateBody(e, ref t, ref b, ref c);
                b.IsCreated = true;
            }
        });

        // 2. Step Simulation
        _simulation.Timestep(dt, null); // Reverting to single-threaded for stability during NaN debugging 🛡️

        // 3. Sync Physics -> Entities
        _world.Query(in _bodyQuery, (Entity e, ref Transform t, ref RigidBody b) =>
        {
            if (b.IsCreated && (b.Type == BodyType.Dynamic || b.Type == BodyType.Kinematic) && _simulation.Bodies.BodyExists(b.Handle))
            {
                // Skip projectiles ENTIRELY — they use manual movement in ProjectileSystem
                if (_world.Has<Projectile>(e)) return;

                // Skip tanks — they use manual movement in TankMovementSystem
                if (_world.Has<TankComponent>(e)) return;

                var bodyRef = _simulation.Bodies.GetBodyReference(b.Handle);
                Vector3 pos = bodyRef.Pose.Position;
                Quaternion rot = bodyRef.Pose.Orientation;

                // --- 🛡️ SHIP WATERLINE CLAMP (unconditional) ---
                if (_world.Has<ShipComponent>(e))
                {
                    var shipComp = _world.Get<ShipComponent>(e);
                    float desiredY = shipComp.IsSubmerged ? -5.0f : 0.0f;
                    // ALWAYS force Y and kill vertical velocity — gravity fights us every frame
                    pos.Y = desiredY;
                    bodyRef.Pose.Position = pos;
                    bodyRef.Velocity.Linear.Y = 0;

                    // Force Ships Upright (Lock Pitch/Roll)
                    float yaw = MathF.Atan2(2.0f * (rot.Y * rot.W + rot.X * rot.Z), 1.0f - 2.0f * (rot.X * rot.X + rot.Y * rot.Y));
                    rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
                    bodyRef.Pose.Orientation = rot;
                }

                // CRITICAL STABILITY CHECK 🛡️
                if (float.IsFinite(pos.X) && float.IsFinite(pos.Y) && float.IsFinite(pos.Z) &&
                    float.IsFinite(rot.X) && float.IsFinite(rot.Y) && float.IsFinite(rot.Z) && float.IsFinite(rot.W))
                {
                    t.Position = pos;
                    t.Rotation = rot;
                    b.InitialVelocity = bodyRef.Velocity.Linear;
                }
                else
                {
                    Console.WriteLine($"[Physics] WARNING: Detected NaN/Inf in Body {b.Handle.Value}. Emergency Rescue.");
                    Vector3 currentSafe = Engine.Services.MapCreator.GetNearestSafeSpot(pos);
                    bodyRef.Pose.Position = currentSafe;
                    bodyRef.Pose.Orientation = Quaternion.Identity;
                    bodyRef.Velocity.Linear = Vector3.Zero;
                    bodyRef.Velocity.Angular = Vector3.Zero;
                    bodyRef.Awake = true;
                }
            }
        });
    }

    private void CreateBody(Entity e, ref Transform t, ref RigidBody b, ref Collider c)
    {
        // Create Shape
        BepuPhysics.Collidables.TypedIndex shapeIndex = default;
        bool shapeCreated = false;
        BodyInertia inertia = default;
        
        if (c.Type == ColliderType.Box)
        {
            var box = new BepuPhysics.Collidables.Box(Math.Max(0.1f, c.Size.X), Math.Max(0.1f, c.Size.Y), Math.Max(0.1f, c.Size.Z));
            shapeIndex = _simulation.Shapes.Add(box);
            if (b.Type == BodyType.Dynamic) inertia = box.ComputeInertia(b.Mass);
            shapeCreated = true;
        }
        else if (c.Type == ColliderType.Sphere)
        {
            var sphere = new BepuPhysics.Collidables.Sphere(Math.Max(0.1f, c.Size.X));
            shapeIndex = _simulation.Shapes.Add(sphere);
            if (b.Type == BodyType.Dynamic) inertia = sphere.ComputeInertia(b.Mass);
            shapeCreated = true;
        }
        else if (c.Type == ColliderType.Capsule)
        {
            var capsule = new BepuPhysics.Collidables.Capsule(Math.Max(0.1f, c.Size.X), Math.Max(0.1f, c.Size.Y)); // Radius, Length
            shapeIndex = _simulation.Shapes.Add(capsule);
            if (b.Type == BodyType.Dynamic) inertia = capsule.ComputeInertia(b.Mass);
            shapeCreated = true;
        }
        else if (c.Type == ColliderType.ConvexHull && !string.IsNullOrEmpty(c.MeshID))
        {
            var vertices = Engine.Rendering.ModelCache.GetVertexData(c.MeshID);
            if (vertices != null)
            {
                var hull = PhysicsShapeLoader.CreateConvexHull(vertices, _bufferPool);
                shapeIndex = _simulation.Shapes.Add(hull);
                if (b.Type == BodyType.Dynamic) inertia = hull.ComputeInertia(b.Mass);
                shapeCreated = true;
            }
        }

        if (!shapeCreated) return; // Guard against invalid shapes 🛡️

        // Create Body description
        var pose = new RigidPose(t.Position, t.Rotation);
        
        if (b.Type == BodyType.Dynamic || b.Type == BodyType.Kinematic)
        {
            // Bepu 2.4: Using Passive for stability. 🛡️
            // TODO: continuous detection for projectiles needs proper syntax check
            var collidable = new BepuPhysics.Collidables.CollidableDescription(shapeIndex, 0.1f, ContinuousDetection.Passive);
            
            BodyDescription desc;
            if (b.Type == BodyType.Dynamic)
            {
                desc = BodyDescription.CreateDynamic(pose, inertia, collidable, new BodyActivityDescription(0.01f));
            }
            else // Kinematic 👻
            {
                desc = BodyDescription.CreateKinematic(pose, collidable, new BodyActivityDescription(0.01f));
            }

            desc.Velocity.Linear = b.InitialVelocity; // Apply Initial Velocity
            desc.Velocity.Angular = b.InitialAngularVelocity; // Apply Initial Angular Velocity
            b.Handle = _simulation.Bodies.Add(desc);
            _handleToEntity[b.Handle.Value] = e;
        }
        else
        {
            var desc = new StaticDescription(pose, shapeIndex, ContinuousDetection.Discrete);
            b.StaticHandle = _simulation.Statics.Add(desc);
            _staticToEntity[b.StaticHandle.Value] = e;
        }
    }

    public void SetLinearVelocity(BodyHandle handle, Vector3 velocity)
    {
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y) || !float.IsFinite(velocity.Z)) 
        {
            Console.WriteLine($"[Physics] BLOCKING NaN Linear Velocity for Body {handle.Value}");
            return;
        }

        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            bodyRef.Velocity.Linear = velocity;
            bodyRef.Awake = true;
        }
    }

    public void SetAngularVelocity(BodyHandle handle, Vector3 velocity)
    {
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y) || !float.IsFinite(velocity.Z)) return;

        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            bodyRef.Velocity.Angular = velocity;
            bodyRef.Awake = true;
        }
    }

    public Vector3 GetLinearVelocity(BodyHandle handle)
    {
        if (_simulation.Bodies.BodyExists(handle))
        {
            return _simulation.Bodies.GetBodyReference(handle).Velocity.Linear;
        }
        return Vector3.Zero;
    }

    public bool BodyExists(BodyHandle handle)
    {
        return _simulation.Bodies.BodyExists(handle);
    }

    public Vector3 GetPosition(BodyHandle handle)
    {
        if (_simulation.Bodies.BodyExists(handle))
        {
            return _simulation.Bodies.GetBodyReference(handle).Pose.Position;
        }
        return Vector3.Zero;
    }

    public void ApplyImpulse(BodyHandle handle, Vector3 impulse)
    {
        if (!float.IsFinite(impulse.X) || !float.IsFinite(impulse.Y) || !float.IsFinite(impulse.Z))
        {
            Console.WriteLine($"[Physics] BLOCKING NaN Impulse for Body {handle.Value}");
            return;
        }

        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            bodyRef.ApplyLinearImpulse(impulse);
            bodyRef.Awake = true;
        }
    }

    public void SetPose(BodyHandle handle, Vector3 position, Quaternion rotation)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return;
        if (!float.IsFinite(rotation.X) || !float.IsFinite(rotation.Y) || !float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W)) return;

        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            var pose = bodyRef.Pose;
            pose.Position = position;
            pose.Orientation = rotation;
            bodyRef.Pose = pose;
            bodyRef.Awake = true;
        }
    }

    public void SetStaticPose(StaticHandle handle, Vector3 position, Quaternion rotation)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return;
        if (!float.IsFinite(rotation.X) || !float.IsFinite(rotation.Y) || !float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W)) return;

        if (_simulation.Statics.StaticExists(handle))
        {
            _simulation.Statics.GetDescription(handle, out var description);
            description.Pose.Position = position;
            description.Pose.Orientation = rotation;
            _simulation.Statics.ApplyDescription(handle, description);
        }
    }

    public void WakeUp(BodyHandle handle)
    {
        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            bodyRef.Awake = true;
        }
    }

    public void RemoveBody(BodyHandle handle)
    {
        if (_simulation.Bodies.BodyExists(handle))
        {
            _simulation.Bodies.Remove(handle);
            _handleToEntity.Remove(handle.Value);
        }
    }

    public void RemoveStatic(StaticHandle handle)
    {
        if (_simulation.Statics.StaticExists(handle))
        {
            _simulation.Statics.Remove(handle);
            _staticToEntity.Remove(handle.Value);
        }
    }

    public (float T, Entity HitEntity, Vector3 Normal) RaycastEntity(Vector3 origin, Vector3 direction, float maxLength, Entity ignore, int additionalIgnoreId = -1)
    {
        // --- NaN/Inf GUARD 🛡️ ---
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y) || !float.IsFinite(origin.Z) ||
            !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || !float.IsFinite(direction.Z) ||
            !float.IsFinite(maxLength))
        {
            return (float.MaxValue, Entity.Null, Vector3.Zero);
        }

        try
        {
            var hitHandler = new EntityRayHitHandler(this, ignore, additionalIgnoreId);
            _simulation.RayCast(origin, direction, maxLength, ref hitHandler);
            
            Entity hitEntity = Entity.Null;
            if (hitHandler.T <= maxLength)
            {
                if (hitHandler.HitCollidable.Mobility == CollidableMobility.Dynamic)
                {
                    _handleToEntity.TryGetValue(hitHandler.HitCollidable.BodyHandle.Value, out hitEntity);
                }
                else
                {
                    _staticToEntity.TryGetValue(hitHandler.HitCollidable.StaticHandle.Value, out hitEntity);
                }
            }

            return (hitHandler.T, hitEntity, hitHandler.Normal);
        }
        catch
        {
            // Silently handle physics access errors (stale handles, etc) 🛡️
            return (float.MaxValue, Entity.Null, Vector3.Zero);
        }
    }

    public (float T, bool IsDiamond) Raycast(Vector3 origin, Vector3 direction, float maxLength)
    {
        // --- NaN/Inf GUARD 🛡️ ---
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y) || !float.IsFinite(origin.Z) ||
            !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || !float.IsFinite(direction.Z) ||
            !float.IsFinite(maxLength))
        {
            return (maxLength, false);
        }

        var hitHandler = new SimpleRayHitHandler(this);
        _simulation.RayCast(origin, direction, maxLength, ref hitHandler);
        
        bool isDiamond = false;
        if (hitHandler.T < maxLength)
        {
            if (hitHandler.HitCollidable.Mobility == CollidableMobility.Static)
            {
                isDiamond = _diamondHandles.Contains(hitHandler.HitCollidable.StaticHandle);
            }
        }

        return (hitHandler.T < maxLength ? hitHandler.T : maxLength, isDiamond);
    }

    struct SimpleRayHitHandler : IRayHitHandler
    {
        public float T;
        public CollidableReference HitCollidable;
        private PhysicsSystem _system;

        public SimpleRayHitHandler(PhysicsSystem system) 
        { 
            _system = system;
            T = float.MaxValue; 
            HitCollidable = default;
        }

        public bool AllowTest(CollidableReference collidable) => true;
        public bool AllowTest(CollidableReference collidable, int childIndex) => true;
        public void OnRayHit(in BepuPhysics.Trees.RayData ray, ref float maximumT, float t, in Vector3 normal, CollidableReference collidable, int childIndex)
        {
            if (t < T) 
            {
                T = t;
                HitCollidable = collidable;
            }
            if (t < maximumT) maximumT = t;
        }
    }

    struct EntityRayHitHandler : IRayHitHandler
    {
        public float T;
        public CollidableReference HitCollidable;
        public Vector3 Normal;
        private PhysicsSystem _system;
        private Entity _ignore;
        private int _additionalIgnoreId;

        public EntityRayHitHandler(PhysicsSystem system, Entity ignore, int additionalIgnoreId = -1) 
        { 
            T = float.MaxValue; 
            HitCollidable = default;
            Normal = Vector3.Zero;
            _system = system;
            _ignore = ignore;
            _additionalIgnoreId = additionalIgnoreId;
        }

        public bool AllowTest(CollidableReference collidable) 
        {
            Entity testEntity = Entity.Null;
            if (collidable.Mobility == CollidableMobility.Dynamic || collidable.Mobility == CollidableMobility.Kinematic)
                _system._handleToEntity.TryGetValue(collidable.BodyHandle.Value, out testEntity);
            else if (collidable.Mobility == CollidableMobility.Static)
                _system._staticToEntity.TryGetValue(collidable.StaticHandle.Value, out testEntity);
            
            if (testEntity == Entity.Null) return true;
            return testEntity.Id != _ignore.Id && testEntity.Id != _additionalIgnoreId;
        }

        public bool AllowTest(CollidableReference collidable, int childIndex) => true;
        public void OnRayHit(in BepuPhysics.Trees.RayData ray, ref float maximumT, float t, in Vector3 normal, CollidableReference collidable, int childIndex)
        {
            if (t < T) 
            {
                T = t;
                HitCollidable = collidable;
                Normal = normal;
            }
            if (t < maximumT) maximumT = t;
        }
    }

    public void RegisterDiamond(StaticHandle handle) => _diamondHandles.Add(handle);
    public void UnregisterDiamond(StaticHandle handle) => _diamondHandles.Remove(handle);

    public void Clear()
    {
        _simulation.Dispose();
        _simulation = Simulation.Create(
            _bufferPool, 
            new NarrowPhaseCallbacks(), 
            new PoseIntegratorCallbacks(new Vector3(0, -10, 0), 0.15f, 0.15f), // FIXED: 0.15 for natural gravity 🛡️🏎️⚡
            new SolveDescription(8, 1));
        _diamondHandles.Clear();
        _handleToEntity.Clear();
        _staticToEntity.Clear();
    }

    public void Dispose()
    {
        _simulation.Dispose();
        _bufferPool.Clear();
        _threadDispatcher.Dispose();
    }
}
