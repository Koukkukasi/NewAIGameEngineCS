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
        // === MANUAL CONTROLS DISABLED - FULLY AI-CONTROLLED 🤖🛡️ ===
        return;
        
#if false // Dead code - manual controls disabled
        // 1. GET CAMERA FORWARD (For Relative Movement) 🎥
        Vector3 camForward = Vector3.UnitZ;
        Vector3 camRight = Vector3.UnitX;

        _world.Query(in _cameraQuery, (ref Camera c, ref Transform t) =>
        {
            var fwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
            camForward = new Vector3(fwd.X, 0, fwd.Z); // Flatten Y
            
            // Goddess View Fallback: If looking straight down, use world directions
            if (camForward.LengthSquared() < 0.001f)
            {
                camForward = -Vector3.UnitZ; // Screen Up
                camRight = Vector3.UnitX;   // Screen Right
            }
            else
            {
                camForward = Vector3.Normalize(camForward);
                camRight = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, camForward));
            }
        });

        // 2. APPLY INPUT TO PLAYERS 🎮
        _world.Query(in _playerQuery, (Entity e, ref Player p, ref Transform t, ref RigidBody rb) =>
        {
            Vector3 moveDir = Vector3.Zero;
            bool keysPressed = false;
            if (keyboard.IsKeyPressed(Key.W)) { moveDir += camForward; keysPressed = true; }
            if (keyboard.IsKeyPressed(Key.S)) { moveDir -= camForward; keysPressed = true; }
            if (keyboard.IsKeyPressed(Key.A)) { moveDir -= camRight; keysPressed = true; }
            if (keyboard.IsKeyPressed(Key.D)) { moveDir += camRight; keysPressed = true; }

            p.IsManualMoving = keysPressed;

            if (!keysPressed) return; // Neural Brain or NavSystem takes over

            float speed = p.Speed * p.SpeedBonus; // 🎲 Feature #9: Momentum passive!
            var currentVel = _physics.GetLinearVelocity(rb.Handle);
            Vector3 targetVel = Vector3.Zero;

            if (moveDir.LengthSquared() > 0.001f)
            {
                moveDir = Vector3.Normalize(moveDir);
                targetVel = new Vector3(moveDir.X * speed, currentVel.Y, moveDir.Z * speed);
            }
            else
            {
                // ONLY decelerate if this is a manual player and NO AI is controlling it
                // In Hybrid mode, we let the AI's velocity persist if no keys are pressed.
                return; 
            }

            // --- WALL SLIDING via Physics Collision (Safer than RaycastEntity) 🧱🛡️ ---
            // RaycastEntity disabled to prevent crashes from freed handles
            // Physics engine handles collision response natively
            
            // --- ANTI-LIMP VELOCITY BLEND 🧪 ---
            // Blend between current and target for smooth transitions
            // Snappy high-refresh response 🏎️⚡
            float blend = Math.Clamp(dt * 22.0f, 0.1f, 1.0f);
            Vector3 finalVel = Vector3.Lerp(currentVel, targetVel, blend);
            
            // --- VERTICAL VELOCITY CAP 🛡️🛑 ---
            // Prevent players from being thrown into the air by physics collisions.
            if (finalVel.Y > 5.0f) finalVel.Y = 5.0f;
            else if (finalVel.Y < -40.0f) finalVel.Y = -40.0f; // Terminal velocity

            _physics.SetLinearVelocity(rb.Handle, finalVel);
            _physics.WakeUp(rb.Handle);
        });
#endif
    }
}
