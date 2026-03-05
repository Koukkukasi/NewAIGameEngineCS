// ═══════════════════════════════════════════════════════════════
// Water Renderer — Phase 56
// Animated water rendering with Gerstner waves
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using Arch.Core;

namespace Engine.Rendering;

// ─────────────────────────────────────────────────
// Water Body Component
// ─────────────────────────────────────────────────

public struct WaterBody
{
    public Vector3 Center;
    public Vector2 Size;           // Width x Length of water surface
    public float WaveHeight;
    public float WaveFrequency;
    public float WaveSpeed;
    public Vector4 ShallowColor;
    public Vector4 DeepColor;
    public float FresnelPower;
    public float FoamIntensity;
    public float NormalMapScale;
    public int MeshResolution;     // Vertices per side
    public WaterPreset Preset;
    public bool IsActive;

    public WaterBody(WaterPreset preset)
    {
        Center = Vector3.Zero;
        Size = new Vector2(100, 100);
        MeshResolution = 64;
        IsActive = true;

        switch (preset)
        {
            case WaterPreset.Ocean:
                WaveHeight = 0.8f;
                WaveFrequency = 0.15f;
                WaveSpeed = 1.5f;
                ShallowColor = new(0.1f, 0.5f, 0.6f, 0.85f);
                DeepColor = new(0.02f, 0.08f, 0.2f, 0.95f);
                FresnelPower = 3f;
                FoamIntensity = 0.6f;
                NormalMapScale = 0.05f;
                break;
            case WaterPreset.River:
                WaveHeight = 0.2f;
                WaveFrequency = 0.4f;
                WaveSpeed = 2.5f;
                ShallowColor = new(0.15f, 0.45f, 0.4f, 0.8f);
                DeepColor = new(0.05f, 0.15f, 0.2f, 0.9f);
                FresnelPower = 2.5f;
                FoamIntensity = 0.8f;
                NormalMapScale = 0.08f;
                break;
            case WaterPreset.Lake:
                WaveHeight = 0.1f;
                WaveFrequency = 0.25f;
                WaveSpeed = 0.5f;
                ShallowColor = new(0.12f, 0.4f, 0.45f, 0.75f);
                DeepColor = new(0.03f, 0.1f, 0.18f, 0.92f);
                FresnelPower = 4f;
                FoamIntensity = 0.1f;
                NormalMapScale = 0.04f;
                break;
            case WaterPreset.Swamp:
                WaveHeight = 0.05f;
                WaveFrequency = 0.1f;
                WaveSpeed = 0.2f;
                ShallowColor = new(0.18f, 0.3f, 0.15f, 0.9f);
                DeepColor = new(0.05f, 0.1f, 0.05f, 0.95f);
                FresnelPower = 2f;
                FoamIntensity = 0.3f;
                NormalMapScale = 0.03f;
                break;
            default:
                WaveHeight = 0.5f;
                WaveFrequency = 0.3f;
                WaveSpeed = 1f;
                ShallowColor = new(0.1f, 0.5f, 0.6f, 0.85f);
                DeepColor = new(0.02f, 0.1f, 0.25f, 0.95f);
                FresnelPower = 3f;
                FoamIntensity = 0.4f;
                NormalMapScale = 0.05f;
                break;
        }
        Preset = preset;
    }
}

public enum WaterPreset { Ocean, River, Lake, Swamp }

// ─────────────────────────────────────────────────
// Gerstner Waves (CPU or shader-side)
// ─────────────────────────────────────────────────

public struct GerstnerWave
{
    public Vector2 Direction;  // Normalized wave direction
    public float Amplitude;
    public float Wavelength;
    public float Speed;
    public float Steepness;    // 0-1, controls Gerstner wave steepness (Q parameter)

    public static GerstnerWave[] OceanDefault => new[]
    {
        new GerstnerWave { Direction = Vector2.Normalize(new(1, 0.3f)), Amplitude = 0.4f, Wavelength = 8f, Speed = 1.2f, Steepness = 0.5f },
        new GerstnerWave { Direction = Vector2.Normalize(new(0.5f, 1f)), Amplitude = 0.25f, Wavelength = 5f, Speed = 1.5f, Steepness = 0.4f },
        new GerstnerWave { Direction = Vector2.Normalize(new(-0.3f, 0.8f)), Amplitude = 0.15f, Wavelength = 3f, Speed = 1.8f, Steepness = 0.3f },
        new GerstnerWave { Direction = Vector2.Normalize(new(0.7f, -0.5f)), Amplitude = 0.08f, Wavelength = 2f, Speed = 2.2f, Steepness = 0.2f },
    };

