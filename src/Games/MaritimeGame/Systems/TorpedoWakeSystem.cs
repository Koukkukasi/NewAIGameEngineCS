using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// TorpedoWakeSystem — Spawns visible foam trails and bubble particles behind
    /// in-flight torpedoes. Torpedoes are identified as non-ballistic Projectile
    /// entities with long Lifetime (25s vs ~3s for shells).
    /// </summary>
    public class TorpedoWakeSystem : ISystem
    {
        private World _world;
        private Random _rnd = new Random();
        private float _spawnTimer = 0f;
        private const float SpawnInterval = 0.3f; // Spawn wake every 0.3s per torpedo
        private QueryDescription _torpedoQuery;

        public TorpedoWakeSystem(World world)
        {
            _world = world;
            _torpedoQuery = new QueryDescription().WithAll<Projectile, Transform, Lifetime>();
        }

        public void Update(float dt)
        {
            _spawnTimer += dt;
            if (_spawnTimer < SpawnInterval) return;
            _spawnTimer = 0f;

            _world.Query(in _torpedoQuery, (ref Projectile proj, ref Transform t, ref Lifetime life) =>
            {
                // Filter: Only torpedoes (non-ballistic, long lifetime = torpedo)
                // Shells are ballistic with ~3s lifetime; torpedoes are non-ballistic with 25s
                if (proj.IsBallistic) return;
                if (life.RemainingSeconds < 2.0f) return; // Skip nearly-expired torpedoes

                Vector3 pos = t.Position;

                // ══════════════════════════════════════════
                // 🫧 FOAM WAKE TRAIL — flat white streak on water surface
                // ══════════════════════════════════════════
                Vector3 foamPos = new Vector3(pos.X, 0.3f, pos.Z); // Just above water surface
                float foamSize = 3f + (float)_rnd.NextDouble() * 2f; // 3-5 units wide

                _world.Create(
                    new Transform(foamPos) { Scale = new Vector3(foamSize, 0.2f, foamSize * 1.5f) },
                    new MeshRenderer("cube") { Color = new Vector4(0.85f, 0.92f, 1.0f, 0.45f), ShaderId = "unlit" },
                    new Particle(Vector3.Zero, new Vector4(0.85f, 0.9f, 1.0f, 0f), 3.0f, 0f),
                    new Lifetime(3.0f) // Foam lingers for 3s after torpedo passes
                );

                // ══════════════════════════════════════════
                // 💨 BUBBLE TRAIL — small underwater particles
                // ══════════════════════════════════════════
                int bubbleCount = 1 + _rnd.Next(2); // 1-2 bubbles
                for (int i = 0; i < bubbleCount; i++)
                {
                    Vector3 bubbleOffset = new Vector3(
                        ((float)_rnd.NextDouble() - 0.5f) * 4f,
                        -1f + (float)_rnd.NextDouble() * 2f, // Slightly under/above water
                        ((float)_rnd.NextDouble() - 0.5f) * 4f);

                    Vector3 bubbleVel = new Vector3(
                        ((float)_rnd.NextDouble() - 0.5f) * 2f,
                        3f + (float)_rnd.NextDouble() * 4f, // Rise to surface
                        ((float)_rnd.NextDouble() - 0.5f) * 2f);

                    float bubbleSize = 0.8f + (float)_rnd.NextDouble() * 1.2f;

                    _world.Create(
                        new Transform(pos + bubbleOffset) { Scale = new Vector3(bubbleSize) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.7f, 0.85f, 1.0f, 0.35f), ShaderId = "unlit" },
                        new Particle(bubbleVel, new Vector4(0.8f, 0.9f, 1.0f, 0f), 1.5f, -0.5f),
                        new Lifetime(1.5f)
                    );
                }
            });
        }
    }
}
