using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace TankGame.Systems;

/// <summary>
/// Visual effects for tank battles: muzzle flash, death explosions, track trails.
/// </summary>
public class TankVFXSystem : ISystem
{
    private readonly World _world;
    private readonly Random _rnd = new();

    public TankVFXSystem(World world) => _world = world;

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        var tankQuery = new QueryDescription().WithAll<TankComponent, Transform, Health>();

        _world.Query(in tankQuery, (Entity e, ref TankComponent tank, ref Transform transform, ref Health health) =>
        {
            // ═══ 1. MUZZLE FLASH + SHOCKWAVE ═══
            if (tank.JustFired)
            {
                tank.JustFired = false;
                SpawnMuzzleFlash(tank.MuzzleWorldPos, tank.FireDirection);
                SpawnShockwaveRing(tank.MuzzleWorldPos, tank.FireDirection);
            }

            // ═══ 2. DEATH EXPLOSION + TURRET POP + HULL DARKENING ═══
            if (tank.IsDestroyed && !tank.ExplosionSpawned)
            {
                tank.ExplosionSpawned = true;
                SpawnDeathExplosion(transform.Position);
                SpawnTurretPop(transform.Position, transform.Rotation, tank.Type);

                // One-shot hull darkening — charred burnt color
                if (_world.Has<MeshRenderer>(e))
                {
                    ref var mr = ref _world.Get<MeshRenderer>(e);
                    mr.Color = new Vector4(0.12f, 0.10f, 0.08f, 1.0f);
                }
            }

            // ═══ 2b. BURNING WRECK SMOKE — persistent after death (15s max) ═══
            if (tank.IsDestroyed && tank.ExplosionSpawned && tank.WreckTimer < 15f)
            {
                tank.SmokeTimer -= dt;
                if (tank.SmokeTimer <= 0f)
                {
                    tank.SmokeTimer = 0.3f;
                    SpawnWreckSmoke(transform.Position);
                }
            }

            // ═══ 3. TRACK TRAILS — only when actually moving ═══
            bool isMoving = tank.TrackRollSpeed > 1.0f && 
                            tank.TacState != TacticalState.Halted;
            if (!health.IsDead && !tank.IsDestroyed && isMoving)
            {
                tank.TrailTimer -= dt;
                if (tank.TrailTimer <= 0f)
                {
                    tank.TrailTimer = 0.25f;
                    SpawnTrackTrail(transform.Position, transform.Rotation, tank.Type);
                }
            }
            else
            {
                tank.TrailTimer = 0.1f; // Reset so no burst on resume
            }

            // ═══ 4. DUST CLOUDS — behind moving tanks, scaled by speed ═══
            if (!health.IsDead && !tank.IsDestroyed && tank.TrackRollSpeed > 5f)
            {
                // Throttle: faster = more frequent dust
                float dustInterval = Math.Max(0.08f, 0.2f - tank.TrackRollSpeed * 0.003f);
                tank.AdvanceCooldown -= dt;
                if (tank.AdvanceCooldown <= 0f || tank.TacState == TacticalState.Flanking)
                {
                    tank.AdvanceCooldown = dustInterval;
                    SpawnDustCloud(transform.Position, transform.Rotation, tank.TrackRollSpeed);
                }
            }

            // ═══ 5. EXHAUST PUFFS — idle/slow tanks emit dark exhaust ═══
            if (!health.IsDead && !tank.IsDestroyed && tank.TrackRollSpeed < 2f)
            {
                if (!tank.SmokeScreenUsed) // Reuse as exhaust throttle
                {
                    tank.SmokeScreenUsed = true; // Will be reset when moving
                    SpawnExhaustPuff(transform.Position, transform.Rotation);
                }
            }
            else if (!tank.IsDestroyed)
            {
                tank.SmokeScreenUsed = false; // Reset when moving
            }
        });
    }

    private void SpawnMuzzleFlash(Vector3 muzzlePos, Vector3 fireDir)
    {
        // Bright flash sphere (scaled for overhead camera)
        _world.Create(
            new Transform(muzzlePos) { Scale = new Vector3(20.0f) },
            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.9f, 0.3f, 0.9f), ShaderId = "unlit" },
            new Lifetime(0.12f)
        );

        // Muzzle smoke puff — rises and fades
        _world.Create(
            new Transform(muzzlePos + new Vector3(0, 2f, 0)) { Scale = new Vector3(15.0f) },
            new MeshRenderer("sphere") { Color = new Vector4(0.6f, 0.55f, 0.45f, 0.6f) },
            new Particle(new Vector3(fireDir.X * 4f, 5.0f, fireDir.Z * 4f),
                new Vector4(0.6f, 0.55f, 0.45f, 0.6f), 0.8f, 0f),
            new Lifetime(0.8f)
        );

        // Sparks 🔥
        for (int i = 0; i < 6; i++)
        {
            float spread = 1.2f;
            Vector3 sparkVel = fireDir * (20f + (float)_rnd.NextDouble() * 15f)
                + new Vector3(
                    (float)(_rnd.NextDouble() * 2 - 1) * spread * 12f,
                    (float)(_rnd.NextDouble()) * 10f,
                    (float)(_rnd.NextDouble() * 2 - 1) * spread * 12f);

            _world.Create(
                new Transform(muzzlePos) { Scale = new Vector3(2.0f) },
                new MeshRenderer("cube") { Color = new Vector4(1.0f, 0.7f, 0.1f, 1.0f), ShaderId = "unlit" },
                new Particle(sparkVel, new Vector4(1.0f, 0.5f, 0.0f, 1.0f), 0.4f, 12.0f),
                new Lifetime(0.3f + (float)_rnd.NextDouble() * 0.2f)
            );
        }
    }

    private void SpawnDeathExplosion(Vector3 pos)
    {
        // === Primary fireball (scaled for overhead camera) ===
        _world.Create(
            new Transform(pos + new Vector3(0, 2f, 0)) { Scale = new Vector3(25.0f) },
            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.6f, 0.1f, 0.95f), ShaderId = "unlit" },
            new Lifetime(0.4f)
        );

        // === Expanding shockwave ===
        _world.Create(
            new Transform(pos) { Scale = new Vector3(6.0f) },
            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.8f, 0.3f, 0.4f), ShaderId = "unlit" },
            new Construction(new Vector3(50.0f), 15.0f),
            new Lifetime(0.5f)
        );

        // === Secondary fires (staggered) ===
        for (int i = 0; i < 3; i++)
        {
            Vector3 offset = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1) * 3f,
                1f + (float)_rnd.NextDouble() * 2f,
                (float)(_rnd.NextDouble() * 2 - 1) * 3f);

            _world.Create(
                new Transform(pos + offset) { Scale = new Vector3(10.0f + (float)_rnd.NextDouble() * 5f) },
                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.4f, 0.05f, 0.8f), ShaderId = "unlit" },
                new Lifetime(0.3f + (float)_rnd.NextDouble() * 0.4f)
            );
        }

        // === Smoke column — dark grey particles rising slowly ===
        for (int i = 0; i < 12; i++)
        {
            Vector3 smokeVel = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1) * 2f,
                4f + (float)_rnd.NextDouble() * 6f,
                (float)(_rnd.NextDouble() * 2 - 1) * 2f);

            _world.Create(
                new Transform(pos + new Vector3(0, 2f, 0)) { Scale = new Vector3(6.0f + (float)_rnd.NextDouble() * 6f) },
                new MeshRenderer("sphere") { Color = new Vector4(0.2f, 0.18f, 0.15f, 0.7f) },
                new Particle(smokeVel, new Vector4(0.3f, 0.28f, 0.25f, 0.7f), 3.5f, -0.5f), // Negative gravity = rises
                new Lifetime(3.0f + (float)_rnd.NextDouble() * 1.0f)
            );
        }

        // === Debris 🧱 — dark chunks flying outward with gravity ===
        for (int i = 0; i < 15; i++)
        {
            Vector3 debrisVel = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1),
                (float)(_rnd.NextDouble()),
                (float)(_rnd.NextDouble() * 2 - 1));
            debrisVel = Vector3.Normalize(debrisVel) * (8f + (float)_rnd.NextDouble() * 15f);
            debrisVel.Y = MathF.Abs(debrisVel.Y) + 5f;

            _world.Create(
                new Transform(pos + new Vector3(0, 1.5f, 0)) { Scale = new Vector3(2.0f + (float)_rnd.NextDouble() * 2f) },
                new MeshRenderer("cube") { Color = new Vector4(0.15f, 0.12f, 0.10f, 1.0f) },
                new Particle(debrisVel, new Vector4(0.2f, 0.15f, 0.10f, 1.0f), 2.0f, 15.0f),
                new Lifetime(1.5f + (float)_rnd.NextDouble() * 1.0f)
            );
        }

        Console.WriteLine("[VFX] 💥 Death explosion spawned!");
    }

    private void SpawnWreckSmoke(Vector3 pos)
    {
        // 3-4 visible smoke puffs rising from wreck
        int count = 3 + (_rnd.Next(2));
        for (int i = 0; i < count; i++)
        {
            Vector3 offset = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1) * 2f,
                2f,
                (float)(_rnd.NextDouble() * 2 - 1) * 2f);
            Vector3 vel = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1) * 1f,
                5f + (float)_rnd.NextDouble() * 4f,
                (float)(_rnd.NextDouble() * 2 - 1) * 1f);

            float grey = 0.15f + (float)_rnd.NextDouble() * 0.15f;
            _world.Create(
                new Transform(pos + offset) { Scale = new Vector3(10f + (float)_rnd.NextDouble() * 8f) },
                new MeshRenderer("sphere") { Color = new Vector4(grey, grey * 0.8f, grey * 0.6f, 0.7f), ShaderId = "unlit" },
                new Particle(vel, new Vector4(0.3f, 0.25f, 0.2f, 0.0f), 3.0f, -0.5f),
                new Lifetime(2.5f + (float)_rnd.NextDouble() * 1.5f)
            );
        }
    }

    private void SpawnTrackTrail(Vector3 tankPos, Quaternion rotation, TankType type)
    {
        bool isScout = type == TankType.Kubelwagen || type == TankType.WillysJeep;

        // Track/tire offset from center — scaled to match entity scale
        float halfWidth = type switch
        {
            TankType.TigerI => 5.7f,
            TankType.Panther => 5.4f,
            TankType.Churchill => 5.1f,
            TankType.Kubelwagen => 2.0f,
            TankType.WillysJeep => 2.0f,
            _ => 4.8f
        };

        // Subtle ground-hugging marks — paper thin
        float markWidth = isScout ? 0.6f : 1.8f;   // Scout tires are narrow
        float markLen   = isScout ? 3.0f : 5.0f;
        float alpha     = 0.30f + (float)_rnd.NextDouble() * 0.08f;
        float fadeLife  = isScout ? 4.0f : 6.0f;

        // Dark earth tone with slight random variation
        float brown = 0.38f + (float)_rnd.NextDouble() * 0.06f;
        var trailColor = new Vector4(brown, brown * 0.82f, brown * 0.55f, alpha);
        var fadeColor  = new Vector4(brown, brown * 0.82f, brown * 0.55f, 0.0f);

        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 localOffset = new Vector3(side * halfWidth, 0, 0);
            Vector3 worldOffset = Vector3.Transform(localOffset, rotation);
            Vector3 trailPos = new Vector3(tankPos.X + worldOffset.X, 0.05f, tankPos.Z + worldOffset.Z);

            _world.Create(
                new Transform(trailPos)
                {
                    Scale = new Vector3(markWidth, 0.02f, markLen), // Paper-thin ground decal
                    Rotation = rotation
                },
                new MeshRenderer("cube") { Color = trailColor },
                new Particle(Vector3.Zero, fadeColor, fadeLife, 0f), // Fade out over lifetime
                new Lifetime(fadeLife)
            );
        }
    }

    /// <summary>Expanding shockwave ring at the muzzle on firing.</summary>
    private void SpawnShockwaveRing(Vector3 muzzlePos, Vector3 fireDir)
    {
        // Fast-expanding bright flash ring (scaled for overhead camera)
        _world.Create(
            new Transform(muzzlePos) { Scale = new Vector3(12.0f, 0.15f, 12.0f) },
            new MeshRenderer("sphere")
            {
                Color = new Vector4(1.0f, 0.85f, 0.5f, 0.45f),
                ShaderId = "unlit"
            },
            new Particle(Vector3.Zero, new Vector4(1.0f, 0.85f, 0.5f, 0.0f), 0.15f, 0f),
            new Lifetime(0.15f)
        );

        // Concentric pressure ring — slightly smaller, offset forward
        _world.Create(
            new Transform(muzzlePos + fireDir * 1.5f) { Scale = new Vector3(7.0f, 0.1f, 7.0f) },
            new MeshRenderer("sphere")
            {
                Color = new Vector4(0.9f, 0.75f, 0.4f, 0.3f),
                ShaderId = "unlit"
            },
            new Particle(fireDir * 8f, new Vector4(0.8f, 0.6f, 0.3f, 0.0f), 0.2f, 0f),
            new Lifetime(0.2f)
        );
    }

    /// <summary>Launch a dark "turret" chunk upward on tank destruction.</summary>
    private void SpawnTurretPop(Vector3 tankPos, Quaternion rotation, TankType type)
    {
        float turretSize = type switch
        {
            TankType.TigerI => 4.5f,
            TankType.Panther => 4.0f,
            TankType.Churchill => 3.8f,
            _ => 3.3f
        };

        // Dark turret chunk — launched upward
        Vector3 launchVel = new Vector3(
            (float)(_rnd.NextDouble() * 2 - 1) * 2f,
            10f + (float)_rnd.NextDouble() * 6f,
            (float)(_rnd.NextDouble() * 2 - 1) * 2f);

        _world.Create(
            new Transform(tankPos + new Vector3(0, 2.5f, 0))
            {
                Scale = new Vector3(turretSize, turretSize * 0.4f, turretSize * 1.1f),
                Rotation = rotation
            },
            new MeshRenderer("cube")
            {
                Color = new Vector4(0.15f, 0.12f, 0.10f, 1.0f)
            },
            new Particle(launchVel, new Vector4(0.1f, 0.08f, 0.06f, 0.5f), 2.5f, 10.0f),
            new Lifetime(2.5f)
        );

        // Two fire trail particles
        for (int i = 0; i < 2; i++)
        {
            Vector3 trailVel = launchVel * 0.7f
                + new Vector3(
                    (float)(_rnd.NextDouble() * 2 - 1) * 3f,
                    (float)_rnd.NextDouble() * 2f,
                    (float)(_rnd.NextDouble() * 2 - 1) * 3f);

            _world.Create(
                new Transform(tankPos + new Vector3(0, 3f, 0)) { Scale = new Vector3(1.2f) },
                new MeshRenderer("sphere")
                {
                    Color = new Vector4(1.0f, 0.6f, 0.1f, 0.8f),
                    ShaderId = "unlit"
                },
                new Particle(trailVel, new Vector4(0.4f, 0.1f, 0.02f, 0.0f), 1.2f, 8.0f),
                new Lifetime(1.0f)
            );
        }
    }

    /// <summary>Spawn dust cloud behind a moving tank. Count and size scale with speed.</summary>
    private void SpawnDustCloud(Vector3 tankPos, Quaternion rotation, float speed)
    {
        // Spawn behind the tank (opposite of forward direction)
        float yaw = MathF.Atan2(2f * (rotation.W * rotation.Y + rotation.X * rotation.Z),
                                1f - 2f * (rotation.Y * rotation.Y + rotation.X * rotation.X));
        Vector3 backDir = new Vector3(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
        Vector3 rearPos = tankPos + backDir * 3.5f;
        rearPos.Y = 0.3f; // Ground level

        int count = (int)Math.Clamp(speed / 10f, 2, 4);
        float sizeScale = Math.Clamp(speed / 30f, 0.5f, 1.5f);

        for (int i = 0; i < count; i++)
        {
            Vector3 offset = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1) * 2f,
                0,
                (float)(_rnd.NextDouble() * 2 - 1) * 2f);

            Vector3 vel = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1) * 1.5f,
                2f + (float)_rnd.NextDouble() * 3f,
                (float)(_rnd.NextDouble() * 2 - 1) * 1.5f);

            float tan = 0.55f + (float)_rnd.NextDouble() * 0.15f;
            float size = (5f + (float)_rnd.NextDouble() * 5f) * sizeScale;

            _world.Create(
                new Transform(rearPos + offset) { Scale = new Vector3(size) },
                new MeshRenderer("sphere") { Color = new Vector4(tan, tan * 0.85f, tan * 0.5f, 0.35f) },
                new Particle(vel, new Vector4(tan * 0.8f, tan * 0.7f, tan * 0.4f, 0.0f), 0.8f, -0.3f),
                new Lifetime(0.6f + (float)_rnd.NextDouble() * 0.3f)
            );
        }
    }

    /// <summary>Spawn dark exhaust puff from rear of idle/slow tank.</summary>
    private void SpawnExhaustPuff(Vector3 tankPos, Quaternion rotation)
    {
        float yaw = MathF.Atan2(2f * (rotation.W * rotation.Y + rotation.X * rotation.Z),
                                1f - 2f * (rotation.Y * rotation.Y + rotation.X * rotation.X));
        Vector3 exhaustPos = tankPos + new Vector3(-MathF.Sin(yaw), 1.5f, -MathF.Cos(yaw)) * 3f;

        float grey = 0.2f + (float)_rnd.NextDouble() * 0.1f;
        _world.Create(
            new Transform(exhaustPos) { Scale = new Vector3(2.0f + (float)_rnd.NextDouble() * 1.5f) },
            new MeshRenderer("sphere") { Color = new Vector4(grey, grey * 0.9f, grey * 0.8f, 0.3f) },
            new Particle(new Vector3(0, 1.5f, 0), new Vector4(grey * 1.2f, grey, grey * 0.8f, 0.0f), 1.5f, -0.2f),
            new Lifetime(1.2f + (float)_rnd.NextDouble() * 0.5f)
        );
    }
}
