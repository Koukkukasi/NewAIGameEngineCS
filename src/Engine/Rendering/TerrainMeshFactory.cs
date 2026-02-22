using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using Engine.Services;

namespace Engine.Rendering;

public static class TerrainMeshFactory
{
    public static Mesh CreateTerrainMesh(GL gl, float[,] heights, float tileSize)
    {
        int width = heights.GetLength(0);
        int height = heights.GetLength(1);

        List<Vertex> vertices = new List<Vertex>();
        List<uint> indices = new List<uint>();

        // Generate Blocky Grid 🏔️⏹️
        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                float h = heights[x, z];
                
                // TOP FACE
                Vector3 p0 = new Vector3(x * tileSize, h, z * tileSize);
                Vector3 p1 = new Vector3((x + 1) * tileSize, h, z * tileSize);
                Vector3 p2 = new Vector3((x + 1) * tileSize, h, (z + 1) * tileSize);
                Vector3 p3 = new Vector3(x * tileSize, h, (z + 1) * tileSize);

                uint baseIdx = (uint)vertices.Count;
                vertices.Add(new Vertex(p0, Vector3.UnitY, new Vector2(0, 0)));
                vertices.Add(new Vertex(p1, Vector3.UnitY, new Vector2(1, 0)));
                vertices.Add(new Vertex(p2, Vector3.UnitY, new Vector2(1, 1)));
                vertices.Add(new Vertex(p3, Vector3.UnitY, new Vector2(0, 1)));

                indices.Add(baseIdx); indices.Add(baseIdx + 2); indices.Add(baseIdx + 1);
                indices.Add(baseIdx); indices.Add(baseIdx + 3); indices.Add(baseIdx + 2);

                // SKIRTS
                if (x < width - 1)
                {
                    float hn = heights[x + 1, z];
                    if (h != hn) AddWall(vertices, indices, p1, p2, h, hn);
                }
                if (z < height - 1)
                {
                    float hn = heights[x, z + 1];
                    if (h != hn) AddWall(vertices, indices, p2, p3, h, hn);
                }
            }
        }

        return new Mesh(gl, vertices.ToArray(), indices.ToArray());
    }

    private static void AddWall(List<Vertex> vertices, List<uint> indices, Vector3 a, Vector3 b, float h1, float h2)
    {
        Vector3 aBot = new Vector3(a.X, h2, a.Z);
        Vector3 bBot = new Vector3(b.X, h2, b.Z);
        
        Vector3 normal = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(b - a), Vector3.UnitY));
        uint baseIdx = (uint)vertices.Count;

        vertices.Add(new Vertex(a, normal, Vector2.Zero));
        vertices.Add(new Vertex(b, normal, Vector2.Zero));
        vertices.Add(new Vertex(bBot, normal, Vector2.Zero));
        vertices.Add(new Vertex(aBot, normal, Vector2.Zero));

        indices.Add(baseIdx); indices.Add(baseIdx + 1); indices.Add(baseIdx + 2);
        indices.Add(baseIdx); indices.Add(baseIdx + 2); indices.Add(baseIdx + 3);
    }
}
