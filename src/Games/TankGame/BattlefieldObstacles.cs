using System;
using System.Collections.Generic;
using System.Numerics;

namespace TankGame;

/// <summary>
/// Static registry of battlefield obstacles for collision.
/// Obstacles are axis-aligned bounding boxes (AABB).
/// </summary>
public static class BattlefieldObstacles
{
    public struct Obstacle
    {
        public Vector3 Center;
        public Vector3 HalfExtents; // half width/height/depth
        public bool BlocksProjectiles;
        public bool BlocksTanks;
    }

    private static readonly List<Obstacle> _obstacles = new();

    public static IReadOnlyList<Obstacle> All => _obstacles;

    public static void Clear() => _obstacles.Clear();

    /// <summary>Register a solid obstacle (building, boulder, wreck, etc.)</summary>
    public static void AddSolid(Vector3 center, Vector3 halfExtents)
    {
        _obstacles.Add(new Obstacle
        {
            Center = center,
            HalfExtents = halfExtents,
            BlocksProjectiles = true,
            BlocksTanks = true
        });
    }

    /// <summary>Register a soft obstacle (hedgerow, trench) — blocks tanks but not bullets</summary>
    public static void AddSoft(Vector3 center, Vector3 halfExtents)
    {
        _obstacles.Add(new Obstacle
        {
            Center = center,
            HalfExtents = halfExtents,
            BlocksProjectiles = false,
            BlocksTanks = true
        });
    }

    /// <summary>Register a cover obstacle (wall, sandbags) — blocks bullets but tanks can push through</summary>
    public static void AddCover(Vector3 center, Vector3 halfExtents)
    {
        _obstacles.Add(new Obstacle
        {
            Center = center,
            HalfExtents = halfExtents,
            BlocksProjectiles = true,
            BlocksTanks = false
        });
    }

    /// <summary>Check if a point is inside any obstacle that blocks projectiles</summary>
    public static bool HitsObstacle(Vector3 point)
    {
        for (int i = 0; i < _obstacles.Count; i++)
        {
            var obs = _obstacles[i];
            if (!obs.BlocksProjectiles) continue;

            if (MathF.Abs(point.X - obs.Center.X) < obs.HalfExtents.X &&
                MathF.Abs(point.Y - obs.Center.Y) < obs.HalfExtents.Y &&
                MathF.Abs(point.Z - obs.Center.Z) < obs.HalfExtents.Z)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Push tank position out of any solid obstacles. Returns adjusted position.</summary>
    public static Vector3 ResolveCollision(Vector3 tankPos, float tankRadius)
    {
        for (int i = 0; i < _obstacles.Count; i++)
        {
            var obs = _obstacles[i];
            if (!obs.BlocksTanks) continue;

            // Expand AABB by tank radius for capsule-vs-AABB test (XZ only)
            float exX = obs.HalfExtents.X + tankRadius;
            float exZ = obs.HalfExtents.Z + tankRadius;

            float dx = tankPos.X - obs.Center.X;
            float dz = tankPos.Z - obs.Center.Z;

            if (MathF.Abs(dx) < exX && MathF.Abs(dz) < exZ)
            {
                // Tank is overlapping — push out along shortest axis
                float overlapX = exX - MathF.Abs(dx);
                float overlapZ = exZ - MathF.Abs(dz);

                if (overlapX < overlapZ)
                    tankPos.X += MathF.Sign(dx) * overlapX;
                else
                    tankPos.Z += MathF.Sign(dz) * overlapZ;
            }
        }
        return tankPos;
    }

    /// <summary>Check if a line segment from A to B is blocked by any obstacle</summary>
    public static bool LineBlocked(Vector3 a, Vector3 b)
    {
        for (int step = 0; step <= 8; step++)
        {
            float t = step / 8f;
            Vector3 p = Vector3.Lerp(a, b, t);
            if (HitsObstacle(p)) return true;
        }
        return false;
    }

    /// <summary>
    /// Scan ahead from position in moveDir. If obstacle detected, return a steer direction
    /// perpendicular to the obstacle to go around it. Returns Vector3.Zero if path is clear.
    /// </summary>
    public static Vector3 GetAvoidanceDir(Vector3 pos, Vector3 moveDir, float lookAhead, float tankRadius)
    {
        // Check 3 probe distances: near, mid, far
        for (int probe = 1; probe <= 3; probe++)
        {
            float dist = lookAhead * probe / 3f;
            Vector3 probePos = pos + moveDir * dist;

            for (int i = 0; i < _obstacles.Count; i++)
            {
                var obs = _obstacles[i];
                if (!obs.BlocksTanks) continue;

                float exX = obs.HalfExtents.X + tankRadius;
                float exZ = obs.HalfExtents.Z + tankRadius;

                float dx = probePos.X - obs.Center.X;
                float dz = probePos.Z - obs.Center.Z;

                if (MathF.Abs(dx) < exX && MathF.Abs(dz) < exZ)
                {
                    // Obstacle detected — steer perpendicular, toward the nearest edge
                    float overlapX = exX - MathF.Abs(dx);
                    float overlapZ = exZ - MathF.Abs(dz);

                    Vector3 steer;
                    if (overlapX < overlapZ)
                        steer = new Vector3(MathF.Sign(dx), 0, 0); // Steer left/right
                    else
                        steer = new Vector3(0, 0, MathF.Sign(dz)); // Steer forward/back

                    // Weight by proximity (closer obstacles = stronger steer)
                    float urgency = 1f - (probe - 1f) / 3f;
                    return steer * urgency;
                }
            }
        }
        return Vector3.Zero;
    }
}
