using Arch.Core;
using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Visual turret barrel entity that follows its parent tank and rotates with TurretYaw.
/// </summary>
public struct TurretBarrel
{
    public Entity ParentTank;
    public Vector3 LocalOffset;   // Offset from parent tank center (turret mount point)
    public float BarrelLength;    // Length of the barrel for visual representation
}
