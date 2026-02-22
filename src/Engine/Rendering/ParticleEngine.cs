// ═══════════════════════════════════════════════════════════════
// GPU Particle Engine — Phase 41
// High-performance instanced particle system with emitter presets
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Runtime.InteropServices;

namespace Engine.Rendering;

// ─────────────────────────────────────────────────
// Particle Data
// ─────────────────────────────────────────────────

[StructLayout(LayoutKind.Sequential)]
public struct Particle
{
    public Vector3 Position;
    public float Life;          // Remaining life (0 = dead)
    public Vector3 Velocity;
    public float MaxLife;       // Initial lifetime
    public Vector4 Color;       // RGBA
    public float Size;
    public float Rotation;
    public float RotationSpeed;
    public float _pad;
}

// ─────────────────────────────────────────────────
// Emitter Configuration
// ─────────────────────────────────────────────────

public class ParticleEmitterConfig
{
    public string Name { get; set; } = "default";

    // Emission
    public int MaxParticles { get; set; } = 500;
    public float EmissionRate { get; set; } = 50f;    // Particles per second
    public float BurstCount { get; set; } = 0;        // One-shot burst count
    public float Duration { get; set; } = -1f;        // -1 = infinite

    // Lifetime
    public float LifetimeMin { get; set; } = 1.0f;
    public float LifetimeMax { get; set; } = 2.0f;

    // Position/Shape
    public EmitterShape Shape { get; set; } = EmitterShape.Point;
    public float ShapeRadius { get; set; } = 0.5f;
    public Vector3 ShapeSize { get; set; } = Vector3.One;

    // Velocity
    public Vector3 VelocityMin { get; set; } = new(-1, 1, -1);
    public Vector3 VelocityMax { get; set; } = new(1, 5, 1);
    public float SpeedMultiplier { get; set; } = 1.0f;

    // Forces
    public Vector3 Gravity { get; set; } = new(0, -9.81f, 0);
    public float Drag { get; set; } = 0.02f;
    public float Turbulence { get; set; } = 0f;

    // Size over lifetime
    public float SizeStart { get; set; } = 0.5f;
    public float SizeEnd { get; set; } = 0.1f;

    // Color over lifetime
    public Vector4 ColorStart { get; set; } = new(1, 1, 1, 1);
    public Vector4 ColorEnd { get; set; } = new(1, 1, 1, 0);

    // Rotation
    public float RotationMin { get; set; } = 0f;
    public float RotationMax { get; set; } = MathF.PI * 2f;
    public float RotationSpeedMax { get; set; } = 2f;

    // Rendering
    public ParticleBlendMode BlendMode { get; set; } = ParticleBlendMode.Additive;
    public bool FaceCamera { get; set; } = true;
    public int AtlasFrames { get; set; } = 1;   // Spritesheet animation frames
}

public enum EmitterShape { Point, Sphere, Box, Cone, Ring }
public enum ParticleBlendMode { Additive, AlphaBlend, Multiply }

// ─────────────────────────────────────────────────
// Particle Emitter Instance
// ─────────────────────────────────────────────────

public class ParticleEmitter
{
    public ParticleEmitterConfig Config { get; }
    public Vector3 Position { get; set; }
    public bool IsActive { get; set; } = true;

    internal Particle[] Particles;
    internal int AliveCount;
    internal float EmissionAccumulator;
    internal float ElapsedTime;
    internal Random Rng;

    public ParticleEmitter(ParticleEmitterConfig config, Vector3 position, int seed = 0)
    {
        Config = config;
        Position = position;
        Particles = new Particle[config.MaxParticles];
        Rng = new Random(seed == 0 ? Environment.TickCount : seed);
    }

    public void Burst(int count = -1)
    {
        int n = count > 0 ? count : (int)Config.BurstCount;
        for (int i = 0; i < n; i++) EmitOne();
    }

