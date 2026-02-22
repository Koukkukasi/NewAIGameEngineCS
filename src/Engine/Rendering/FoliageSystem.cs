// ═══════════════════════════════════════════════════════════════
// Foliage System — Phase 64
// Instanced grass blade rendering with view-distance culling,
// wind animation parameters, and biome-aware density.
// ═══════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Engine.WorldGen;

namespace Engine.Rendering;

// ─────────────────────────────────────────────────────
// Data Structures
// ─────────────────────────────────────────────────────

/// <summary>A single grass blade instance for instanced rendering.</summary>
public struct GrassBlade
{
    public Vector3 Position;
    public float Height;      // 0.3 – 0.8 meters
    public float Width;       // 0.02 – 0.05 meters
    public float Rotation;    // Random Y-axis rotation
    public Vector4 Color;     // Green tint variation
    public float WindPhase;   // Phase offset for wind animation
}

/// <summary>A patch of grass covering a terrain cell.</summary>
public struct GrassPatch
{
    public Vector3 Center;
    public float Radius;
    public int BladeCount;
    public float Density;     // 0-1 density factor
    public float WindSway;    // Wind amplitude multiplier
    public bool IsVisible;    // View-distance culling flag
}

/// <summary>Wind parameters for grass animation.</summary>
public struct WindSettings
{
    public Vector3 Direction;          // Normalized wind direction
    public float Speed;                // Wind speed (0-20 m/s)
    public float Frequency;            // Oscillation frequency (Hz)
    public float GustFrequency;        // Gust interval frequency
    public float GustStrength;         // Additional gust amplitude
    public float TurbulenceScale;      // Noise scale for local variation

    public static WindSettings Default => new()
    {
        Direction = Vector3.Normalize(new Vector3(1, 0, 0.3f)),
        Speed = 3.5f,
        Frequency = 1.8f,
        GustFrequency = 0.15f,
        GustStrength = 2.0f,
        TurbulenceScale = 0.08f,
    };

    public static WindSettings Calm => new()
    {
        Direction = Vector3.Normalize(new Vector3(0.5f, 0, 1)),
        Speed = 1.0f,
        Frequency = 0.8f,
        GustFrequency = 0.05f,
        GustStrength = 0.5f,
        TurbulenceScale = 0.04f,
    };

    public static WindSettings Storm => new()
    {
        Direction = Vector3.Normalize(new Vector3(-1, 0, 0.5f)),
        Speed = 12.0f,
        Frequency = 3.5f,
        GustFrequency = 0.4f,
        GustStrength = 6.0f,
        TurbulenceScale = 0.15f,
    };
}

// ─────────────────────────────────────────────────────
// Foliage System
// ─────────────────────────────────────────────────────

/// <summary>
/// Manages foliage rendering: generates grass blade instances from map data,
/// handles view-distance culling, and provides wind animation parameters.
/// </summary>
public class FoliageSystem
{
    // ─── Configuration ───
    public float MaxViewDistance { get; set; } = 120f;     // Grass visible within 120m
    public float FadeStartDistance { get; set; } = 80f;    // Begin fading at 80m
    public int MaxBladesPerPatch { get; set; } = 256;      // Max blades in one patch
    public float PatchSize { get; set; } = 10f;            // Patch grid cell size
    public WindSettings Wind { get; set; } = WindSettings.Default;

    // ─── Internal State ───
    private readonly List<GrassPatch> _patches = new();
    private readonly List<GrassBlade> _blades = new();
    private float _time;
    private Vector3 _cameraPosition;

    /// <summary>All generated patches (for debugging/visualization).</summary>
    public IReadOnlyList<GrassPatch> Patches => _patches;

    /// <summary>Total blade instances across all visible patches.</summary>
    public int TotalBladeCount => _blades.Count;

    /// <summary>
    /// Generate grass patches from a GeneratedMap.
    /// Creates patches based on biome type with appropriate density.
    /// </summary>
    public void GenerateFromMap(GeneratedMap map)
    {
        _patches.Clear();
        _blades.Clear();
        var rng = new Random(map.Settings.Seed + 500);

        int step = Math.Max(1, (int)(PatchSize / map.Settings.TileSize));
        int patchCount = 0;

        for (int gx = 0; gx < map.Settings.Width; gx += step)
        {
            for (int gz = 0; gz < map.Settings.Height; gz += step)
            {
                var tile = map.TileMap[gx, gz];
                var biome = map.BiomeMap[gx, gz];

                // Determine density by biome
                float density = GetBiomeDensity(biome, tile);
                if (density <= 0) continue;

                float worldX = (gx - map.Settings.Width / 2f) * map.Settings.TileSize;
                float worldZ = (gz - map.Settings.Height / 2f) * map.Settings.TileSize;
                float height = map.HeightMap[gx, gz];

                // Skip below water
                if (height < map.Settings.WaterLevel) continue;

                int bladeCount = Math.Min(MaxBladesPerPatch, (int)(density * MaxBladesPerPatch));
                if (bladeCount <= 0) continue;

                var patch = new GrassPatch
                {
                    Center = new Vector3(worldX, height, worldZ),
                    Radius = PatchSize * 0.5f,
                    BladeCount = bladeCount,
                    Density = density,
                    WindSway = biome == BiomeType.Grassland ? 1.0f : 0.6f,
                    IsVisible = false,
                };
                _patches.Add(patch);
                patchCount++;

                // Generate individual blade instances for this patch
                Vector4 biomeColor = GetBiomeGrassColor(biome, rng);

                for (int b = 0; b < bladeCount; b++)
                {
                    float bx = worldX + (rng.NextSingle() - 0.5f) * PatchSize;
                    float bz = worldZ + (rng.NextSingle() - 0.5f) * PatchSize;
                    float bh = height + (rng.NextSingle() - 0.5f) * 0.5f;

                    // Vary color slightly per blade
                    float colorVar = 0.9f + rng.NextSingle() * 0.2f;

                    _blades.Add(new GrassBlade
                    {
                        Position = new Vector3(bx, bh, bz),
                        Height = 0.3f + rng.NextSingle() * 0.5f,
                        Width = 0.02f + rng.NextSingle() * 0.03f,
                        Rotation = rng.NextSingle() * MathF.PI * 2,
                        Color = biomeColor * colorVar,
                        WindPhase = rng.NextSingle() * MathF.PI * 2,
                    });
                }
            }
        }

        Console.WriteLine($"[FOLIAGE] Generated {patchCount} patches, {_blades.Count} total blades");
    }

