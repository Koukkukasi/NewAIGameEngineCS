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
        private const float SpawnInterval = 0.5f; // Spawn every 500ms — balanced for performance

        public WakeTrailSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        public void Update(float dt)
        {
            _spawnTimer += dt;
            if (_spawnTimer < SpawnInterval) return; // Throttle particle spawning
            _spawnTimer = 0f;

            var query = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (h.IsDead) return;
                if (ship.Role == ShipRole.Atoll) return; // Atolls don't move
                
                // Use transform forward direction (ships always move forward)
                Vector3 forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                float speed = 30.0f; // Assume constant cruising speed for visual purposes
                
                // GLB models are baked at real dimensions, t.Scale is always (1,1,1)
                // Use ship type to get actual model dimensions for proper offsets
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

                // A. BOW WAVE (Foam at the front)
                if (_rnd.NextDouble() < 0.15)
                {
                    SpawnBowWave(t.Position, t.Rotation, halfLen, halfWidth, speed);
                }

                // B. FUNNEL SMOKE (Engine running)
                if (_rnd.NextDouble() < 0.08)
                {
                    SpawnFunnelSmoke(t.Position, t.Rotation, funnelZ, funnelHeight, speed);
                }

                // C. WAKE TRAIL (Stern Churn) — always spawn 1 per ship
                float sternZ = shipLength * 0.55f;
                SpawnWakeParticle(t.Position, t.Rotation, sternZ, speed);

                // D. SMOKE SCREEN TACTIC (Heavy Obscuring Smoke) 💨
                if (ship.IsDeployingSmoke)
                {
                    if (_rnd.NextDouble() < 0.6) 
                    {
                        SpawnSmokeParticle(t.Position, t.Rotation);
                    }
                }
            });
        }

        private void SpawnBowWave(Vector3 pos, Quaternion rot, float bowZ, float width, float speed)
        {
            // Spawn at bow, moving out
            bool left = _rnd.NextDouble() > 0.5;
            float sideSign = left ? -1 : 1;
            
            Vector3 forward = Vector3.Transform(-Vector3.UnitZ, rot);
            Vector3 right = Vector3.Transform(Vector3.UnitX, rot);
            
            Vector3 spawnPos = pos + (forward * bowZ) + (right * (width * sideSign * 0.8f));
            spawnPos.Y = 2.0f; // Above wave crests

            Vector3 velocity = (right * sideSign * 5.0f) + (-forward * speed * 0.3f);
            
            // Scale particle to ship beam width — many small spheres = foam
            float size = width * 0.08f + (float)_rnd.NextDouble() * width * 0.06f;

            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(size, 1.0f, size) },
                new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.5f), ShaderId = "unlit" },
                new Particle(velocity, new Vector4(0.9f, 0.95f, 1.0f, 0.5f), 2.0f, -0.05f),
                new Lifetime(1.0f)
            );
        }

        private void SpawnFunnelSmoke(Vector3 pos, Quaternion rot, float offZ, float offY, float speed)
        {
            Vector3 forward = Vector3.Transform(-Vector3.UnitZ, rot);
            Vector3 up = Vector3.UnitY;
            
            Vector3 spawnPos = pos + (forward * offZ) + (up * offY);
            
            // Smoke drifts back opposite to movement + wind
            Vector3 velocity = (-forward * speed * 0.2f) + (up * 1.5f); 
            
            float size = 0.5f + (float)_rnd.NextDouble() * 0.5f;

            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(size) },
                new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.9f, 0.9f, 0.3f) },
                new Particle(velocity, new Vector4(0.7f, 0.7f, 0.7f, 0.4f), 2.0f, 0.2f),
                new Lifetime(1.0f)
            );
        }

        private void SpawnWakeParticle(Vector3 shipPos, Quaternion shipRot, float distBehind, float speed)
        {
            Vector3 backward = Vector3.Transform(Vector3.UnitZ, shipRot); // Z+ is backward in model space? 
            // Wait, standard: Z- is forward. So Z+ is backward.
            // Model: Bow is Z+. 
            // So Backward is Z-. 
            // Let's check rotation. 
            // If Bow is Z+, transform of (0,0,1) is Forward.
            // So Backward is (0,0,-1). 
            // Let's match existing: "Vector3 backward = Vector3.Transform(-Vector3.UnitZ, shipRot);"
            // -UnitZ is (0,0,-1). 
            // I'll stick to logic:
            
            Vector3 forwardVec = Vector3.Transform(Vector3.UnitZ, shipRot); // Bow direction (Z+)
            Vector3 rightVec = Vector3.Transform(Vector3.UnitX, shipRot);

            // Stern is at -Z relative to center?
            // "shipScale.Z * 3" logic in Program.cs.
            // If Z+ is Bow, then Stern is at -Z.
            // So to go BEHIND stern, we need to go in -Z direction. i.e. (0,0,-1).
            
            Vector3 spawnPos = shipPos + (-forwardVec * distBehind);
            
            // Random spread
            float lateral = ((float)_rnd.NextDouble() - 0.5f) * (distBehind * 0.1f); // Narrower
            spawnPos += rightVec * lateral;
            spawnPos.Y = 2.0f; // Above wave crests

            // Foam — flattened spheres scaled to ship
            float size = distBehind * 0.02f + (float)_rnd.NextDouble() * distBehind * 0.02f;
            
            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(size, 1.0f, size * 1.5f) },
                new MeshRenderer("sphere") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.5f), ShaderId = "unlit" },
                new Particle(Vector3.Zero, new Vector4(0.85f, 0.9f, 1.0f, 0.5f), 2.5f, 0.0f),
                new Lifetime(1.5f)
            );
        }

        private void SpawnSmokeParticle(Vector3 shipPos, Quaternion shipRot)
        {
            Vector3 backward = Vector3.Transform(-Vector3.UnitZ, shipRot);
            Vector3 offset = (backward * 2.0f) + new Vector3(
                ((float)_rnd.NextDouble() - 0.5f) * 4f, 
                2.0f, 
                ((float)_rnd.NextDouble() - 0.5f) * 4f);
            
            Vector3 spawnPos = shipPos + offset;
            
            Vector3 velocity = new Vector3(
                ((float)_rnd.NextDouble() - 0.5f) * 1.5f,
                3.0f + (float)_rnd.NextDouble() * 3.0f, 
                ((float)_rnd.NextDouble() - 0.5f) * 1.5f);

            float scale = 2.0f + (float)_rnd.NextDouble() * 2.0f;

            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(scale) },
                new MeshRenderer("sphere") { Color = new Vector4(0.3f, 0.3f, 0.3f, 0.5f) }, 
                new Particle(velocity, new Vector4(0, 0, 0, -0.1f), 4.0f, -0.3f), 
                new Lifetime(3.0f)
            );
        }
    }
}
