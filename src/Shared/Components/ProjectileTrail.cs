using System.Numerics;
using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct ProjectileTrail
{
    public Vector4 StartColor;
    public float MaxLifetime;

    public ProjectileTrail(Vector4 startColor, float maxLifetime = 0.5f)
    {
        StartColor = startColor;
        MaxLifetime = maxLifetime;
    }
}
