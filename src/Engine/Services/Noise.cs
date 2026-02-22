using System;

namespace Engine.Services;

/// <summary>
/// A simple 2D Perlin Noise utility for heightmap and terrain generation.
/// Ported from common open-source implementations.
/// </summary>
public static class Noise
{
    private static readonly int[] Permutation = new int[512];
    private static readonly Random Rng = new Random();

    static Noise()
    {
        int[] p = new int[256];
        for (int i = 0; i < 256; i++) p[i] = i;
        
        // Shuffle
        for (int i = 255; i > 0; i--)
        {
            int j = Rng.Next(i + 1);
            int tmp = p[i];
            p[i] = p[j];
            p[j] = tmp;
        }

        for (int i = 0; i < 512; i++)
        {
            Permutation[i] = p[i & 255];
        }
    }

    public static float Perlin2D(float x, float y)
    {
        int X = (int)Math.Floor(x) & 255;
        int Y = (int)Math.Floor(y) & 255;

        x -= (float)Math.Floor(x);
        y -= (float)Math.Floor(y);

        float u = Fade(x);
        float v = Fade(y);

        int a = Permutation[X] + Y;
        int aa = Permutation[a];
        int ab = Permutation[a + 1];
        int b = Permutation[X + 1] + Y;
        int ba = Permutation[b];
        int bb = Permutation[b + 1];

        return Lerp(v, Lerp(u, Grad(Permutation[aa], x, y),
                               Grad(Permutation[ba], x - 1, y)),
                       Lerp(u, Grad(Permutation[ab], x, y - 1),
                               Grad(Permutation[bb], x - 1, y - 1)));
    }

    private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
    private static float Lerp(float t, float a, float b) => a + t * (b - a);
    private static float Grad(int hash, float x, float y)
    {
        int h = hash & 15;
        float u = h < 8 ? x : y;
        float v = h < 4 ? y : h == 12 || h == 14 ? x : 0;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }
}
