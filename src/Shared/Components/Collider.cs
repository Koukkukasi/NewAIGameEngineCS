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

    public Collider(ColliderType type, Vector3 size, string? meshId = null)
    {
        Type = type;
        Size = size;
        MeshID = meshId;
    }
}
