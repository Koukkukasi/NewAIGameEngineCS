using Arch.Core;
using System.Numerics;

namespace Shared.Components;

public struct CameraFollow
{
    public Entity Target;
    public Vector3 Offset;      // Camera relative to Pivot
    public Vector3 PivotOffset; // Pivot relative to TargetEntity
    public float SmoothSpeed;   // 0 = panic snap, 1 = smooth
}
