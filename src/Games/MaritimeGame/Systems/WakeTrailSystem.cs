using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    public class WakeTrailSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private Random _rnd = new Random();
        private float _spawnTimer = 0f;
        private float _smokeTimer = 0f;
        private const float SpawnInterval = 6.0f; // Wake particles every 6s
        private const float SmokeSpawnInterval = 0.4f; // Smoke clouds every 0.4s (thick!)
        private const float SmokeDuration = 15.0f; // Smoke lasts 15s
        private const float SmokeCooldownDuration = 45.0f; // 45s between deployments
        private QueryDescription _shipQuery;

        public WakeTrailSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
            _shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
        }

        public void Update(float dt)
        {
            _spawnTimer += dt;
            _smokeTimer += dt;

            // ══════════════════════════════════════════
            // 💨 SMOKE SCREEN PASS — runs at high frequency for thick clouds
            // ══════════════════════════════════════════
            if (_smokeTimer >= SmokeSpawnInterval)
            {
                _smokeTimer = 0f;
                _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
                {
                    if (h.IsDead || ship.IsSinking) return;

                    // Tick down smoke duration
                    if (ship.IsDeployingSmoke)
                    {
                        ship.SmokeTimer += SmokeSpawnInterval;
                        if (ship.SmokeTimer >= SmokeDuration)
                        {
                            // Smoke exhausted — disable and set cooldown
                            ship.IsDeployingSmoke = false;
                            ship.SmokeTimer = 0f;
                            ship.SmokeCooldown = SmokeCooldownDuration;
                            return;
                        }

                        // Spawn 2-3 thick smoke clouds at stern
                        int cloudCount = 2 + (_rnd.Next(2)); // 2 or 3
                        for (int i = 0; i < cloudCount; i++)
                        {
                            SpawnSmokeCloud(t.Position, t.Rotation, ship.Type);
                        }
                    }
                    else if (ship.SmokeCooldown > 0)
                    {
                        ship.SmokeCooldown -= SmokeSpawnInterval;
                    }
                });
            }

            // ══════════════════════════════════════════
            // 🌊 WAKE TRAIL PASS — throttled to reduce particle count
            // ══════════════════════════════════════════
            if (_spawnTimer < SpawnInterval) return;
            _spawnTimer = 0f;

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (h.IsDead) return;
                if (ship.Role == ShipRole.Atoll) return;
                
                Vector3 forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                float speed = 30.0f;
                
                float shipLength, shipBeam, shipHeight;
                switch (ship.Type)
                {
                    case ShipType.Battleship: shipLength = 251f; shipBeam = 36f; shipHeight = 45f; break;
                    case ShipType.Cruiser: shipLength = 205f; shipBeam = 24f; shipHeight = 35f; break;
                    case ShipType.Destroyer: shipLength = 115f; shipBeam = 14f; shipHeight = 25f; break;
                    case ShipType.TorpedoBoat: shipLength = 35f; shipBeam = 7f; shipHeight = 8f; break;
                    case ShipType.Submarine: shipLength = 67f; shipBeam = 8f; shipHeight = 12f; break;
                    case ShipType.Carrier: shipLength = 265f; shipBeam = 38f; shipHeight = 40f; break;
                    default: shipLength = 50f; shipBeam = 10f; shipHeight = 10f; break;
                }
                
                float halfLen = shipLength * 0.5f;
                float halfWidth = shipBeam * 0.5f;
                float funnelHeight = shipHeight * 0.6f;
                float funnelZ = -shipLength * 0.1f;

                // A. BOW WAVE
                if (_rnd.NextDouble() < 0.01)
                    SpawnBowWave(t.Position, t.Rotation, halfLen, halfWidth, speed);

                // B. FUNNEL SMOKE
                if (_rnd.NextDouble() < 0.01)
                    SpawnFunnelSmoke(t.Position, t.Rotation, funnelZ, funnelHeight, speed);

                // C. WAKE TRAIL (Stern Churn)
                if (_rnd.NextDouble() < 0.15)
                {
                    float sternZ = shipLength * 0.55f;
                    SpawnWakeParticle(t.Position, t.Rotation, sternZ, speed);
                }
            });
        }

        // ══════════════════════════════════════════
        // 💨 SMOKE SCREEN — Thick persistent clouds
        // ══════════════════════════════════════════
        private void SpawnSmokeCloud(Vector3 shipPos, Quaternion shipRot, ShipType type)
        {
            Vector3 backward = Vector3.Transform(-Vector3.UnitZ, shipRot);
            Vector3 right = Vector3.Transform(Vector3.UnitX, shipRot);

            // Spawn behind the ship with lateral spread
            float sternDist = type switch {
                ShipType.Destroyer => 60f,
                ShipType.TorpedoBoat => 20f,
                _ => 40f
            };

            Vector3 offset = backward * (sternDist + (float)_rnd.NextDouble() * 20f)
                + right * ((float)_rnd.NextDouble() - 0.5f) * 30f
                + Vector3.UnitY * (3f + (float)_rnd.NextDouble() * 5f);
            
            Vector3 spawnPos = shipPos + offset;

            // Slow rise + lateral drift (wind-like)
            Vector3 velocity = new Vector3(
                ((float)_rnd.NextDouble() - 0.5f) * 3f,
                2f + (float)_rnd.NextDouble() * 3f,
                ((float)_rnd.NextDouble() - 0.5f) * 3f);

            // Large thick clouds
            float scale = 25f + (float)_rnd.NextDouble() * 15f; // 25-40 units wide

            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(scale, scale * 0.6f, scale) },
                new MeshRenderer("sphere") { Color = new Vector4(0.6f, 0.62f, 0.65f, 0.55f), ShaderId = "unlit" },
                new Particle(velocity, new Vector4(0.5f, 0.5f, 0.5f, 0f), 8.0f, -0.2f),
                new Lifetime(8.0f)
            );
        }

        // ══════════════════════════════════════════
        // 🌊 BOW WAVE — V-shaped foam at the front
        // ══════════════════════════════════════════
        private void SpawnBowWave(Vector3 pos, Quaternion rot, float bowZ, float width, float speed)
        {
            bool left = _rnd.NextDouble() > 0.5;
            float sideSign = left ? -1 : 1;
            
            Vector3 forward = Vector3.Transform(-Vector3.UnitZ, rot);
            Vector3 right = Vector3.Transform(Vector3.UnitX, rot);
            
            Vector3 spawnPos = pos + (forward * bowZ) + (right * (width * sideSign * 0.8f));
            spawnPos.Y = 2.0f;

            Vector3 velocity = (right * sideSign * 5.0f) + (-forward * speed * 0.3f);
            float size = width * 0.08f + (float)_rnd.NextDouble() * width * 0.06f;

            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(size, 1.0f, size) },
                new MeshRenderer("cube") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.5f), ShaderId = "unlit" },
                new Particle(velocity, new Vector4(0.9f, 0.95f, 1.0f, 0.5f), 2.0f, -0.05f),
                new Lifetime(0.6f)
            );
        }

        // ══════════════════════════════════════════
        // 🏭 FUNNEL SMOKE — Engine exhaust
        // ══════════════════════════════════════════
        private void SpawnFunnelSmoke(Vector3 pos, Quaternion rot, float offZ, float offY, float speed)
        {
            Vector3 forward = Vector3.Transform(-Vector3.UnitZ, rot);
            Vector3 up = Vector3.UnitY;
            
            Vector3 spawnPos = pos + (forward * offZ) + (up * offY);
            Vector3 velocity = (-forward * speed * 0.2f) + (up * 1.5f); 
            float size = 0.5f + (float)_rnd.NextDouble() * 0.5f;

            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(size) },
                new MeshRenderer("cube") { Color = new Vector4(0.9f, 0.9f, 0.9f, 0.3f) },
                new Particle(velocity, new Vector4(0.7f, 0.7f, 0.7f, 0.4f), 2.0f, 0.2f),
                new Lifetime(0.6f)
            );
        }

        // ══════════════════════════════════════════
        // 🌊 STERN WAKE — Churning trail behind ship
        // ══════════════════════════════════════════
        private void SpawnWakeParticle(Vector3 shipPos, Quaternion shipRot, float distBehind, float speed)
        {
            Vector3 forwardVec = Vector3.Transform(Vector3.UnitZ, shipRot);
            Vector3 rightVec = Vector3.Transform(Vector3.UnitX, shipRot);
            
            Vector3 spawnPos = shipPos + (-forwardVec * distBehind);
            float lateral = ((float)_rnd.NextDouble() - 0.5f) * (distBehind * 0.1f);
            spawnPos += rightVec * lateral;
            spawnPos.Y = 2.0f;

            float size = distBehind * 0.02f + (float)_rnd.NextDouble() * distBehind * 0.02f;
            
            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(size, 1.0f, size * 1.5f) },
                new MeshRenderer("cube") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.5f), ShaderId = "unlit" },
                new Particle(Vector3.Zero, new Vector4(0.85f, 0.9f, 1.0f, 0.5f), 2.5f, 0.0f),
                new Lifetime(0.8f)
            );
        }
    }
}
