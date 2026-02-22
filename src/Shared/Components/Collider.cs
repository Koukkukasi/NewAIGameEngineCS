using MemoryPack;
using System.Numerics;

namespace Shared.Components;

public enum ColliderType { Box, Sphere, Capsule, ConvexHull }

[MemoryPackable]
public partial struct Collider
{
    public ColliderType Type;
    public Vector3 Size; // Box: XYZ, Sphere: X=Radius, Capsule: X=Radius, Y=Length
    public string? MeshID; // Used for ConvexHull and Mesh types
    public bool IsTrigger; // If true, collision is detected but no physics blocking 🎭

    public Collider(ColliderType type, Vector3 size, string? meshId = null, bool isTrigger = false)
    {
        Type = type;
        Size = size;
        MeshID = meshId;
        IsTrigger = isTrigger;
    }
}
