using Arch.Core;
using Shared.Components;
using System.Numerics;

namespace Engine.ECS.Systems;

public class CameraSystem : ISystem
{
    private World _world;
    private QueryDescription _cameraFollowQuery = new QueryDescription().WithAll<Camera, Transform, CameraFollow>();
    private QueryDescription _cameraQuery = new QueryDescription().WithAll<Camera, Transform>();

    public CameraSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _world.Query(in _cameraFollowQuery, (ref Transform t, ref CameraFollow follow) =>
        {
            if (_world.IsAlive(follow.Target))
            {
                var targetTx = _world.Get<Transform>(follow.Target);
                
                // 1. Smooth Position
                var desiredPos = targetTx.Position + follow.Offset;
                t.Position = Vector3.Lerp(t.Position, desiredPos, dt * follow.SmoothSpeed);
                
                // 2. Look At Player
                var forward = Vector3.Normalize(targetTx.Position - t.Position);
                var worldUp = Vector3.UnitY;
                
                // If we are looking almost straight down, use world forward as up
                if (MathF.Abs(Vector3.Dot(forward, worldUp)) > 0.99f)
                {
                    worldUp = -Vector3.UnitZ;
                }

                var right = Vector3.Normalize(Vector3.Cross(worldUp, forward));
                var up = Vector3.Cross(forward, right);
                
                var lookMatrix = new Matrix4x4(
                    right.X, right.Y, right.Z, 0,
                    up.X, up.Y, up.Z, 0,
                    forward.X, forward.Y, forward.Z, 0,
                    0, 0, 0, 1
                );
                
                t.Rotation = Quaternion.CreateFromRotationMatrix(lookMatrix);
            }
        });
    }

    public void UpdateMatrices(float aspectRatio)
    {
        _world.Query(in _cameraQuery, (ref Transform t, ref Camera c) =>
        {
            // Standardize: Rotate (0, 0, 1) by our camera rotation
            var forward = Vector3.Transform(Vector3.UnitZ, t.Rotation); 
            var worldUp = Vector3.UnitY;
            
            // Check for singularity (looking straight up or down along Y)
            if (MathF.Abs(Vector3.Dot(forward, worldUp)) > 0.99f)
            {
                worldUp = Vector3.UnitZ; // Flip UP to Z-axis if we are looking along Y
            }

            c.ViewMatrix = Matrix4x4.CreateLookAt(t.Position, t.Position + forward, worldUp);
            
            // Debug Override: Removed
            
            // Projection Matrix
            c.ProjectionMatrix = Matrix4x4.CreatePerspectiveFieldOfView(
                c.FieldOfView * (MathF.PI / 180f), 
                aspectRatio, 
                c.NearPlane, 
                c.FarPlane
            );
        });
    }
}