    internal void EmitOne()
    {
        // Find dead particle slot
        for (int i = 0; i < Particles.Length; i++)
        {
            if (Particles[i].Life <= 0)
            {
                ref var p = ref Particles[i];
                var cfg = Config;

                // Position based on shape
                p.Position = Position + GetShapeOffset(cfg);

                // Lifetime
                p.MaxLife = Lerp(cfg.LifetimeMin, cfg.LifetimeMax, (float)Rng.NextDouble());
                p.Life = p.MaxLife;

                // Velocity
                p.Velocity = new Vector3(
                    Lerp(cfg.VelocityMin.X, cfg.VelocityMax.X, (float)Rng.NextDouble()),
                    Lerp(cfg.VelocityMin.Y, cfg.VelocityMax.Y, (float)Rng.NextDouble()),
                    Lerp(cfg.VelocityMin.Z, cfg.VelocityMax.Z, (float)Rng.NextDouble())
                ) * cfg.SpeedMultiplier;

                // Size, Color, Rotation
                p.Size = cfg.SizeStart;
                p.Color = cfg.ColorStart;
                p.Rotation = Lerp(cfg.RotationMin, cfg.RotationMax, (float)Rng.NextDouble());
                p.RotationSpeed = (float)(Rng.NextDouble() * 2 - 1) * cfg.RotationSpeedMax;

                if (i >= AliveCount) AliveCount = i + 1;
                return;
            }
        }
    }

    private Vector3 GetShapeOffset(ParticleEmitterConfig cfg)
    {
        return cfg.Shape switch
        {
            EmitterShape.Sphere => RandomInSphere(cfg.ShapeRadius),
            EmitterShape.Box => new Vector3(
                (float)(Rng.NextDouble() * 2 - 1) * cfg.ShapeSize.X,
                (float)(Rng.NextDouble() * 2 - 1) * cfg.ShapeSize.Y,
                (float)(Rng.NextDouble() * 2 - 1) * cfg.ShapeSize.Z),
            EmitterShape.Cone => RandomInCone(cfg.ShapeRadius, 30f),
            EmitterShape.Ring => RandomOnRing(cfg.ShapeRadius),
            _ => Vector3.Zero
        };
    }

    private Vector3 RandomInSphere(float r)
    {
        float u = (float)Rng.NextDouble(), v = (float)Rng.NextDouble();
        float theta = u * MathF.PI * 2;
        float phi = MathF.Acos(2f * v - 1f);
        float rad = r * MathF.Cbrt((float)Rng.NextDouble());
        return new(rad * MathF.Sin(phi) * MathF.Cos(theta), rad * MathF.Cos(phi), rad * MathF.Sin(phi) * MathF.Sin(theta));
    }

    private Vector3 RandomInCone(float r, float angleDeg)
    {
        float angle = MathF.PI * angleDeg / 180f;
        float u = (float)Rng.NextDouble() * angle;
        float v = (float)Rng.NextDouble() * MathF.PI * 2;
        float rad = r * (float)Rng.NextDouble();
        return new(rad * MathF.Sin(u) * MathF.Cos(v), rad * MathF.Cos(u), rad * MathF.Sin(u) * MathF.Sin(v));
    }

    private Vector3 RandomOnRing(float r)
    {
        float angle = (float)Rng.NextDouble() * MathF.PI * 2;
        return new(MathF.Cos(angle) * r, 0, MathF.Sin(angle) * r);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}

// ─────────────────────────────────────────────────
// Particle Engine — Update + Render
// ─────────────────────────────────────────────────

public class ParticleEngine
{
    private readonly List<ParticleEmitter> _emitters = new();
    private readonly Queue<ParticleEmitter> _removeQueue = new();
    public const int MaxEmitters = 64;
    public const int MaxParticlesPerEmitter = 10000;

    public int ActiveEmitterCount => _emitters.Count;
    public int TotalAliveParticles => _emitters.Sum(e => e.AliveCount);

    public static ParticleEngine Instance { get; } = new();

    // ─── Presets ───

