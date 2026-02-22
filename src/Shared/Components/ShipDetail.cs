using System.Numerics;
using Arch.Core;

namespace Shared.Components;

/// <summary>
/// Sub-entity that follows a parent ship with a local offset.
/// When IsTurret is true, the entity rotates independently toward the ship's target.
/// </summary>
public struct ShipDetail
{
    public Entity ParentShip;
    public Vector3 LocalOffset; // Offset in ship-local space (Z+ = bow after model rotation)
    public bool IsTurret;       // If true, this detail rotates toward the target
    public float TurretYaw;     // Current turret bearing (radians, relative to ship heading)
    public int BarrelCount;     // Number of gun barrels (for visual)
    public float BarrelLength;  // Length of barrels (for visual)
}
