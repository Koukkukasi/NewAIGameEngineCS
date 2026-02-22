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

        public ShipVFXSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            _time += dt;
            _wakeTimer += dt;
            _smokeTimer += dt;

            bool doWake = _wakeTimer >= 0.8f;     // Wake particles every 800ms
            bool doSmoke = _smokeTimer >= 0.8f;   // Smoke/fire every 800ms
            bool doHeavySmoke = _smokeTimer >= 0.4f; // Heavy damage gets extra smoke

            if (doWake) _wakeTimer = 0;
            if (doSmoke) _smokeTimer = 0;

            var query = new QueryDescription().WithAll<ShipComponent, Transform, Health, RigidBody>();
            
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref RigidBody rb) =>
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
                        // MODERATE DAMAGE — grey smoke rising from 2 points
                        SpawnSmoke(smokeOrigin, 1.0f, new Vector4(0.4f, 0.4f, 0.4f, 0.45f), 2.0f);
                        SpawnSmoke(smokeOrigin + fwd * 4f, 0.7f, new Vector4(0.35f, 0.35f, 0.35f, 0.35f), 1.8f);
                    }
                    else if (hpPct > 0.10f)
                    {
                        // HEAVY DAMAGE — 3 dark smoke columns + spreading fires
                        SpawnSmoke(smokeOrigin, 1.5f, new Vector4(0.15f, 0.15f, 0.15f, 0.6f), 3.0f);
                        SpawnSmoke(smokeOrigin + fwd * 5f, 1.2f, new Vector4(0.2f, 0.2f, 0.2f, 0.5f), 2.5f);
                        SpawnSmoke(smokeOrigin - fwd * 4f, 1.0f, new Vector4(0.18f, 0.18f, 0.18f, 0.45f), 2.0f);
                        
                        // Multiple fires across the ship
                        for (int f = 0; f < 2; f++)
                        {
                            SpawnFire(smokeOrigin + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 6f, -1f,
                                (Random.Shared.NextSingle() - 0.5f) * 6f));
                        }
                        
                        // Ember particles drifting upward (just 1)
                        {
                            Vector3 emberPos = smokeOrigin + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 8f,
                                Random.Shared.NextSingle() * 2f,
                                (Random.Shared.NextSingle() - 0.5f) * 8f);
                            _world.Create(
                                new Transform(emberPos) { Scale = new Vector3(0.15f) },
                                new MeshRenderer("cube") { Color = new Vector4(1.0f, 0.6f, 0.1f, 0.8f), ShaderId = "unlit" },
                                new Particle(
                                    new Vector3((Random.Shared.NextSingle() - 0.5f) * 2f, 3f + Random.Shared.NextSingle() * 2f, (Random.Shared.NextSingle() - 0.5f) * 2f),
                                    new Vector4(0, 0, 0, -0.3f), 0.1f, -0.02f),
                                new Lifetime(1.5f)
                            );
                        }
                    }
                    else
                    {
                        // CRITICAL — massive black smoke, raging fires, listing
                        SpawnSmoke(smokeOrigin, 2.5f, new Vector4(0.08f, 0.08f, 0.08f, 0.7f), 4.0f);
                        SpawnSmoke(smokeOrigin + fwd * 6f, 2.0f, new Vector4(0.1f, 0.1f, 0.1f, 0.65f), 3.5f);
                        SpawnSmoke(smokeOrigin - fwd * 5f, 1.8f, new Vector4(0.06f, 0.06f, 0.06f, 0.6f), 3.0f);
                        
                        // Raging fires across entire deck
                        for (int f = 0; f < 3; f++)
                        {
                            SpawnFire(smokeOrigin + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 10f, -1f + Random.Shared.NextSingle(),
                                (Random.Shared.NextSingle() - 0.5f) * 10f));
                        }

                        // 🛳️ LISTING — tilt the ship (rotate around forward axis)
                        float listAngle = MathF.Sin(_time * 0.3f) * 0.26f; // ~15 degrees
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
                        new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.45f), ShaderId = "unlit" },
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
                            new MeshRenderer("sphere") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.4f), ShaderId = "unlit" },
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
                        // BUBBLES — rising from sub position to surface
                        for (int b = 0; b < 2; b++)
                        {
                            Vector3 bubblePos = pos + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 4f,
                                Random.Shared.NextSingle() * 2f,
                                (Random.Shared.NextSingle() - 0.5f) * 4f);
                            
                            float bubbleSize = 0.15f + Random.Shared.NextSingle() * 0.25f;
                            Vector3 bubbleVel = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 0.5f,
                                2.0f + Random.Shared.NextSingle() * 1.5f,  // Rise to surface
                                (Random.Shared.NextSingle() - 0.5f) * 0.5f);
                            
                            _world.Create(
                                new Transform(bubblePos) { Scale = new Vector3(bubbleSize) },
                                new MeshRenderer("sphere") { Color = new Vector4(0.6f, 0.85f, 1.0f, 0.5f), ShaderId = "unlit" },
                                new Particle(bubbleVel, new Vector4(0, 0, 0, -0.15f), 1.5f, 0.3f),
                                new Lifetime(1.5f)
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