    /// <summary>Update foliage visibility and animation each frame.</summary>
    public void Update(float deltaTime, Vector3 cameraPos)
    {
        _time += deltaTime;
        _cameraPosition = cameraPos;

        // Update patch visibility
        int visiblePatches = 0;
        for (int i = 0; i < _patches.Count; i++)
        {
            var patch = _patches[i];
            float dist = Vector3.Distance(patch.Center, cameraPos);
            patch.IsVisible = dist < MaxViewDistance;
            _patches[i] = patch;
            if (patch.IsVisible) visiblePatches++;
        }
    }

    /// <summary>
    /// Get the wind displacement for a grass blade at the given position.
    /// Used by renderers to animate grass geometry.
    /// </summary>
    public Vector3 GetWindDisplacement(Vector3 position, float windPhase, float windSway)
    {
        float t = _time * Wind.Frequency + windPhase;

        // Base wind oscillation
        float sway = MathF.Sin(t) * Wind.Speed * 0.02f * windSway;

        // Local turbulence (position-based noise)
        float turbX = MathF.Sin(position.X * Wind.TurbulenceScale + _time * 0.5f);
        float turbZ = MathF.Cos(position.Z * Wind.TurbulenceScale + _time * 0.7f);
        sway += (turbX + turbZ) * 0.5f * Wind.Speed * 0.005f;

        // Gusts
        float gustPhase = MathF.Sin(_time * Wind.GustFrequency + position.X * 0.01f);
        if (gustPhase > 0.7f)
        {
            float gustFactor = (gustPhase - 0.7f) / 0.3f;
            sway += gustFactor * Wind.GustStrength * 0.015f * windSway;
        }

        return new Vector3(
            Wind.Direction.X * sway,
            0,
            Wind.Direction.Z * sway
        );
    }

    /// <summary>Get the fade alpha for a grass blade based on distance.</summary>
    public float GetDistanceFade(Vector3 bladePos)
    {
        float dist = Vector3.Distance(bladePos, _cameraPosition);
        if (dist > MaxViewDistance) return 0;
        if (dist < FadeStartDistance) return 1;
        return 1f - (dist - FadeStartDistance) / (MaxViewDistance - FadeStartDistance);
    }

    /// <summary>
    /// Get visible blades (for rendering).
    /// Returns only blades in patches within view distance.
    /// </summary>
    public IEnumerable<(GrassBlade blade, float fade, Vector3 windOffset)> GetVisibleBlades()
    {
        int bladeIdx = 0;
        foreach (var patch in _patches)
        {
            for (int b = 0; b < patch.BladeCount; b++)
            {
                if (bladeIdx >= _blades.Count) yield break;
                var blade = _blades[bladeIdx++];

                if (!patch.IsVisible) continue;

                float fade = GetDistanceFade(blade.Position);
                if (fade <= 0) continue;

                var windOffset = GetWindDisplacement(blade.Position, blade.WindPhase, patch.WindSway);
                yield return (blade, fade, windOffset);
            }
        }
    }

    // ─── Biome Density ───
    private float GetBiomeDensity(BiomeType biome, TerrainTile tile)
    {
        // No grass on roads, water, or rock
        if (tile == TerrainTile.Road || tile == TerrainTile.Water || tile == TerrainTile.Rock)
            return 0;

        return biome switch
        {
            BiomeType.Grassland => 1.0f,
            BiomeType.Forest => 0.4f,
            BiomeType.Farm => 0.7f,
            BiomeType.Marsh => 0.3f,
            BiomeType.Hill => 0.2f,
            BiomeType.Urban => 0.05f,
            _ => 0.5f,
        };
    }

    // ─── Biome Grass Color ───
    private Vector4 GetBiomeGrassColor(BiomeType biome, Random rng)
    {
        return biome switch
        {
            BiomeType.Grassland => new Vector4(0.25f + rng.NextSingle() * 0.1f, 0.55f + rng.NextSingle() * 0.15f, 0.12f, 1f),
            BiomeType.Forest => new Vector4(0.15f, 0.40f + rng.NextSingle() * 0.1f, 0.10f, 1f),
            BiomeType.Farm => new Vector4(0.45f + rng.NextSingle() * 0.1f, 0.55f + rng.NextSingle() * 0.1f, 0.18f, 1f),
            BiomeType.Marsh => new Vector4(0.30f, 0.38f + rng.NextSingle() * 0.1f, 0.22f, 1f),
            BiomeType.Hill => new Vector4(0.35f, 0.42f + rng.NextSingle() * 0.1f, 0.20f, 1f),
            _ => new Vector4(0.25f, 0.50f, 0.15f, 1f),
        };
    }
}
