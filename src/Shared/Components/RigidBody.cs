using MemoryPack;
using BepuPhysics;

namespace Shared.Components;

public enum BodyType { Dynamic, Static, Kinematic }

[MemoryPackable]
public partial struct RigidBody
{
    public BodyType Type;
    public float Mass;
    
    [MemoryPackIgnore] public BodyHandle Handle;
    [MemoryPackIgnore] public StaticHandle StaticHandle;
    [MemoryPackIgnore] public bool IsCreated;
    public System.Numerics.Vector3 InitialVelocity; // New field for spawn velocity
    public System.Numerics.Vector3 InitialAngularVelocity; // For "Majestic Tumble"

    public RigidBody(BodyType type, float mass = 1f)
    {
        Type = type;
        Mass = mass;
        IsCreated = false;
        Handle = new BepuPhysics.BodyHandle(-1);
        StaticHandle = new BepuPhysics.StaticHandle(-1);
        InitialVelocity = System.Numerics.Vector3.Zero;
        InitialAngularVelocity = System.Numerics.Vector3.Zero;
        StuckFrames = 0;
    }

    public int StuckFrames;
}