    private static readonly Dictionary<string, ParticleEmitterConfig> Presets = new()
    {
        ["fire"] = new ParticleEmitterConfig
        {
            Name = "fire", MaxParticles = 200, EmissionRate = 60,
            LifetimeMin = 0.3f, LifetimeMax = 1.0f,
            VelocityMin = new(-0.5f, 2, -0.5f), VelocityMax = new(0.5f, 5, 0.5f),
            Gravity = new(0, 1, 0), Drag = 0.05f,
            SizeStart = 0.8f, SizeEnd = 0.05f,
            ColorStart = new(1, 0.6f, 0.1f, 1), ColorEnd = new(0.8f, 0.1f, 0, 0),
            RotationSpeedMax = 3f, BlendMode = ParticleBlendMode.Additive,
            Shape = EmitterShape.Sphere, ShapeRadius = 0.3f
        },
        ["smoke"] = new ParticleEmitterConfig
        {
            Name = "smoke", MaxParticles = 150, EmissionRate = 25,
            LifetimeMin = 2f, LifetimeMax = 5f,
            VelocityMin = new(-0.3f, 0.5f, -0.3f), VelocityMax = new(0.3f, 2f, 0.3f),
            Gravity = new(0, 0.3f, 0), Drag = 0.08f,
            SizeStart = 0.5f, SizeEnd = 3f,
            ColorStart = new(0.4f, 0.4f, 0.4f, 0.6f), ColorEnd = new(0.6f, 0.6f, 0.6f, 0),
            RotationSpeedMax = 1f, BlendMode = ParticleBlendMode.AlphaBlend
        },
        ["spark"] = new ParticleEmitterConfig
        {
            Name = "spark", MaxParticles = 100, EmissionRate = 0, BurstCount = 30,
            LifetimeMin = 0.1f, LifetimeMax = 0.5f,
            VelocityMin = new(-8, -2, -8), VelocityMax = new(8, 12, 8),
            Gravity = new(0, -15, 0), Drag = 0.01f,
            SizeStart = 0.15f, SizeEnd = 0.02f,
            ColorStart = new(1, 0.9f, 0.5f, 1), ColorEnd = new(1, 0.4f, 0, 0),
            BlendMode = ParticleBlendMode.Additive
        },
        ["dust"] = new ParticleEmitterConfig
        {
            Name = "dust", MaxParticles = 80, EmissionRate = 20,
            LifetimeMin = 1f, LifetimeMax = 3f,
            VelocityMin = new(-1, 0, -1), VelocityMax = new(1, 1.5f, 1),
            Gravity = new(0, -0.5f, 0), Drag = 0.15f,
            SizeStart = 0.3f, SizeEnd = 1.5f,
            ColorStart = new(0.65f, 0.55f, 0.4f, 0.5f), ColorEnd = new(0.7f, 0.6f, 0.5f, 0),
            BlendMode = ParticleBlendMode.AlphaBlend,
            Shape = EmitterShape.Box, ShapeSize = new(2, 0.1f, 2)
        },
        ["rain"] = new ParticleEmitterConfig
        {
            Name = "rain", MaxParticles = 2000, EmissionRate = 500,
            LifetimeMin = 0.5f, LifetimeMax = 1.5f,
            VelocityMin = new(-0.5f, -15, -0.5f), VelocityMax = new(0.5f, -25, 0.5f),
            Gravity = Vector3.Zero, Drag = 0,
            SizeStart = 0.02f, SizeEnd = 0.02f,
            ColorStart = new(0.7f, 0.8f, 0.9f, 0.5f), ColorEnd = new(0.7f, 0.8f, 0.9f, 0.2f),
            BlendMode = ParticleBlendMode.AlphaBlend, FaceCamera = false,
            Shape = EmitterShape.Box, ShapeSize = new(50, 0, 50)
        },
        ["snow"] = new ParticleEmitterConfig
        {
            Name = "snow", MaxParticles = 1000, EmissionRate = 200,
            LifetimeMin = 3f, LifetimeMax = 8f,
            VelocityMin = new(-1, -1, -1), VelocityMax = new(1, -3, 1),
            Gravity = Vector3.Zero, Drag = 0.1f, Turbulence = 0.5f,
            SizeStart = 0.1f, SizeEnd = 0.1f,
            ColorStart = new(1, 1, 1, 0.8f), ColorEnd = new(1, 1, 1, 0.3f),
            BlendMode = ParticleBlendMode.AlphaBlend,
            Shape = EmitterShape.Box, ShapeSize = new(40, 0, 40)
        },
        ["debris"] = new ParticleEmitterConfig
        {
            Name = "debris", MaxParticles = 50, EmissionRate = 0, BurstCount = 20,
            LifetimeMin = 0.5f, LifetimeMax = 2f,
            VelocityMin = new(-6, 2, -6), VelocityMax = new(6, 12, 6),
            Gravity = new(0, -20, 0), Drag = 0.02f,
            SizeStart = 0.3f, SizeEnd = 0.3f,
            ColorStart = new(0.5f, 0.4f, 0.3f, 1), ColorEnd = new(0.4f, 0.35f, 0.25f, 0.5f),
            BlendMode = ParticleBlendMode.AlphaBlend,
            RotationSpeedMax = 8f
        },
        ["tracer"] = new ParticleEmitterConfig
        {
            Name = "tracer", MaxParticles = 30, EmissionRate = 0, BurstCount = 5,
            LifetimeMin = 0.05f, LifetimeMax = 0.2f,
            VelocityMin = new(-0.2f, -0.2f, -0.2f), VelocityMax = new(0.2f, 0.2f, 0.2f),
            Gravity = Vector3.Zero,
            SizeStart = 0.3f, SizeEnd = 0.05f,
            ColorStart = new(1, 0.95f, 0.5f, 1), ColorEnd = new(1, 0.5f, 0.1f, 0),
            BlendMode = ParticleBlendMode.Additive
        },
    };