    public static GerstnerWave[] CalmDefault => new[]
    {
        new GerstnerWave { Direction = Vector2.Normalize(new(1, 0)), Amplitude = 0.05f, Wavelength = 12f, Speed = 0.5f, Steepness = 0.2f },
        new GerstnerWave { Direction = Vector2.Normalize(new(0, 1)), Amplitude = 0.03f, Wavelength = 8f, Speed = 0.3f, Steepness = 0.1f },
    };
}

// ─────────────────────────────────────────────────
// Water Renderer
// ─────────────────────────────────────────────────

public class WaterRenderer
{
    private readonly World _world;
    private float _time;
    private GerstnerWave[] _waves = GerstnerWave.OceanDefault;

    public static WaterRenderer? Instance { get; private set; }

    /// <summary>Dynamic wave height multiplier — set by WeatherSystem based on SeaState.
    /// 1.0 = default, 2.0 = stormy (double height), 0.5 = calm</summary>
    public static float WaveAmplitudeMultiplier { get; set; } = 1.0f;

    public GerstnerWave[] Waves
    {
        get => _waves;
        set => _waves = value;
    }

    public WaterRenderer(World world)
    {
        _world = world;
        Instance = this;
        Console.WriteLine("[WATER] Water renderer initialized");
    }

    // ─── CPU Wave Computation ───

    /// <summary>Compute wave displacement at a world XZ position.</summary>
    public Vector3 GetWaveDisplacement(float x, float z, float time)
    {
        float dx = 0, dy = 0, dz = 0;
        float ampScale = WaveAmplitudeMultiplier;

        foreach (var wave in _waves)
        {
            float amp = wave.Amplitude * ampScale;
            float k = 2f * MathF.PI / wave.Wavelength;
            float c = MathF.Sqrt(9.81f / k); // Phase speed
            float phase = k * (wave.Direction.X * x + wave.Direction.Y * z) - c * wave.Speed * time;
            float Q = wave.Steepness / (k * amp * _waves.Length);

            dx += Q * amp * wave.Direction.X * MathF.Cos(phase);
            dy += amp * MathF.Sin(phase);
            dz += Q * amp * wave.Direction.Y * MathF.Cos(phase);
        }

        return new Vector3(dx, dy, dz);
    }

    /// <summary>Compute wave normal at a world XZ position.</summary>
    public Vector3 GetWaveNormal(float x, float z, float time)
    {
        float nx = 0, ny = 0, nz = 0;
        float ampScale = WaveAmplitudeMultiplier;

        foreach (var wave in _waves)
        {
            float amp = wave.Amplitude * ampScale;
            float k = 2f * MathF.PI / wave.Wavelength;
            float c = MathF.Sqrt(9.81f / k);
            float phase = k * (wave.Direction.X * x + wave.Direction.Y * z) - c * wave.Speed * time;

            float sinPhase = MathF.Sin(phase);
            float cosPhase = MathF.Cos(phase);

            nx -= wave.Direction.X * k * amp * cosPhase;
            nz -= wave.Direction.Y * k * amp * cosPhase;
            ny += wave.Steepness * k * amp * sinPhase;
        }

        return Vector3.Normalize(new Vector3(nx, 1f - ny, nz));
    }

    /// <summary>Get the water surface height at a given world position.</summary>
    public float GetHeightAtPosition(float x, float z)
    {
        var disp = GetWaveDisplacement(x, z, _time);
        return disp.Y;
    }

    // ─── Update ───

    public void Update(float dt)
    {
        _time += dt;
    }

    // ─── Mesh Generation ───

