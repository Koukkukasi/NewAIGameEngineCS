using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using System.Numerics;

namespace Engine.ECS.Systems;

public class PlayerSystem : ISystem
{
    private World _world;
    private IInputContext _input;
    private PhysicsSystem _physics;
    
    private QueryDescription _cameraQuery = new QueryDescription().WithAll<Camera, Transform>();
    private QueryDescription _playerQuery = new QueryDescription().WithAll<Player, Transform, RigidBody>();

    public PlayerSystem(World world, IInputContext input, PhysicsSystem physics)
    {
        _world = world;
        _input = input;
        _physics = physics;
    }

    public void Update(float dt)
    {
        if (_input.Keyboards.Count == 0) return;
        var keyboard = _input.Keyboards[0];

        // 1. Gather Input
        Vector2 inputDir = Vector2.Zero;
        if (keyboard.IsKeyPressed(Key.W)) inputDir.Y = -1; // Screen Up
        if (keyboard.IsKeyPressed(Key.S)) inputDir.Y = 1;  // Screen Down
        if (keyboard.IsKeyPressed(Key.A)) inputDir.X = 1;  // Swap: A is now positive X relative to camera
        if (keyboard.IsKeyPressed(Key.D)) inputDir.X = -1; // Swap: D is now negative X relative to camera

        // 2. Get Camera Directions
        Vector3 camForward = Vector3.UnitZ;
        Vector3 camRight = Vector3.UnitX;

        _world.Query(in _cameraQuery, (ref Camera cam, ref Transform camTx) =>
        {
            camForward = camTx.Forward;
            camForward.Y = 0;
            if (camForward.LengthSquared() > 0.001f) camForward = Vector3.Normalize(camForward);

            camRight = camTx.Right;
            camRight.Y = 0;
            if (camRight.LengthSquared() > 0.001f) camRight = Vector3.Normalize(camRight);
        });

        // 3. Move relative to Camera
        // Inverted inputDir.Y because W is -1 (forward)
        Vector3 moveDir = (camForward * -inputDir.Y) + (camRight * inputDir.X);
        if (moveDir.LengthSquared() > 0) moveDir = Vector3.Normalize(moveDir);

        // 4. Apply to Player
        _world.Query(in _playerQuery, (ref Player p, ref Transform t, ref RigidBody rb) =>
        {
            if (!rb.IsCreated) return;

            float speed = 12.0f; // Responsive speed
            var currentVel = _physics.GetLinearVelocity(rb.Handle);

            if (inputDir != Vector2.Zero)
            {
                _physics.WakeUp(rb.Handle);
                Vector3 targetVel = moveDir * speed;
                _physics.SetLinearVelocity(rb.Handle, new Vector3(targetVel.X, currentVel.Y, targetVel.Z));

                // Auto-rotate towards movement direction
                float targetAngle = (float)MathF.Atan2(moveDir.X, moveDir.Z);
                Quaternion newRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, targetAngle);
                _physics.SetPose(rb.Handle, t.Position, newRot);
            }
            else
            {
                // Instant stop
                _physics.SetLinearVelocity(rb.Handle, new Vector3(0, currentVel.Y, 0));
            }
        });
    }
}
