using System;
using System.IO;
using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// Import/export heightmaps as grayscale PNG images (8-bit).
/// Maps pixel brightness to world height within a configurable range.
/// </summary>
public static class HeightmapIO
{
    /// <summary>
    /// Export a heightmap to a grayscale PNG image.
    /// </summary>
    public static void Export(float[,] heightmap, string path, float minHeight = 0f, float maxHeight = 50f)
    {
        int width = heightmap.GetLength(0);
        int height = heightmap.GetLength(1);
        float range = maxHeight - minHeight;
        
        // RGBA pixel data
        byte[] pixels = new byte[width * height * 4];
        
        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                float h = heightmap[x, z];
                float normalized = Math.Clamp((h - minHeight) / range, 0f, 1f);
                byte val = (byte)(normalized * 255);
                
                int idx = (z * width + x) * 4;
                pixels[idx + 0] = val; // R
                pixels[idx + 1] = val; // G
                pixels[idx + 2] = val; // B
                pixels[idx + 3] = 255; // A
            }
        }
        
        // Write as raw TGA (simple, no dependencies needed)
        WriteTGA(path, width, height, pixels);
        Console.WriteLine($"[HeightmapIO] Exported {width}x{height} heightmap to {path}");
    }
    
    /// <summary>
    /// Import a heightmap from a grayscale image file (uses StbImageSharp).
    /// </summary>
    public static float[,] Import(string path, float minHeight = 0f, float maxHeight = 50f)
    {
        byte[] fileData = File.ReadAllBytes(path);
        var image = StbImageSharp.ImageResult.FromMemory(fileData, StbImageSharp.ColorComponents.Grey);
        
        int width = image.Width;
        int height = image.Height;
        float range = maxHeight - minHeight;
        
        float[,] heightmap = new float[width, height];
        
        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                byte val = image.Data[z * width + x];
                heightmap[x, z] = (val / 255f) * range + minHeight;
            }
        }
        
        Console.WriteLine($"[HeightmapIO] Imported {width}x{height} heightmap from {path}");
        return heightmap;
    }
    
    /// <summary>
    /// Import a 16-bit heightmap from raw binary file (width * height * 2 bytes, little-endian).
    /// Provides much finer height resolution than 8-bit PNG.
    /// </summary>
    public static float[,] Import16Bit(string path, int width, int height, 
        float minHeight = 0f, float maxHeight = 100f)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.Length < width * height * 2)
            throw new ArgumentException($"File too small for {width}x{height} 16-bit heightmap");
        
        float range = maxHeight - minHeight;
        float[,] heightmap = new float[width, height];
        
        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int idx = (z * width + x) * 2;
                ushort val = BitConverter.ToUInt16(data, idx);
                heightmap[x, z] = (val / 65535f) * range + minHeight;
            }
        }
        
        Console.WriteLine($"[HeightmapIO] Imported 16-bit {width}x{height} heightmap from {path}");
        return heightmap;
    }
    
    /// <summary>
    /// Export heightmap as 16-bit raw binary for maximum precision.
    /// </summary>
    public static void Export16Bit(float[,] heightmap, string path, float minHeight = 0f, float maxHeight = 100f)
    {
        int width = heightmap.GetLength(0);
        int height = heightmap.GetLength(1);
        float range = maxHeight - minHeight;
        
        byte[] data = new byte[width * height * 2];
        
        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                float normalized = Math.Clamp((heightmap[x, z] - minHeight) / range, 0f, 1f);
                ushort val = (ushort)(normalized * 65535);
                int idx = (z * width + x) * 2;
                BitConverter.TryWriteBytes(data.AsSpan(idx), val);
            }
        }
        
        File.WriteAllBytes(path, data);
        Console.WriteLine($"[HeightmapIO] Exported 16-bit {width}x{height} heightmap to {path}");
    }
    
    /// <summary>
    /// Apply Gaussian smoothing to a heightmap.
    /// </summary>
    public static void Smooth(float[,] heightmap, int passes = 1)
    {
        int w = heightmap.GetLength(0);
        int h = heightmap.GetLength(1);
        
        for (int pass = 0; pass < passes; pass++)
        {
            var temp = new float[w, h];
            for (int z = 1; z < h - 1; z++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    temp[x, z] = (
                        heightmap[x, z] * 4 +
                        heightmap[x - 1, z] + heightmap[x + 1, z] +
                        heightmap[x, z - 1] + heightmap[x, z + 1] +
                        heightmap[x - 1, z - 1] + heightmap[x + 1, z - 1] +
                        heightmap[x - 1, z + 1] + heightmap[x + 1, z + 1]
                    ) / 12f;
                }
            }
            Array.Copy(temp, heightmap, w * h);
        }
    }
    
    /// <summary>
    /// Get terrain normal at a heightmap cell.
    /// </summary>
    public static Vector3 GetNormal(float[,] heightmap, int x, int z, float tileSize)
    {
        int w = heightmap.GetLength(0);
        int h = heightmap.GetLength(1);
        
        float hL = x > 0 ? heightmap[x - 1, z] : heightmap[x, z];
        float hR = x < w - 1 ? heightmap[x + 1, z] : heightmap[x, z];
        float hD = z > 0 ? heightmap[x, z - 1] : heightmap[x, z];
        float hU = z < h - 1 ? heightmap[x, z + 1] : heightmap[x, z];
        
        return Vector3.Normalize(new Vector3(hL - hR, 2f * tileSize, hD - hU));
    }
    
    // ═══════════════════════════════════════════════════
    // TGA WRITER (minimal, no external dependencies)
    // ═══════════════════════════════════════════════════
    
    private static void WriteTGA(string path, int width, int height, byte[] rgbaPixels)
    {
        using var stream = File.OpenWrite(path.Replace(".png", ".tga"));
        using var writer = new BinaryWriter(stream);
        
        // TGA header
        writer.Write((byte)0);   // ID length
        writer.Write((byte)0);   // Color map type
        writer.Write((byte)2);   // Image type: uncompressed true-color
        writer.Write(new byte[5]); // Color map spec (unused)
        writer.Write((short)0);  // X origin
        writer.Write((short)0);  // Y origin
        writer.Write((short)width);
        writer.Write((short)height);
        writer.Write((byte)32);  // Bits per pixel
        writer.Write((byte)0);   // Image descriptor
        
        // Pixel data (BGRA format for TGA)
        for (int y = height - 1; y >= 0; y--) // TGA is bottom-up
        {
            for (int x = 0; x < width; x++)
            {
                int idx = (y * width + x) * 4;
                writer.Write(rgbaPixels[idx + 2]); // B
                writer.Write(rgbaPixels[idx + 1]); // G
                writer.Write(rgbaPixels[idx + 0]); // R
                writer.Write(rgbaPixels[idx + 3]); // A
            }
        }
    }
}
