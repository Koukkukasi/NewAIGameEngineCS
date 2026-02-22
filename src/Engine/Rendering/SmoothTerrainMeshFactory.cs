using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Creates a smooth terrain mesh from a heightmap grid.
/// Unlike TerrainMeshFactory (blocky tiles), this generates a continuous
/// triangle mesh with per-vertex normals computed from finite differences,
/// producing smooth rolling hills and natural-looking terrain.
/// </summary>
public static class SmoothTerrainMeshFactory
{
    /// <summary>
    /// Create a smooth, continuous triangle mesh from heightmap data.
    /// </summary>
    /// <param name="gl">OpenGL context</param>
    /// <param name="heights">Height grid [width, depth]</param>
    /// <param name="tileSize">World-space size per tile</param>
    /// <param name="originOffset">Offset to center the terrain (typically -halfSize)</param>
    /// <returns>A smooth Mesh with per-vertex normals and UV coordinates</returns>
    public static Mesh CreateSmoothTerrain(GL gl, float[,] heights, float tileSize, float originOffset = 0f)
    {
        int width = heights.GetLength(0);
        int depth = heights.GetLength(1);

        var vertices = new List<Vertex>(width * depth);
        var indices = new List<uint>((width - 1) * (depth - 1) * 6);

        // Generate vertices with smooth normals
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                float h = heights[x, z];
                var pos = new Vector3(
                    x * tileSize + originOffset,
                    h,
                    z * tileSize + originOffset
                );

                // Compute normal via finite differences (central difference)
                float hL = x > 0 ? heights[x - 1, z] : h;
                float hR = x < width - 1 ? heights[x + 1, z] : h;
                float hD = z > 0 ? heights[x, z - 1] : h;
                float hU = z < depth - 1 ? heights[x, z + 1] : h;
                var normal = Vector3.Normalize(new Vector3(hL - hR, 2f * tileSize, hD - hU));

                // UV: tile across terrain, 1 UV unit = 1 tile
                var uv = new Vector2((float)x / (width - 1), (float)z / (depth - 1));

                // Splatmap-compatible vertex color: encode terrain type
                // Use slope angle and height to auto-assign terrain layers
                float slope = 1f - MathF.Abs(normal.Y); // 0 = flat, 1 = cliff
                var terrainColor = ComputeSplatWeights(h, slope);

                // Tangent along +X direction for normal mapping
                var tangent = Vector3.UnitX;
                if (x < width - 1)
                {
                    var nextPos = new Vector3((x + 1) * tileSize + originOffset, heights[x + 1, z], z * tileSize + originOffset);
                    tangent = Vector3.Normalize(nextPos - pos);
                }

                vertices.Add(new Vertex(pos, normal, uv, terrainColor, tangent));
            }
        }

        // Generate triangle indices (two triangles per quad)
        for (int z = 0; z < depth - 1; z++)
        {
            for (int x = 0; x < width - 1; x++)
            {
                uint topLeft = (uint)(z * width + x);
                uint topRight = topLeft + 1;
                uint botLeft = (uint)((z + 1) * width + x);
                uint botRight = botLeft + 1;

                // Triangle 1
                indices.Add(topLeft);
                indices.Add(botLeft);
                indices.Add(topRight);

                // Triangle 2
                indices.Add(topRight);
                indices.Add(botLeft);
                indices.Add(botRight);
            }
        }

        return new Mesh(gl, vertices.ToArray(), indices.ToArray());
    }

    /// <summary>
    /// Compute auto-splatmap weights based on height and slope.
    /// Returns Vector4 (R=grass weight, G=dirt weight, B=rock weight, A=sand weight).
    /// These weights are packed into vertex color and used by the splatmap shader.
    /// </summary>
    private static Vector4 ComputeSplatWeights(float height, float slope)
    {
        float grass = 0f, dirt = 0f, rock = 0f, sand = 0f;

        // Height-based layer assignment
        if (height < 0.5f)
        {
            // Low areas: sand/dirt
            sand = MathF.Max(0, 1f - height * 4f);
            grass = 1f - sand;
        }
        else if (height < 15f)
        {
            // Mid areas: grass
            grass = 1f;
        }
        else
        {
            // High areas: rock
            float rockBlend = MathF.Min(1f, (height - 15f) / 10f);
            grass = 1f - rockBlend;
            rock = rockBlend;
        }

        // Steep slopes force rock
        if (slope > 0.4f)
        {
            float slopeBlend = MathF.Min(1f, (slope - 0.4f) / 0.3f);
            rock = MathF.Max(rock, slopeBlend);
            grass *= (1f - slopeBlend);
            sand *= (1f - slopeBlend);
        }

        // Paths/roads: slight dirt at medium heights
        if (height > 0.5f && height < 5f && slope < 0.15f)
        {
            dirt = 0.3f;
            grass *= 0.7f;
        }

        // Normalize weights
        float total = grass + dirt + rock + sand;
        if (total > 0)
        {
            grass /= total;
            dirt /= total;
            rock /= total;
            sand /= total;
        }
        else
        {
            grass = 1f;
        }

        return new Vector4(grass, dirt, rock, sand);
    }
}
