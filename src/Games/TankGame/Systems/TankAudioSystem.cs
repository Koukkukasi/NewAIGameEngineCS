using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;
using Engine.Services;

namespace TankGame.Systems;

/// <summary>
/// Procedural sound effects for tank battles.
/// Generates WAV buffers in-memory (no files needed) and plays positional audio.
/// </summary>
public class TankAudioSystem : ISystem
{
    private readonly World _world;
    private readonly AudioService _audio;
    private int _lastKillFeedCount = 0;

    public TankAudioSystem(World world, AudioService audio)
    {
        _world = world;
        _audio = audio;
        GenerateSounds();
    }

    private void GenerateSounds()
    {
        const int rate = 22050;

        // === CANNON FIRE — low thump + noise burst (0.25s) ===
        {
            int samples = (int)(rate * 0.25);
            byte[] pcm = new byte[samples * 2];
            var rnd = new Random(42);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / rate;
                float env = MathF.Exp(-t * 12f); // Fast decay
                float tone = MathF.Sin(t * 80f * MathF.PI * 2f) * 0.6f; // Low 80Hz thump
                float noise = ((float)rnd.NextDouble() * 2f - 1f) * 0.4f; // White noise
                float sample = (tone + noise) * env;
                short val = (short)(Math.Clamp(sample, -1f, 1f) * 32000);
                pcm[i * 2] = (byte)(val & 0xFF);
                pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            _audio.LoadSoundFromBuffer("tank_fire", pcm, rate);
        }

        // === EXPLOSION — heavy noise burst with low rumble (0.5s) ===
        {
            int samples = (int)(rate * 0.5);
            byte[] pcm = new byte[samples * 2];
            var rnd = new Random(77);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / rate;
                float env = MathF.Exp(-t * 6f);
                float rumble = MathF.Sin(t * 40f * MathF.PI * 2f) * 0.5f;
                float noise = ((float)rnd.NextDouble() * 2f - 1f) * 0.5f;
                float crackle = MathF.Sin(t * 200f * MathF.PI * 2f) * MathF.Exp(-t * 20f) * 0.3f;
                float sample = (rumble + noise + crackle) * env;
                short val = (short)(Math.Clamp(sample, -1f, 1f) * 32000);
                pcm[i * 2] = (byte)(val & 0xFF);
                pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            _audio.LoadSoundFromBuffer("tank_explode", pcm, rate);
        }

        // === RICOCHET — descending sine sweep (0.15s) ===
        {
            int samples = (int)(rate * 0.15);
            byte[] pcm = new byte[samples * 2];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / rate;
                float env = MathF.Exp(-t * 15f);
                float freq = 4000f - t * 20000f; // Sweep from 4kHz down
                float sample = MathF.Sin(t * freq * MathF.PI * 2f) * env * 0.4f;
                short val = (short)(Math.Clamp(sample, -1f, 1f) * 32000);
                pcm[i * 2] = (byte)(val & 0xFF);
                pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            _audio.LoadSoundFromBuffer("tank_ricochet", pcm, rate);
        }

        // === HIT IMPACT — sharp metallic clang (0.1s) ===
        {
            int samples = (int)(rate * 0.1);
            byte[] pcm = new byte[samples * 2];
            var rnd = new Random(99);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / rate;
                float env = MathF.Exp(-t * 25f);
                float tone = MathF.Sin(t * 1200f * MathF.PI * 2f) * 0.4f;
                float overtone = MathF.Sin(t * 2400f * MathF.PI * 2f) * 0.2f;
                float noise = ((float)rnd.NextDouble() * 2f - 1f) * 0.3f;
                float sample = (tone + overtone + noise) * env;
                short val = (short)(Math.Clamp(sample, -1f, 1f) * 32000);
                pcm[i * 2] = (byte)(val & 0xFF);
                pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            _audio.LoadSoundFromBuffer("tank_hit", pcm, rate);
        }

        // === ENGINE IDLE — low-freq rumble loop (1.0s) ===
        {
            int samples = (int)(rate * 1.0);
            byte[] pcm = new byte[samples * 2];
            var rnd = new Random(55);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / rate;
                float rumble = MathF.Sin(t * 30f * MathF.PI * 2f) * 0.3f;
                float throb = MathF.Sin(t * 60f * MathF.PI * 2f) * 0.15f;
                float noise = ((float)rnd.NextDouble() * 2f - 1f) * 0.1f;
                // Smooth loop: fade in/out at edges
                float fade = MathF.Min(t * 20f, 1f) * MathF.Min((1f - t) * 20f, 1f);
                float sample = (rumble + throb + noise) * fade;
                short val = (short)(Math.Clamp(sample, -1f, 1f) * 32000);
                pcm[i * 2] = (byte)(val & 0xFF);
                pcm[i * 2 + 1] = (byte)((val >> 8) & 0xFF);
            }
            _audio.LoadSoundFromBuffer("tank_engine", pcm, rate);
        }

        Console.WriteLine("[Audio] Generated 5 procedural tank sounds (fire, explode, ricochet, hit, engine)");
    }

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        // === CANNON FIRE SOUNDS — triggered by JustFired flag ===
        var fireQuery = new QueryDescription().WithAll<TankComponent, Transform>();
        _world.Query(in fireQuery, (ref TankComponent tank, ref Transform t) =>
        {
            if (tank.JustFired)
            {
                // Vary pitch by tank type — heavier = lower
                float pitch = tank.Type switch
                {
                    TankType.TigerI or TankType.Flak88 => 0.7f,
                    TankType.Panther or TankType.Firefly => 0.85f,
                    TankType.PanzerIII or TankType.Cromwell => 1.1f,
                    _ => 1.0f
                };
                _audio.PlaySound("tank_fire", 0.5f, pitch, tank.MuzzleWorldPos);
            }
        });

        // === EXPLOSION SOUNDS — on new kills in feed ===
        var killFeed = BattleState.GetKillFeed();
        if (killFeed.Count > _lastKillFeedCount)
        {
            _audio.PlaySound("tank_explode", 0.7f, 0.8f + (float)new Random().NextDouble() * 0.4f);
            _lastKillFeedCount = killFeed.Count;
        }
    }
}