    /// <summary>Generate water mesh vertices for a water body.</summary>
    public (float[] vertices, uint[] indices) GenerateWaterMesh(WaterBody water, float time)
    {
        int resolution = Math.Max(water.MeshResolution, 4);
        int vertexCount = resolution * resolution;
        int indexCount = (resolution - 1) * (resolution - 1) * 6;

        // Each vertex: position(3) + normal(3) + texcoord(2) = 8 floats
        var vertices = new float[vertexCount * 8];
        var indices = new uint[indexCount];

        float halfW = water.Size.X * 0.5f;
        float halfL = water.Size.Y * 0.5f;

        int vi = 0;
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float u = (float)x / (resolution - 1);
                float v = (float)z / (resolution - 1);

                float worldX = water.Center.X + (u - 0.5f) * water.Size.X;
                float worldZ = water.Center.Z + (v - 0.5f) * water.Size.Y;

                // Apply Gerstner displacement
                var disp = GetWaveDisplacement(worldX, worldZ, time);
                var normal = GetWaveNormal(worldX, worldZ, time);

                // Position
                vertices[vi * 8 + 0] = worldX + disp.X;
                vertices[vi * 8 + 1] = water.Center.Y + disp.Y;
                vertices[vi * 8 + 2] = worldZ + disp.Z;

                // Normal
                vertices[vi * 8 + 3] = normal.X;
                vertices[vi * 8 + 4] = normal.Y;
                vertices[vi * 8 + 5] = normal.Z;

                // TexCoord
                vertices[vi * 8 + 6] = u;
                vertices[vi * 8 + 7] = v;

                vi++;
            }
        }

        // Indices (triangle strip → triangles)
        int ii = 0;
        for (int z = 0; z < resolution - 1; z++)
        {
            for (int x = 0; x < resolution - 1; x++)
            {
                uint topLeft = (uint)(z * resolution + x);
                uint topRight = topLeft + 1;
                uint bottomLeft = topLeft + (uint)resolution;
                uint bottomRight = bottomLeft + 1;

                indices[ii++] = topLeft;
                indices[ii++] = bottomLeft;
                indices[ii++] = topRight;
                indices[ii++] = topRight;
                indices[ii++] = bottomLeft;
                indices[ii++] = bottomRight;
            }
        }

        return (vertices, indices);
    }

    // ─── Shader Setup ───

    /// <summary>Configure shader uniforms for water rendering.</summary>
    public void SetupShaderUniforms(Shader shader, WaterBody water)
    {
        shader.SetUniform("uTime", _time);
        shader.SetUniform("u_waveHeight", water.WaveHeight);
        shader.SetUniform("u_waveFrequency", water.WaveFrequency);
        shader.SetUniform("u_shallowColor", water.ShallowColor);
        shader.SetUniform("u_deepColor", water.DeepColor);
        shader.SetUniform("u_fresnelPower", water.FresnelPower);

        // Pass Gerstner wave parameters
        for (int i = 0; i < Math.Min(_waves.Length, 4); i++)
        {
            string prefix = $"u_wave{i}_";
            shader.SetUniform($"{prefix}dir", new Vector3(_waves[i].Direction.X, 0, _waves[i].Direction.Y));
            shader.SetUniform($"{prefix}amp", _waves[i].Amplitude);
            shader.SetUniform($"{prefix}wavelength", _waves[i].Wavelength);
            shader.SetUniform($"{prefix}speed", _waves[i].Speed);
            shader.SetUniform($"{prefix}steepness", _waves[i].Steepness);
        }
    }

    // ─── ECS Integration ───

    /// <summary>Render all water bodies in the world.</summary>
    public void RenderWaterBodies(Action<WaterBody, float[], uint[]> renderCallback)
    {
        var query = new QueryDescription().WithAll<WaterBody>();
        _world.Query(query, (ref WaterBody water) =>
        {
            if (!water.IsActive) return;
            var (verts, inds) = GenerateWaterMesh(water, _time);
            renderCallback(water, verts, inds);
        });
    }

    // ─── Helpers ───

    /// <summary>Create a quick water body entity in the world.</summary>
    public Entity CreateWaterEntity(Vector3 center, Vector2 size, WaterPreset preset = WaterPreset.Ocean)
    {
        var water = new WaterBody(preset)
        {
            Center = center,
            Size = size,
        };
        return _world.Create(water);
    }
}
