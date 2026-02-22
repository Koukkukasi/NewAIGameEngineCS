using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class VFXSystem : ISystem
    {
        private World _world;
        private float _totalTime = 0;
        private const float FlashDuration = 0.15f;

        public VFXSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            _totalTime += dt;

            // 1. Impact Flash Logic
            var flashQuery = new QueryDescription().WithAll<Health, MeshRenderer, VFXComponent>();
            _world.Query(in flashQuery, (ref Health h, ref MeshRenderer mr, ref VFXComponent vfx) =>
            {
                if (h.LastHitTime > 0 && _totalTime - h.LastHitTime < FlashDuration)
                {
                    // Flash color (Yellow/White)
                    mr.Color = new Vector4(1, 1, 0, 1);
                }
                else
                {
                    // Restore Base Color
                    mr.Color = vfx.BaseColor;
                }
            });

            // 2. Floating Text Lifecycle
            var fctQuery = new QueryDescription().WithAll<FloatingText>();
            _world.Query(in fctQuery, (Entity e, ref FloatingText fct) =>
            {
                fct.Lifetime -= dt;
                if (fct.Lifetime <= 0)
                {
                    _world.Destroy(e);
                    return;
                }

                // Float Upwards
                fct.WorldPos += Vector3.UnitY * dt * 2.0f;
                // Fade Out
                fct.Color.W = fct.Lifetime / fct.MaxLifetime;
            });

            // 3. Projectile Trail Fading & Shrinking
            var trailQuery = new QueryDescription().WithAll<ProjectileTrail, Lifetime, Transform, MeshRenderer>();
            _world.Query(in trailQuery, (ref ProjectileTrail trail, ref Lifetime lt, ref Transform t, ref MeshRenderer mr) =>
            {
                float lifePercent = lt.RemainingSeconds / lt.TotalSeconds; // Assuming Lifetime has TotalSeconds
                
                // Fade Out
                mr.Color.W = trail.StartColor.W * lifePercent;
                
                // Shrink (Optional but looks cool)
                float initialScale = 0.8f;
                float currentScale = initialScale * lifePercent;
                t.Scale = new Vector3(currentScale, currentScale, currentScale);
            });

            // 4. PARTICLE SYSTEM 🌟
            // Lightweight visuals without Physics engine overhead
            var particleQuery = new QueryDescription().WithAll<Particle, Transform, Lifetime, MeshRenderer>();
            _world.Query(in particleQuery, (Entity e, ref Particle p, ref Transform t, ref Lifetime lt, ref MeshRenderer mr) =>
            {
                // Physics Integration (Explicit Euler)
                p.Velocity.Y -= p.Gravity * dt;
                t.Position += p.Velocity * dt;
                
                // Rotation (Spin only if moving — prevents stationary foam from tumbling)
                float velLen = p.Velocity.Length();
                if (velLen > 1.0f)
                    t.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.Normalize(p.Velocity), dt * 5.0f);
                
                // Color Fading
                float lifePct = lt.RemainingSeconds / p.MaxLifetime;
                mr.Color = Vector4.Lerp(p.EndColor, p.StartColor, lifePct);
                
                // Scale (Shrink over lifetime while preserving proportions)
                float scaleMul = lifePct;
                t.Scale *= (1.0f - dt * 0.3f); // Gradual shrink per frame instead of hard reset
            });
        }
    }
}
