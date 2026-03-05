using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// ShipVFXSystem — Visual effects for ship damage states and wake trails.
    /// Runs at reduced frequency, spawning Particle entities for smoke, fire, listing, and wakes.
    /// </summary>
    public class ShipVFXSystem : ISystem
    {
        private World _world;
        private float _time;
        private float _wakeTimer;
        private float _smokeTimer;

        private readonly QueryDescription _vfxQuery;

        public ShipVFXSystem(World world)
        {
            _world = world;
            _vfxQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health, RigidBody>();
        }

        public void Update(float dt)
        {
            _time += dt;
            _wakeTimer += dt;
            _smokeTimer += dt;

            bool doWake = _wakeTimer >= 6.0f;     // Wake particles every 6.0s (was 3.0s)
            bool doSmoke = _smokeTimer >= 6.0f;   // Smoke/fire every 6.0s (was 3.0s)
            bool doHeavySmoke = _smokeTimer >= 4.0f; // Heavy damage gets extra smoke

            if (doWake) _wakeTimer = 0;
            if (doSmoke) _smokeTimer = 0;

            _world.Query(in _vfxQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref RigidBody rb) =>
            {
                if (h.IsDead) return;

                float hpPct = h.Current / h.Max;
                Vector3 pos = t.Position;
                Vector3 fwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                Vector3 right = Vector3.Transform(Vector3.UnitX, t.Rotation);

                // ============================================
                //  🔥 DAMAGE STATES — smoke, fire, listing
                //  Only triggers below 50% HP (not 75%)
                // ============================================
                if (doSmoke && hpPct < 0.50f)
                {
                    // Superstructure offset (slightly above and behind center)
                    Vector3 smokeOrigin = pos + Vector3.UnitY * 3.0f - fwd * 2.0f;

                    if (hpPct > 0.25f)
                    {
                        // MODERATE DAMAGE — 1 grey smoke column (was 2)
                        SpawnSmoke(smokeOrigin, 1.0f, new Vector4(0.4f, 0.4f, 0.4f, 0.45f), 2.0f);
                    }
                    else if (hpPct > 0.10f)
                    {
                        // HEAVY DAMAGE — 1 dark smoke column + 1 fire (was 3 smoke + 2 fire + ember)
                        SpawnSmoke(smokeOrigin, 1.5f, new Vector4(0.15f, 0.15f, 0.15f, 0.6f), 3.0f);
                        SpawnFire(smokeOrigin + new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 6f, -1f,
                            (Random.Shared.NextSingle() - 0.5f) * 6f));
                    }
                    else
                    {
                        // CRITICAL — 1 massive smoke + 1 fire (was 3+3)
                        SpawnSmoke(smokeOrigin, 2.5f, new Vector4(0.08f, 0.08f, 0.08f, 0.7f), 4.0f);
                        SpawnFire(smokeOrigin + new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 10f, -1f + Random.Shared.NextSingle(),
                            (Random.Shared.NextSingle() - 0.5f) * 10f));

                        // 🛳️ LISTING — tilt the ship
                        float listAngle = MathF.Sin(_time * 0.3f) * 0.26f;
                        Quaternion listRot = Quaternion.CreateFromAxisAngle(fwd, listAngle);
                        t.Rotation = Quaternion.Normalize(Quaternion.Slerp(t.Rotation, t.Rotation * listRot, dt * 2.0f));
                    }
                }

                // ============================================
                //  🌊 ENHANCED BOW WAVES — churning foam + spray
                // ============================================
                if (!ship.IsSinking && !ship.IsSubmerged && doWake)
                {
                    // Bow foam — flat white disc at waterline
                    Vector3 bowPos = new Vector3(pos.X + fwd.X * 8f, 0.2f, pos.Z + fwd.Z * 8f);
                    float bowSize = ship.Type switch
                    {
                        ShipType.Battleship => 6.0f,
                        ShipType.Carrier => 7.0f,
                        ShipType.Cruiser => 4.5f,
                        ShipType.Destroyer => 3.5f,
                        _ => 2.0f
                    };
                    _world.Create(
                        new Transform(bowPos) { Scale = new Vector3(bowSize, 0.3f, bowSize * 1.5f) },
                        new MeshRenderer("cube") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.45f), ShaderId = "unlit" },
                        new Particle(Vector3.Zero, new Vector4(0, 0, 0, -0.3f), bowSize * 0.3f, -0.05f),
                        new Lifetime(0.8f)
                    );

                    // Bow spray — one side only
                    {
                        float side = (Random.Shared.Next(2) == 0) ? -1f : 1f;
                        Vector3 sprayPos = bowPos + right * side * bowSize * 0.5f;
                        Vector3 sprayVel = (Vector3.UnitY * 3f + right * side * 2f + fwd * -1f);
                        _world.Create(
                            new Transform(sprayPos) { Scale = new Vector3(0.8f) },
                            new MeshRenderer("cube") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.4f), ShaderId = "unlit" },
                            new Particle(sprayVel, new Vector4(0, 0, 0, -0.4f), 0.3f, -0.02f),
                            new Lifetime(0.6f)
                        );
                    }
                }

                // ============================================
                //  🏴 SIGNAL FLAGS — skip for performance
                // ============================================

                // ============================================
                //  🌊 SUBMARINE EFFECTS — bubbles, periscope wake
                // ============================================
                if (ship.Type == ShipType.Submarine)
                {
                    if (ship.IsSubmerged && doWake)
                    {
                        // BUBBLES — 1 rising from sub position to surface
                        {
                            Vector3 bubblePos = pos + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 4f,
                                Random.Shared.NextSingle() * 2f,
                                (Random.Shared.NextSingle() - 0.5f) * 4f);
                            
                            float bubbleSize = 0.15f + Random.Shared.NextSingle() * 0.25f;
                            Vector3 bubbleVel = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 0.5f,
                                2.0f + Random.Shared.NextSingle() * 1.5f,
                                (Random.Shared.NextSingle() - 0.5f) * 0.5f);
                            
                            _world.Create(
                                new Transform(bubblePos) { Scale = new Vector3(bubbleSize) },
                                new MeshRenderer("cube") { Color = new Vector4(0.6f, 0.85f, 1.0f, 0.5f), ShaderId = "unlit" },
                                new Particle(bubbleVel, new Vector4(0, 0, 0, -0.15f), 1.5f, 0.3f),
                                new Lifetime(1.0f)
                            );
                        }
                        
                        // PERISCOPE WAKE — small V-shaped disturbance on water surface
                        Vector3 periPos = new Vector3(pos.X, 0.1f, pos.Z) + fwd * 3f;
                        _world.Create(
                            new Transform(periPos) { Scale = new Vector3(0.8f, 0.05f, 0.8f) },
                            new MeshRenderer("cube") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.35f), ShaderId = "unlit" },
                            new Particle(Vector3.Zero, new Vector4(0, 0, 0, -0.12f), 0.3f, -0.01f),
                            new Lifetime(1.2f)
                        );
                        // Wake sides
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 wakePos = periPos - fwd * 2f + right * side * 1.5f;
                            wakePos.Y = 0.08f;
                            _world.Create(
                                new Transform(wakePos) { Scale = new Vector3(0.5f, 0.04f, 1.2f) },
                                new MeshRenderer("cube") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.25f), ShaderId = "unlit" },
                                new Particle(Vector3.Zero, new Vector4(0, 0, 0, -0.1f), 0.2f, -0.005f),
                                new Lifetime(1.5f)
                            );
                        }
                    }
                }

                // Searchlights removed — invisible at naval zoom, cost not worth it

                // ============================================
                //  🔧 SUBSYSTEM DAMAGE VISUAL CUES
                // ============================================
                if (doSmoke && _world.Has<ShipSubsystems>(e))
                {
                    var subsys = _world.Get<ShipSubsystems>(e);

                    // ENGINE DAMAGE — sparks + steam venting from engine area (stern)
                    if (subsys.EngineHP < 70f)
                    {
                        Vector3 enginePos = pos - fwd * 6f + Vector3.UnitY * 1.5f;
                        float severity = 1.0f - subsys.EngineHP / 100f;

                        // Steam vent
                        SpawnSmoke(enginePos, 0.4f + severity * 0.6f,
                            new Vector4(0.7f, 0.75f, 0.8f, 0.25f + severity * 0.2f), 1.2f);

                        // Sparks
                        if (Random.Shared.NextSingle() < severity * 0.5f)
                        {
                            Vector3 sparkPos = enginePos + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 3f, 0,
                                (Random.Shared.NextSingle() - 0.5f) * 3f);
                            _world.Create(
                                new Transform(sparkPos) { Scale = new Vector3(0.08f) },
                                new MeshRenderer("cube") { Color = new Vector4(1.0f, 0.9f, 0.3f, 1.0f), ShaderId = "unlit" },
                                new Particle(
                                    new Vector3((Random.Shared.NextSingle() - 0.5f) * 4f,
                                        2f + Random.Shared.NextSingle() * 3f,
                                        (Random.Shared.NextSingle() - 0.5f) * 4f),
                                    new Vector4(0, 0, 0, -0.5f), 0.05f, -0.01f),
                                new Lifetime(0.4f)
                            );
                        }
                    }

                    // WEAPONS DAMAGE — flickering orange glow around turret area
                    if (subsys.WeaponsHP < 50f && Random.Shared.NextSingle() < 0.3f)
                    {
                        Vector3 turretPos = pos + fwd * 4f + Vector3.UnitY * 2.5f;
                        _world.Create(
                            new Transform(turretPos) { Scale = new Vector3(1.2f) },
                            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.5f, 0.1f, 0.3f), ShaderId = "unlit" },
                            new Particle(Vector3.UnitY * 0.5f, new Vector4(0, 0, 0, -0.6f), 0.5f, -0.1f),
                            new Lifetime(0.3f)
                        );
                    }

                    // STEERING DAMAGE — intermittent oil trail from rudder
                    if (subsys.SteeringHP < 60f && Random.Shared.NextSingle() < 0.4f)
                    {
                        Vector3 sternPos = pos - fwd * 8f;
                        sternPos.Y = 0.3f;
                        _world.Create(
                            new Transform(sternPos) { Scale = new Vector3(1.5f, 0.1f, 1.5f) },
                            new MeshRenderer("cube") { Color = new Vector4(0.05f, 0.03f, 0.01f, 0.4f), ShaderId = "unlit" },
                            new Particle(Vector3.Zero, new Vector4(0, 0, 0, -0.05f), 0.3f, 0.02f),
                            new Lifetime(1.5f)
                        );
                    }
                }

                // ============================================
                //  ⚓ SINKING VFX — water spray, bubbles, oil
                // ============================================
                if (ship.IsSinking && doWake)
                {
                    // WATER SPRAY — erupting from hull as it goes under
                    {
                        Vector3 sprayPos = pos + new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 20f,
                            MathF.Max(pos.Y, 0) + 1f,
                            (Random.Shared.NextSingle() - 0.5f) * 30f);
                        Vector3 sprayVel = new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 4f,
                            4f + Random.Shared.NextSingle() * 6f,
                            (Random.Shared.NextSingle() - 0.5f) * 4f);
                        _world.Create(
                            new Transform(sprayPos) { Scale = new Vector3(0.6f) },
                            new MeshRenderer("cube") { Color = new Vector4(0.7f, 0.85f, 1.0f, 0.5f), ShaderId = "unlit" },
                            new Particle(sprayVel, new Vector4(0, 0, 0, -0.3f), 0.3f, -0.02f),
                            new Lifetime(1.0f)
                        );
                    }

                    // BUBBLES — rising to surface (1 particle, was 3)
                    {
                        Vector3 bubblePos = pos + new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 15f,
                            pos.Y + Random.Shared.NextSingle() * 5f,
                            (Random.Shared.NextSingle() - 0.5f) * 25f);
                        float bubbleSize = 0.2f + Random.Shared.NextSingle() * 0.4f;
                        _world.Create(
                            new Transform(bubblePos) { Scale = new Vector3(bubbleSize) },
                            new MeshRenderer("cube") { Color = new Vector4(0.6f, 0.8f, 1.0f, 0.4f), ShaderId = "unlit" },
                            new Particle(
                                new Vector3((Random.Shared.NextSingle() - 0.5f) * 1f, 3f + Random.Shared.NextSingle() * 2f, (Random.Shared.NextSingle() - 0.5f) * 1f),
                                new Vector4(0, 0, 0, -0.1f), bubbleSize * 2f, 0.3f),
                            new Lifetime(1.5f)
                        );
                    }

                    // OIL SLICK — dark patches spreading on water surface
                    if (Random.Shared.NextSingle() < 0.3f)
                    {
                        Vector3 oilPos = new Vector3(
                            pos.X + (Random.Shared.NextSingle() - 0.5f) * 30f, 0.1f,
                            pos.Z + (Random.Shared.NextSingle() - 0.5f) * 40f);
                        float oilSize = 3f + Random.Shared.NextSingle() * 5f;
                        _world.Create(
                            new Transform(oilPos) { Scale = new Vector3(oilSize, 0.05f, oilSize) },
                            new MeshRenderer("cube") { Color = new Vector4(0.02f, 0.02f, 0.03f, 0.35f), ShaderId = "unlit" },
                            new Particle(Vector3.Zero, new Vector4(0, 0, 0, -0.02f), oilSize * 0.5f, 0.1f),
                            new Lifetime(2.0f)
                        );
                    }
                }

            });
        }

        private void SpawnSmoke(Vector3 pos, float size, Vector4 color, float lifetime)
        {
            Vector3 vel = new Vector3(
                (Random.Shared.NextSingle() - 0.5f) * 1.0f,
                1.5f + Random.Shared.NextSingle() * 2.0f, // Rise
                (Random.Shared.NextSingle() - 0.5f) * 1.0f);

            _world.Create(
                new Transform(pos) { Scale = new Vector3(size) },
                new MeshRenderer("sphere") { Color = color },
                new Particle(vel, color, lifetime, -0.3f),
                new Lifetime(lifetime)
            );
        }

        private void SpawnFire(Vector3 pos)
        {
            Vector3 vel = new Vector3(
                (Random.Shared.NextSingle() - 0.5f) * 1.5f,
                2.0f + Random.Shared.NextSingle() * 1.5f,
                (Random.Shared.NextSingle() - 0.5f) * 1.5f);

            Vector4 fireColor = Random.Shared.Next(2) == 0
                ? new Vector4(1.0f, 0.5f, 0.0f, 0.7f)  // Orange (dimmer)
                : new Vector4(0.9f, 0.25f, 0.05f, 0.7f); // Red-orange

            _world.Create(
                new Transform(pos) { Scale = new Vector3(0.4f) },
                new MeshRenderer("cube") { Color = fireColor },
                new Particle(vel, fireColor, 0.3f, 5.0f),
                new Lifetime(0.3f)
            );
        }
    }
}
