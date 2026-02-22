using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;
using TankGame;

namespace TankGame.Systems;

/// <summary>
/// Moves tanks toward formation targets with collision avoidance.
/// Tanks push apart when too close, preventing overlap.
/// </summary>
public class TankMovementSystem : ISystem
{
    private readonly World _world;
    private readonly List<(Entity entity, Vector3 pos, float radius)> _tankPositions = new();
    private const float MinSeparation = 15.0f; // Min distance between tank centers (tanks are ~8 units wide at 3x scale)
    private const float PushForce = 30.0f;      // Strong push to keep tanks apart
    private const float Deceleration = 120f;    // Units/s² — smooth braking (scaled ×1.5 for 12km map speeds)
    private const float Acceleration  = 60f;     // Units/s² — smooth acceleration (scaled ×1.5 for 12km map speeds)

    public TankMovementSystem(World world) => _world = world;

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        // === PASS 1: Collect all living tank positions ===
        _tankPositions.Clear();
        var collectQuery = new QueryDescription().WithAll<TankComponent, Transform, Health>();
        _world.Query(in collectQuery, (Entity e, ref TankComponent tank, ref Transform t, ref Health h) =>
        {
            if (!h.IsDead && !tank.IsDestroyed)
                _tankPositions.Add((e, t.Position, MinSeparation / 2f));
        });

        // === PASS 2: Move tanks with collision avoidance ===
        var query = new QueryDescription().WithAll<TankComponent, Transform, AIBehavior, Health>();

        _world.Query(in query, (Entity e, ref TankComponent tank, ref Transform transform, ref AIBehavior ai, ref Health health) =>
        {
            if (health.IsDead || tank.IsDestroyed) return;
            if (!ai.HasFormationTarget) return;

            // === HALTED ONLY: Full stop with smooth deceleration ===
            if (tank.TacState == TacticalState.Halted)
            {
                tank.TrackRollSpeed = MathF.Max(tank.TrackRollSpeed - Deceleration * dt, 0f);
                if (tank.TrackRollSpeed > 0.5f)
                {
                    var rot = transform.Rotation;
                    float yaw = MathF.Atan2(2.0f * (rot.W * rot.Y + rot.X * rot.Z),
                                            1.0f - 2.0f * (rot.Y * rot.Y + rot.X * rot.X));
                    Vector3 fwd = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
                    transform.Position += fwd * tank.TrackRollSpeed * dt * 0.3f;
                }
                ApplySeparation(e, ref transform, dt * 0.5f);
                return;
            }

            Vector3 pos = transform.Position;
            Vector3 target = ai.FormationTarget;

            Vector3 toTarget = target - pos;
            toTarget.Y = 0;

            float distance = toTarget.Length();
            if (distance < 2.0f)
            {
                tank.TrackRollSpeed = MathF.Max(tank.TrackRollSpeed - Deceleration * dt, 0f);
                ApplySeparation(e, ref transform, dt);
                return;
            }

            Vector3 moveDir = Vector3.Normalize(toTarget);

            // === OBSTACLE AVOIDANCE — scan ahead and steer around obstacles ===
            Vector3 avoidance = BattlefieldObstacles.GetAvoidanceDir(pos, moveDir, 30f, 3f);
            if (avoidance != Vector3.Zero)
            {
                // Blend — heavier on movement dir to prevent erratic steering
                moveDir = Vector3.Normalize(moveDir * 0.7f + avoidance * 0.3f);
            }

            float desiredYaw = MathF.Atan2(moveDir.X, moveDir.Z);

            var rot2 = transform.Rotation;
            float currentYaw = MathF.Atan2(2.0f * (rot2.W * rot2.Y + rot2.X * rot2.Z),
                                           1.0f - 2.0f * (rot2.Y * rot2.Y + rot2.X * rot2.X));

            float yawDiff = desiredYaw - currentYaw;
            while (yawDiff > MathF.PI) yawDiff -= 2f * MathF.PI;
            while (yawDiff < -MathF.PI) yawDiff += 2f * MathF.PI;

            // Dead zone — don't turn for tiny corrections (prevents zig-zag)
            if (MathF.Abs(yawDiff) < 0.08f) yawDiff = 0f;

            float maxTurn = tank.TurnRate * dt;
            float actualTurn = MathF.Min(MathF.Abs(yawDiff), maxTurn) * MathF.Sign(yawDiff);
            float newYaw = currentYaw + actualTurn;

            transform.Rotation = Quaternion.CreateFromYawPitchRoll(newYaw, 0, 0);

            float turnPenalty = MathF.Max(1.0f - MathF.Abs(yawDiff) / MathF.PI * 0.3f, 0.5f);
            
            float speedMultiplier = tank.TacState == TacticalState.Flanking ? 0.85f : 1.0f;
            float desiredSpeed = tank.MaxSpeed * turnPenalty * speedMultiplier;
            
            // Smooth acceleration — ramp up gradually instead of instant max speed
            tank.TrackRollSpeed = MathF.Min(tank.TrackRollSpeed + Acceleration * dt, desiredSpeed);
            
            float speed = tank.TrackRollSpeed;
            float moveAmount = MathF.Min(speed * dt, distance);

            Vector3 fwd2 = new Vector3(MathF.Sin(newYaw), 0, MathF.Cos(newYaw));
            transform.Position += fwd2 * moveAmount;
            
            // Apply separation AFTER movement
            ApplySeparation(e, ref transform, dt);

            // Push out of obstacles (buildings, boulders, wrecks, etc.)
            transform.Position = BattlefieldObstacles.ResolveCollision(transform.Position, 2.5f);
            
            // Set Y to terrain height + tilt to match slope
            float terrainY = TerrainHeightmap.GetHeight(transform.Position.X, transform.Position.Z);
            transform.Position = new Vector3(transform.Position.X, terrainY, transform.Position.Z);

            // Compute terrain slope for tank pitch/roll
            float sampleDist = 3f; // Small offset for gradient
            float hFwd = TerrainHeightmap.GetHeight(
                transform.Position.X + MathF.Sin(newYaw) * sampleDist,
                transform.Position.Z + MathF.Cos(newYaw) * sampleDist);
            float hRight = TerrainHeightmap.GetHeight(
                transform.Position.X + MathF.Cos(newYaw) * sampleDist,
                transform.Position.Z - MathF.Sin(newYaw) * sampleDist);
            float pitchAngle = MathF.Atan2(hFwd - terrainY, sampleDist);  // Forward tilt
            float rollAngle = MathF.Atan2(hRight - terrainY, sampleDist); // Side tilt
            transform.Rotation = Quaternion.CreateFromYawPitchRoll(newYaw, pitchAngle, rollAngle);

            tank.TrackRollSpeed = moveAmount / MathF.Max(dt, 0.001f);
        });
    }

    private void ApplySeparation(Entity self, ref Transform transform, float dt)
    {
        Vector3 separation = Vector3.Zero;
        
        for (int i = 0; i < _tankPositions.Count; i++)
        {
            var (other, otherPos, _) = _tankPositions[i];
            if (other == self) continue;

            Vector3 diff = transform.Position - otherPos;
            diff.Y = 0;
            float dist = diff.Length();

            if (dist < MinSeparation && dist > 0.01f)
            {
                // Push away — stronger when closer
                float overlap = 1.0f - (dist / MinSeparation);
                separation += Vector3.Normalize(diff) * overlap * PushForce * dt;
            }
        }

        transform.Position += separation;
    }
}
