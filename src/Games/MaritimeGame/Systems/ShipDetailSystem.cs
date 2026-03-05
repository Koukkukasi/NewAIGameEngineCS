using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems;

/// <summary>
/// Updates ShipDetail entities to follow their parent ship with local offset.
/// Turret details additionally rotate toward the parent ship's target.
/// </summary>
public class ShipDetailSystem : ISystem
{
    private World _world;
    private readonly QueryDescription _detailQuery;
    private const float TURRET_TURN_SPEED = 0.8f; // Radians per second

    public ShipDetailSystem(World world)
    {
        _world = world;
        _detailQuery = new QueryDescription().WithAll<ShipDetail, Transform, MeshRenderer>();
    }

    public void Update(float dt)
    {
        var query = _detailQuery;
        _world.Query(in query, (Entity e, ref ShipDetail detail, ref Transform t, ref MeshRenderer mr) =>
        {
            if (detail.ParentShip == Entity.Null || !_world.IsAlive(detail.ParentShip)) 
            {
                // Parent died — mark for cleanup
                if (_world.Has<Lifetime>(e))
                {
                    var lt = _world.Get<Lifetime>(e);
                    lt.RemainingSeconds = 0;
                    _world.Set(e, lt);
                }
                else
                {
                    _world.Add(e, new Lifetime(0));
                }
                return;
            }

            ref var parentT = ref _world.Get<Transform>(detail.ParentShip);
            
            // Transform local offset by parent rotation
            Vector3 worldOffset = Vector3.Transform(detail.LocalOffset, parentT.Rotation);
            t.Position = parentT.Position + worldOffset;

            if (detail.IsTurret)
            {
                // TURRET ROTATION: Face the parent ship's target
                ref var ship = ref _world.Get<ShipComponent>(detail.ParentShip);
                
                if (ship.TargetShipEntity != Entity.Null && _world.IsAlive(ship.TargetShipEntity))
                {
                    Vector3 targetPos = _world.Get<Transform>(ship.TargetShipEntity).Position;
                    Vector3 toTarget = targetPos - t.Position;
                    toTarget.Y = 0; // Turrets rotate only in the horizontal plane
                    
                    if (toTarget.LengthSquared() > 1.0f)
                    {
                        // Desired world yaw
                        float desiredYaw = MathF.Atan2(toTarget.X, toTarget.Z);
                        
                        // Smooth rotation toward target
                        float yawDiff = desiredYaw - detail.TurretYaw;
                        // Normalize to [-PI, PI]
                        while (yawDiff > MathF.PI) yawDiff -= MathF.PI * 2;
                        while (yawDiff < -MathF.PI) yawDiff += MathF.PI * 2;
                        
                        float turnAmount = MathF.Min(MathF.Abs(yawDiff), TURRET_TURN_SPEED * dt);
                        detail.TurretYaw += MathF.Sign(yawDiff) * turnAmount;
                        
                        // Apply rotation: turret rotates around Y axis in world space
                        t.Rotation = Quaternion.CreateFromYawPitchRoll(detail.TurretYaw, 0, 0);
                    }
                }
                else
                {
                    // No target — align with ship heading
                    t.Rotation = parentT.Rotation;
                }
            }
            else
            {
                // Non-turret details just inherit parent rotation
                t.Rotation = parentT.Rotation;
            }
        });
    }
}
