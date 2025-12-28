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
    
    private QueryDescription _bodyQuery = new QueryDescription().WithAll<Transform, RigidBody, Collider>();

    public PhysicsSystem(World world)
    {
        _world = world;
        _bufferPool = new BufferPool();
        _threadDispatcher = new ThreadDispatcher(Math.Max(1, Environment.ProcessorCount - 1));
        
        _simulation = Simulation.Create(
            _bufferPool, 
            new NarrowPhaseCallbacks(), 
            new PoseIntegratorCallbacks(new Vector3(0, -10, 0)), 
            new SolveDescription(8, 1));
    }

    public void Update(float dt)
    {
        // 1. Sync Entities -> Physics (Creation only for now, assume manual transform updates don't teleport bodies every frame unless we add a flag)
        _world.Query(in _bodyQuery, (ref Transform t, ref RigidBody b, ref Collider c) =>
        {
            if (!b.IsCreated)
            {
                CreateBody(ref t, ref b, ref c);
                b.IsCreated = true;
            }
        });

        // 2. Step Simulation
        _simulation.Timestep(dt, _threadDispatcher);

        // 3. Sync Physics -> Entities
        _world.Query(in _bodyQuery, (ref Transform t, ref RigidBody b) =>
        {
            if (b.IsCreated && b.Type == BodyType.Dynamic)
            {
                var bodyRef = _simulation.Bodies.GetBodyReference(b.Handle);
                t.Position = bodyRef.Pose.Position;
                t.Rotation = bodyRef.Pose.Orientation;
            }
        });
    }

    private void CreateBody(ref Transform t, ref RigidBody b, ref Collider c)
    {
        // Create Shape
        BepuPhysics.Collidables.TypedIndex shapeIndex = default;
        BodyInertia inertia = default;
        
        if (c.Type == ColliderType.Box)
        {
            var box = new BepuPhysics.Collidables.Box(c.Size.X, c.Size.Y, c.Size.Z);
            shapeIndex = _simulation.Shapes.Add(box);
            if (b.Type == BodyType.Dynamic) inertia = box.ComputeInertia(b.Mass);
        }
        else if (c.Type == ColliderType.Sphere)
        {
            var sphere = new BepuPhysics.Collidables.Sphere(c.Size.X);
            shapeIndex = _simulation.Shapes.Add(sphere);
            if (b.Type == BodyType.Dynamic) inertia = sphere.ComputeInertia(b.Mass);
        }
        else if (c.Type == ColliderType.Capsule)
        {
            var capsule = new BepuPhysics.Collidables.Capsule(c.Size.X, c.Size.Y); // Radius, Length
            shapeIndex = _simulation.Shapes.Add(capsule);
            if (b.Type == BodyType.Dynamic) inertia = capsule.ComputeInertia(b.Mass);
        }
        else if (c.Type == ColliderType.ConvexHull && !string.IsNullOrEmpty(c.MeshID))
        {
            // Retrieve vertex data from ModelLoader (We need a way to access the raw data)
            // For now, assume we have access to the cached vertices in Engine/Rendering
            var vertices = Engine.Rendering.ModelCache.GetVertexData(c.MeshID);
            if (vertices != null)
            {
                var hull = PhysicsShapeLoader.CreateConvexHull(vertices, _bufferPool);
                shapeIndex = _simulation.Shapes.Add(hull);
                if (b.Type == BodyType.Dynamic) inertia = hull.ComputeInertia(b.Mass);
            }
        }

        // Create Body description
        var pose = new RigidPose(t.Position, t.Rotation);
        
        if (b.Type == BodyType.Dynamic)
        {
            // Bepu 2.4 requires ContinuousDetection. Using Discrete.
            var collidable = new BepuPhysics.Collidables.CollidableDescription(shapeIndex, 0.1f, ContinuousDetection.Discrete);
            var desc = BodyDescription.CreateDynamic(pose, inertia, collidable, new BodyActivityDescription(0.01f));
            desc.Velocity.Linear = b.InitialVelocity; // Apply Initial Velocity
            b.Handle = _simulation.Bodies.Add(desc);
        }
        else
        {
            var desc = new StaticDescription(pose, shapeIndex, ContinuousDetection.Discrete);
            b.StaticHandle = _simulation.Statics.Add(desc);
        }
    }

    public void SetLinearVelocity(BodyHandle handle, Vector3 velocity)
    {
        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            bodyRef.Velocity.Linear = velocity;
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

    public void SetPose(BodyHandle handle, Vector3 position, Quaternion rotation)
    {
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

    public void WakeUp(BodyHandle handle)
    {
        if (_simulation.Bodies.BodyExists(handle))
        {
            var bodyRef = _simulation.Bodies.GetBodyReference(handle);
            bodyRef.Awake = true;
        }
    }

    public void Dispose()
    {
        _simulation.Dispose();
        _bufferPool.Clear();
        _threadDispatcher.Dispose();
    }
}
