using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace TankGame.Systems;

/// <summary>
/// Tank detail component — attaches visual sub-parts (turret, tracks) to parent tank.
/// </summary>
public struct TankDetail
{
    public Entity ParentTank;
    public Vector3 LocalOffset;
    public bool IsTurret;
    public bool IsTrack;
    public float TrackPhase;
    public float OriginalYScale; // Stored to prevent compounding pulse
}

/// <summary>
/// Updates TankDetail entities to follow parent tank with offset.
/// Turrets rotate toward target, tracks roll visually.
/// </summary>
public class TankDetailSystem : ISystem
{
    private readonly World _world;

    public TankDetailSystem(World world) => _world = world;

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        var query = new QueryDescription().WithAll<TankDetail, Transform, MeshRenderer>();

        _world.Query(in query, (Entity e, ref TankDetail detail, ref Transform t, ref MeshRenderer mr) =>
        {
            if (detail.ParentTank == Entity.Null || !_world.IsAlive(detail.ParentTank))
            {
                if (!_world.Has<Lifetime>(e))
                    _world.Add(e, new Lifetime(0));
                return;
            }

            ref var parentT = ref _world.Get<Transform>(detail.ParentTank);

            Vector3 worldOffset = Vector3.Transform(detail.LocalOffset, parentT.Rotation);
            t.Position = parentT.Position + worldOffset;

            if (detail.IsTurret)
            {
                if (_world.Has<TankComponent>(detail.ParentTank))
                {
                    ref var tank = ref _world.Get<TankComponent>(detail.ParentTank);
                    t.Rotation = Quaternion.CreateFromYawPitchRoll(tank.TurretYaw, 0, 0);
                }
                else
                {
                    t.Rotation = parentT.Rotation;
                }
            }
            else if (detail.IsTrack)
            {
                // Tracks just follow parent — no scale animation on cubes
                t.Rotation = parentT.Rotation;
            }
            else
            {
                t.Rotation = parentT.Rotation;
            }
        });
    }
}