    // ─── API ───

    public ParticleEmitter Spawn(string presetName, Vector3 position)
    {
        if (!Presets.TryGetValue(presetName, out var cfg))
        {
            Console.WriteLine($"[PARTICLE] Unknown preset: {presetName}");
            cfg = Presets["spark"];
        }
        return Spawn(cfg, position);
    }

    public ParticleEmitter Spawn(ParticleEmitterConfig config, Vector3 position)
    {
        if (_emitters.Count >= MaxEmitters)
        {
            // Remove oldest
            _emitters[0].IsActive = false;
            _emitters.RemoveAt(0);
        }

        var emitter = new ParticleEmitter(config, position);

        // Burst if configured
        if (config.BurstCount > 0)
            emitter.Burst();

        _emitters.Add(emitter);
        return emitter;
    }

    public void Update(float dt)
    {
        foreach (var emitter in _emitters)
        {
            if (!emitter.IsActive) { _removeQueue.Enqueue(emitter); continue; }

            var cfg = emitter.Config;
            emitter.ElapsedTime += dt;

            // Finite duration check
            if (cfg.Duration > 0 && emitter.ElapsedTime >= cfg.Duration)
            {
                emitter.IsActive = false;
                // Let particles die naturally, don't remove immediately
            }

            // Continuous emission
            if (cfg.EmissionRate > 0 && (cfg.Duration < 0 || emitter.ElapsedTime < cfg.Duration))
            {
                emitter.EmissionAccumulator += cfg.EmissionRate * dt;
                while (emitter.EmissionAccumulator >= 1f)
                {
                    emitter.EmitOne();
                    emitter.EmissionAccumulator -= 1f;
                }
            }

            // Update particles
            int alive = 0;
            for (int i = 0; i < emitter.Particles.Length; i++)
            {
                ref var p = ref emitter.Particles[i];
                if (p.Life <= 0) continue;

                p.Life -= dt;
                if (p.Life <= 0) { p.Life = 0; continue; }

                // Physics
                p.Velocity += cfg.Gravity * dt;
                p.Velocity *= (1f - cfg.Drag * dt);

                // Turbulence
                if (cfg.Turbulence > 0)
                {
                    float noise = MathF.Sin(p.Position.X * 3.7f + emitter.ElapsedTime * 2.1f) * cfg.Turbulence;
                    p.Velocity.X += noise * dt;
                    p.Velocity.Z += MathF.Cos(p.Position.Z * 4.3f + emitter.ElapsedTime * 1.8f) * cfg.Turbulence * dt;
                }

                p.Position += p.Velocity * dt;
                p.Rotation += p.RotationSpeed * dt;

                // Interpolate size and color
                float t = 1f - (p.Life / p.MaxLife);
                p.Size = cfg.SizeStart + (cfg.SizeEnd - cfg.SizeStart) * t;
                p.Color = Vector4.Lerp(cfg.ColorStart, cfg.ColorEnd, t);

                alive++;
            }

            emitter.AliveCount = alive;

            // Remove fully-dead emitters
            if (!emitter.IsActive && alive == 0)
                _removeQueue.Enqueue(emitter);
        }

        while (_removeQueue.Count > 0)
            _emitters.Remove(_removeQueue.Dequeue());
    }

    /// <summary>Get all active emitters for rendering.</summary>
    public IReadOnlyList<ParticleEmitter> GetEmitters() => _emitters;

    /// <summary>Register a custom preset.</summary>
    public void RegisterPreset(string name, ParticleEmitterConfig config)
    {
        Presets[name] = config;
    }

    public ParticleEmitterConfig? GetPreset(string name)
    {
        return Presets.TryGetValue(name, out var cfg) ? cfg : null;
    }

    public IEnumerable<string> GetPresetNames() => Presets.Keys;

    public void Clear()
    {
        _emitters.Clear();
        _removeQueue.Clear();
    }
}

// ─────────────────────────────────────────────────
// Particle Emitter Component — ECS integration
// ─────────────────────────────────────────────────

public struct ParticleEmitterComponent
{
    public string PresetName;
    public bool AutoPlay;
    public bool OneShot;

    public ParticleEmitterComponent(string preset, bool autoPlay = true, bool oneShot = false)
    {
        PresetName = preset;
        AutoPlay = autoPlay;
        OneShot = oneShot;
    }
}
