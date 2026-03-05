using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Trauma-based screen shake system.
/// Adds camera perturbation from explosions, boss attacks, and impacts.
/// Uses Perlin noise for organic shake feel. 💥📷
/// </summary>
public class ScreenShakeSystem : ISystem
{
    private readonly World _world;
    private float _trauma = 0;
    private float _time = 0;
    private const float DECAY_RATE = 1.5f;       // Trauma decays per second
    private const float MAX_OFFSET = 2.0f;        // Max camera offset in units
    private const float MAX_ROTATION = 0.05f;     // Max camera rotation in radians
    private const float FREQUENCY = 15.0f;        // Shake frequency

    /// <summary>Current shake offset to apply to camera position.</summary>
    public Vector3 ShakeOffset { get; private set; }
    
    /// <summary>Current shake rotation to apply to camera.</summary>
    public float ShakeRotation { get; private set; }

    /// <summary>Current trauma level (0-1).</summary>
    public float Trauma => _trauma;

    public ScreenShakeSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _time += dt;

        // Decay trauma over time
        _trauma = MathF.Max(0, _trauma - DECAY_RATE * dt);

        if (_trauma <= 0.001f)
        {
            ShakeOffset = Vector3.Zero;
            ShakeRotation = 0;
            return;
        }

        // Shake intensity is trauma² for punch feel
        float shake = _trauma * _trauma;

        // Perlin-style noise using sin waves at different frequencies
        float noiseX = MathF.Sin(_time * FREQUENCY) * MathF.Cos(_time * FREQUENCY * 0.7f + 1.3f);
        float noiseY = MathF.Sin(_time * FREQUENCY * 1.3f + 2.1f) * MathF.Cos(_time * FREQUENCY * 0.5f);
        float noiseZ = MathF.Sin(_time * FREQUENCY * 0.9f + 3.7f) * MathF.Cos(_time * FREQUENCY * 1.1f);
        float noiseR = MathF.Sin(_time * FREQUENCY * 0.8f + 5.3f);

        ShakeOffset = new Vector3(
            noiseX * MAX_OFFSET * shake,
            noiseY * MAX_OFFSET * shake * 0.5f, // Less vertical shake
            noiseZ * MAX_OFFSET * shake
        );

        ShakeRotation = noiseR * MAX_ROTATION * shake;
    }

    /// <summary>
    /// Add trauma from a game event (explosion, hit, etc.).
    /// Amount is clamped to [0, 1] total.
    /// </summary>
    public void AddTrauma(float amount)
    {
        _trauma = MathF.Min(1.0f, _trauma + amount);
    }

    /// <summary>
    /// Add trauma scaled by distance from the event source.
    /// Closer = more shake.
    /// </summary>
    public void AddTraumaAtPosition(Vector3 eventPos, Vector3 cameraPos, float amount, float maxRange = 50f)
    {
        float dist = Vector3.Distance(eventPos, cameraPos);
        if (dist >= maxRange) return;

        float falloff = 1.0f - (dist / maxRange);
        AddTrauma(amount * falloff * falloff); // Quadratic falloff
    }
}
