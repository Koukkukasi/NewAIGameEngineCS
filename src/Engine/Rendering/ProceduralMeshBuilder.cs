// ═══════════════════════════════════════════════════════════════
// Procedural Mesh Builder — Phase 57
// Fluent API for runtime mesh generation with primitives,
// mesh operations, subdivision, and UV generation.
// ═══════════════════════════════════════════════════════════════

using System.Numerics;

namespace Engine.Rendering;

// ─────────────────────────────────────────────────
// Vertex Definition
// ─────────────────────────────────────────────────

public struct ProceduralVertex
{
    public Vector3 Position;
    public Vector3 Normal;
    public Vector2 TexCoord;
    public Vector4 Color;
    public Vector3 Tangent;

    public ProceduralVertex(Vector3 pos, Vector3 normal, Vector2 uv)
    {
        Position = pos;
        Normal = normal;
        TexCoord = uv;
        Color = Vector4.One;
        Tangent = Vector3.Zero;
    }

    public ProceduralVertex(Vector3 pos)
    {
        Position = pos;
        Normal = Vector3.UnitY;
        TexCoord = Vector2.Zero;
        Color = Vector4.One;
        Tangent = Vector3.Zero;
    }
}

// ─────────────────────────────────────────────────
// Built Mesh Result
// ─────────────────────────────────────────────────

public class ProceduralMeshData
{
    public ProceduralVertex[] Vertices { get; }
    public uint[] Indices { get; }
    public int TriangleCount => Indices.Length / 3;
    public int VertexCount => Vertices.Length;

    public ProceduralMeshData(ProceduralVertex[] vertices, uint[] indices)
    {
        Vertices = vertices;
        Indices = indices;
    }

    /// <summary>Pack into interleaved float array: pos(3)+normal(3)+uv(2)+color(4)+tangent(3) = 15 floats.</summary>
    public float[] ToInterleavedArray()
    {
        var data = new float[Vertices.Length * 15];
        for (int i = 0; i < Vertices.Length; i++)
        {
            int o = i * 15;
            var v = Vertices[i];
            data[o + 0] = v.Position.X; data[o + 1] = v.Position.Y; data[o + 2] = v.Position.Z;
            data[o + 3] = v.Normal.X;   data[o + 4] = v.Normal.Y;   data[o + 5] = v.Normal.Z;
            data[o + 6] = v.TexCoord.X;  data[o + 7] = v.TexCoord.Y;
            data[o + 8] = v.Color.X; data[o + 9] = v.Color.Y; data[o + 10] = v.Color.Z; data[o + 11] = v.Color.W;
            data[o + 12] = v.Tangent.X; data[o + 13] = v.Tangent.Y; data[o + 14] = v.Tangent.Z;
        }
        return data;
    }

    /// <summary>Pack into pos(3)+normal(3)+uv(2) = 8 floats (basic format).</summary>
    public float[] ToBasicArray()
    {
        var data = new float[Vertices.Length * 8];
        for (int i = 0; i < Vertices.Length; i++)
        {
            int o = i * 8;
            var v = Vertices[i];
            data[o + 0] = v.Position.X; data[o + 1] = v.Position.Y; data[o + 2] = v.Position.Z;
            data[o + 3] = v.Normal.X;   data[o + 4] = v.Normal.Y;   data[o + 5] = v.Normal.Z;
            data[o + 6] = v.TexCoord.X;  data[o + 7] = v.TexCoord.Y;
        }
        return data;
    }

    /// <summary>Compute bounding box.</summary>
    public (Vector3 min, Vector3 max) GetBounds()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var v in Vertices)
        {
            min = Vector3.Min(min, v.Position);
            max = Vector3.Max(max, v.Position);
        }
        return (min, max);
    }
}

// ─────────────────────────────────────────────────
// Procedural Mesh Builder
// ─────────────────────────────────────────────────

public class ProceduralMeshBuilder
{
    private readonly List<ProceduralVertex> _vertices = new();
    private readonly List<uint> _indices = new();

    // ─── Factory ───

    public static ProceduralMeshBuilder Begin() => new();

    // ─── Raw Vertex/Index API ───

    /// <summary>Add a vertex and return its index.</summary>
    public int AddVertex(Vector3 position, Vector3 normal, Vector2 uv, Vector4? color = null)
    {
        _vertices.Add(new ProceduralVertex(position, normal, uv) { Color = color ?? Vector4.One });
        return _vertices.Count - 1;
    }

    /// <summary>Add a vertex and return its index.</summary>
    public int AddVertex(ProceduralVertex vertex)
    {
        _vertices.Add(vertex);
        return _vertices.Count - 1;
    }

    /// <summary>Add a triangle by vertex indices (CCW winding).</summary>
    public ProceduralMeshBuilder AddTriangle(int a, int b, int c)
    {
        _indices.Add((uint)a);
        _indices.Add((uint)b);
        _indices.Add((uint)c);
        return this;
    }

    /// <summary>Add a quad as two triangles (CCW winding).</summary>
    public ProceduralMeshBuilder AddQuad(int a, int b, int c, int d)
    {
        AddTriangle(a, b, c);
        AddTriangle(a, c, d);
        return this;
    }

    // ═══════════════════════════════════════════════
    // PRIMITIVES
    // ═══════════════════════════════════════════════

    /// <summary>Add a box centered at origin.</summary>
    public ProceduralMeshBuilder AddBox(Vector3 center, Vector3 size)
    {
        float hx = size.X * 0.5f, hy = size.Y * 0.5f, hz = size.Z * 0.5f;
        var c = center;

        // 6 faces, 4 verts each = 24 verts
        // Front (+Z)
        int b0 = AddVertex(c + new Vector3(-hx, -hy, hz), Vector3.UnitZ, new(0, 0));
        AddVertex(c + new Vector3(hx, -hy, hz), Vector3.UnitZ, new(1, 0));
        AddVertex(c + new Vector3(hx, hy, hz), Vector3.UnitZ, new(1, 1));
        AddVertex(c + new Vector3(-hx, hy, hz), Vector3.UnitZ, new(0, 1));
        AddQuad(b0, b0 + 1, b0 + 2, b0 + 3);

        // Back (-Z)
        b0 = AddVertex(c + new Vector3(hx, -hy, -hz), -Vector3.UnitZ, new(0, 0));
        AddVertex(c + new Vector3(-hx, -hy, -hz), -Vector3.UnitZ, new(1, 0));
        AddVertex(c + new Vector3(-hx, hy, -hz), -Vector3.UnitZ, new(1, 1));
        AddVertex(c + new Vector3(hx, hy, -hz), -Vector3.UnitZ, new(0, 1));
        AddQuad(b0, b0 + 1, b0 + 2, b0 + 3);

        // Right (+X)
        b0 = AddVertex(c + new Vector3(hx, -hy, hz), Vector3.UnitX, new(0, 0));
        AddVertex(c + new Vector3(hx, -hy, -hz), Vector3.UnitX, new(1, 0));
        AddVertex(c + new Vector3(hx, hy, -hz), Vector3.UnitX, new(1, 1));
        AddVertex(c + new Vector3(hx, hy, hz), Vector3.UnitX, new(0, 1));
        AddQuad(b0, b0 + 1, b0 + 2, b0 + 3);

        // Left (-X)
        b0 = AddVertex(c + new Vector3(-hx, -hy, -hz), -Vector3.UnitX, new(0, 0));
        AddVertex(c + new Vector3(-hx, -hy, hz), -Vector3.UnitX, new(1, 0));
        AddVertex(c + new Vector3(-hx, hy, hz), -Vector3.UnitX, new(1, 1));
        AddVertex(c + new Vector3(-hx, hy, -hz), -Vector3.UnitX, new(0, 1));
        AddQuad(b0, b0 + 1, b0 + 2, b0 + 3);

        // Top (+Y)
        b0 = AddVertex(c + new Vector3(-hx, hy, hz), Vector3.UnitY, new(0, 0));
        AddVertex(c + new Vector3(hx, hy, hz), Vector3.UnitY, new(1, 0));
        AddVertex(c + new Vector3(hx, hy, -hz), Vector3.UnitY, new(1, 1));
        AddVertex(c + new Vector3(-hx, hy, -hz), Vector3.UnitY, new(0, 1));
        AddQuad(b0, b0 + 1, b0 + 2, b0 + 3);

        // Bottom (-Y)
        b0 = AddVertex(c + new Vector3(-hx, -hy, -hz), -Vector3.UnitY, new(0, 0));
        AddVertex(c + new Vector3(hx, -hy, -hz), -Vector3.UnitY, new(1, 0));
        AddVertex(c + new Vector3(hx, -hy, hz), -Vector3.UnitY, new(1, 1));
        AddVertex(c + new Vector3(-hx, -hy, hz), -Vector3.UnitY, new(0, 1));
        AddQuad(b0, b0 + 1, b0 + 2, b0 + 3);

        return this;
    }

    /// <summary>Add a UV sphere centered at origin.</summary>
    public ProceduralMeshBuilder AddSphere(Vector3 center, float radius, int segments = 32, int rings = 16)
    {
        int baseIndex = _vertices.Count;

        for (int ring = 0; ring <= rings; ring++)
        {
            float phi = MathF.PI * ring / rings;
            float y = MathF.Cos(phi) * radius;
            float ringRadius = MathF.Sin(phi) * radius;

            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                float x = MathF.Cos(theta) * ringRadius;
                float z = MathF.Sin(theta) * ringRadius;

                var pos = center + new Vector3(x, y, z);
                var normal = Vector3.Normalize(new Vector3(x, y, z));
                var uv = new Vector2((float)seg / segments, (float)ring / rings);
                AddVertex(pos, normal, uv);
            }
        }

        // Indices
        for (int ring = 0; ring < rings; ring++)
        {
            for (int seg = 0; seg < segments; seg++)
            {
                int current = baseIndex + ring * (segments + 1) + seg;
                int next = current + segments + 1;

                AddTriangle(current, next, current + 1);
                AddTriangle(current + 1, next, next + 1);
            }
        }

        return this;
    }

    /// <summary>Add a cylinder along Y axis.</summary>
    public ProceduralMeshBuilder AddCylinder(Vector3 center, float radius, float height, int segments = 24, bool caps = true)
    {
        float halfH = height * 0.5f;
        int baseIndex = _vertices.Count;

        // Side vertices (2 rings)
        for (int ring = 0; ring < 2; ring++)
        {
            float y = ring == 0 ? -halfH : halfH;
            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                float x = MathF.Cos(theta) * radius;
                float z = MathF.Sin(theta) * radius;
                var normal = Vector3.Normalize(new Vector3(x, 0, z));
                AddVertex(center + new Vector3(x, y, z), normal, new(seg / (float)segments, ring));
            }
        }

        // Side indices
        for (int seg = 0; seg < segments; seg++)
        {
            int bl = baseIndex + seg;
            int br = baseIndex + seg + 1;
            int tl = baseIndex + segments + 1 + seg;
            int tr = baseIndex + segments + 1 + seg + 1;
            AddTriangle(bl, tl, br);
            AddTriangle(br, tl, tr);
        }

        // Caps
        if (caps)
        {
            // Top cap
            int topCenter = AddVertex(center + new Vector3(0, halfH, 0), Vector3.UnitY, new(0.5f, 0.5f));
            int topBase = _vertices.Count;
            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                float x = MathF.Cos(theta) * radius;
                float z = MathF.Sin(theta) * radius;
                AddVertex(center + new Vector3(x, halfH, z), Vector3.UnitY,
                    new(0.5f + MathF.Cos(theta) * 0.5f, 0.5f + MathF.Sin(theta) * 0.5f));
            }
            for (int seg = 0; seg < segments; seg++)
                AddTriangle(topCenter, topBase + seg, topBase + seg + 1);

            // Bottom cap
            int botCenter = AddVertex(center + new Vector3(0, -halfH, 0), -Vector3.UnitY, new(0.5f, 0.5f));
            int botBase = _vertices.Count;
            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                float x = MathF.Cos(theta) * radius;
                float z = MathF.Sin(theta) * radius;
                AddVertex(center + new Vector3(x, -halfH, z), -Vector3.UnitY,
                    new(0.5f + MathF.Cos(theta) * 0.5f, 0.5f + MathF.Sin(theta) * 0.5f));
            }
            for (int seg = 0; seg < segments; seg++)
                AddTriangle(botCenter, botBase + seg + 1, botBase + seg);
        }

        return this;
    }

    /// <summary>Add a cone along Y axis. radiusTop=0 for a pointed cone.</summary>
    public ProceduralMeshBuilder AddCone(Vector3 center, float radiusBottom, float radiusTop, float height, int segments = 24)
    {
        float halfH = height * 0.5f;
        int baseIndex = _vertices.Count;

        // Side vertices
        for (int ring = 0; ring < 2; ring++)
        {
            float y = ring == 0 ? -halfH : halfH;
            float r = ring == 0 ? radiusBottom : radiusTop;
            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                float x = MathF.Cos(theta) * r;
                float z = MathF.Sin(theta) * r;

                // Approximate normal for cone slope
                float slope = (radiusBottom - radiusTop) / height;
                var normal = Vector3.Normalize(new Vector3(MathF.Cos(theta), slope, MathF.Sin(theta)));
                AddVertex(center + new Vector3(x, y, z), normal, new(seg / (float)segments, ring));
            }
        }

        for (int seg = 0; seg < segments; seg++)
        {
            int bl = baseIndex + seg;
            int br = baseIndex + seg + 1;
            int tl = baseIndex + segments + 1 + seg;
            int tr = baseIndex + segments + 1 + seg + 1;
            AddTriangle(bl, tl, br);
            AddTriangle(br, tl, tr);
        }

        // Bottom cap
        int botCenter = AddVertex(center + new Vector3(0, -halfH, 0), -Vector3.UnitY, new(0.5f, 0.5f));
        int botBase = _vertices.Count;
        for (int seg = 0; seg <= segments; seg++)
        {
            float theta = 2f * MathF.PI * seg / segments;
            AddVertex(center + new Vector3(MathF.Cos(theta) * radiusBottom, -halfH, MathF.Sin(theta) * radiusBottom),
                -Vector3.UnitY, new(0.5f + MathF.Cos(theta) * 0.5f, 0.5f + MathF.Sin(theta) * 0.5f));
        }
        for (int seg = 0; seg < segments; seg++)
            AddTriangle(botCenter, botBase + seg + 1, botBase + seg);

        // Top cap (if radius > 0)
        if (radiusTop > 0.001f)
        {
            int topCenter = AddVertex(center + new Vector3(0, halfH, 0), Vector3.UnitY, new(0.5f, 0.5f));
            int topBase = _vertices.Count;
            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                AddVertex(center + new Vector3(MathF.Cos(theta) * radiusTop, halfH, MathF.Sin(theta) * radiusTop),
                    Vector3.UnitY, new(0.5f + MathF.Cos(theta) * 0.5f, 0.5f + MathF.Sin(theta) * 0.5f));
            }
            for (int seg = 0; seg < segments; seg++)
                AddTriangle(topCenter, topBase + seg, topBase + seg + 1);
        }

        return this;
    }

    /// <summary>Add a plane (grid) on the XZ plane.</summary>
    public ProceduralMeshBuilder AddPlane(Vector3 center, Vector2 size, int subdivisions = 1)
    {
        int res = subdivisions + 1;
        int baseIndex = _vertices.Count;

        for (int z = 0; z <= res; z++)
        {
            for (int x = 0; x <= res; x++)
            {
                float u = (float)x / res;
                float v = (float)z / res;
                var pos = center + new Vector3((u - 0.5f) * size.X, 0, (v - 0.5f) * size.Y);
                AddVertex(pos, Vector3.UnitY, new(u, v));
            }
        }

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                int bl = baseIndex + z * (res + 1) + x;
                int br = bl + 1;
                int tl = bl + res + 1;
                int tr = tl + 1;
                AddQuad(bl, tl, tr, br);
            }
        }

        return this;
    }

    /// <summary>Add a torus (donut) on the XZ plane.</summary>
    public ProceduralMeshBuilder AddTorus(Vector3 center, float majorRadius, float minorRadius, int majorSegments = 32, int minorSegments = 16)
    {
        int baseIndex = _vertices.Count;

        for (int major = 0; major <= majorSegments; major++)
        {
            float theta = 2f * MathF.PI * major / majorSegments;
            var ringCenter = new Vector3(MathF.Cos(theta) * majorRadius, 0, MathF.Sin(theta) * majorRadius);

            for (int minor = 0; minor <= minorSegments; minor++)
            {
                float phi = 2f * MathF.PI * minor / minorSegments;
                float x = MathF.Cos(phi) * minorRadius;
                float y = MathF.Sin(phi) * minorRadius;

                var pos = center + ringCenter + new Vector3(MathF.Cos(theta) * x, y, MathF.Sin(theta) * x);
                var normal = Vector3.Normalize(pos - center - ringCenter);
                var uv = new Vector2((float)major / majorSegments, (float)minor / minorSegments);
                AddVertex(pos, normal, uv);
            }
        }

        for (int major = 0; major < majorSegments; major++)
        {
            for (int minor = 0; minor < minorSegments; minor++)
            {
                int current = baseIndex + major * (minorSegments + 1) + minor;
                int next = current + minorSegments + 1;
                AddTriangle(current, next, current + 1);
                AddTriangle(current + 1, next, next + 1);
            }
        }

        return this;
    }

    /// <summary>Add a capsule (cylinder with hemispherical caps).</summary>
    public ProceduralMeshBuilder AddCapsule(Vector3 center, float radius, float height, int segments = 24, int rings = 8)
    {
        float cylinderH = MathF.Max(0, height - 2f * radius);
        float halfCyl = cylinderH * 0.5f;

        // Top hemisphere
        int baseIndex = _vertices.Count;
        for (int ring = 0; ring <= rings; ring++)
        {
            float phi = MathF.PI * 0.5f * ring / rings; // 0 to PI/2
            float y = MathF.Cos(phi) * radius + halfCyl;
            float ringRadius = MathF.Sin(phi) * radius;

            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                var pos = center + new Vector3(MathF.Cos(theta) * ringRadius, y, MathF.Sin(theta) * ringRadius);
                var normal = Vector3.Normalize(pos - center - new Vector3(0, halfCyl, 0));
                AddVertex(pos, normal, new(seg / (float)segments, 0.5f + ring / (float)(rings * 2)));
            }
        }

        // Cylinder body
        for (int ring = 0; ring < 2; ring++)
        {
            float y = ring == 0 ? halfCyl : -halfCyl;
            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                var pos = center + new Vector3(MathF.Cos(theta) * radius, y, MathF.Sin(theta) * radius);
                var normal = Vector3.Normalize(new Vector3(MathF.Cos(theta), 0, MathF.Sin(theta)));
                AddVertex(pos, normal, new(seg / (float)segments, ring == 0 ? 0.5f : 0.5f));
            }
        }

        // Bottom hemisphere
        for (int ring = 0; ring <= rings; ring++)
        {
            float phi = MathF.PI * 0.5f + MathF.PI * 0.5f * ring / rings;
            float y = MathF.Cos(phi) * radius - halfCyl;
            float ringRadius = MathF.Sin(phi) * radius;

            for (int seg = 0; seg <= segments; seg++)
            {
                float theta = 2f * MathF.PI * seg / segments;
                var pos = center + new Vector3(MathF.Cos(theta) * ringRadius, y, MathF.Sin(theta) * ringRadius);
                var normal = Vector3.Normalize(pos - center + new Vector3(0, halfCyl, 0));
                AddVertex(pos, normal, new(seg / (float)segments, ring / (float)(rings * 2)));
            }
        }

        // Generate indices for all rings
        int totalRings = rings + 2 + rings; // top hemi + cylinder + bottom hemi
        int vertsPerRing = segments + 1;
        for (int ring = 0; ring < totalRings; ring++)
        {
            for (int seg = 0; seg < segments; seg++)
            {
                int current = baseIndex + ring * vertsPerRing + seg;
                int next = current + vertsPerRing;
                if (next + 1 < _vertices.Count)
                {
                    AddTriangle(current, next, current + 1);
                    AddTriangle(current + 1, next, next + 1);
                }
            }
        }

        return this;
    }

    // ═══════════════════════════════════════════════
    // HEIGHTMAP → MESH
    // ═══════════════════════════════════════════════

    /// <summary>Generate terrain mesh from a 2D heightmap array.</summary>
    public ProceduralMeshBuilder AddHeightmap(float[,] heights, Vector3 origin, float tileSize, float heightScale = 1f)
    {
        int w = heights.GetLength(0);
        int h = heights.GetLength(1);
        int baseIndex = _vertices.Count;

        for (int z = 0; z < h; z++)
        {
            for (int x = 0; x < w; x++)
            {
                float px = origin.X + x * tileSize;
                float pz = origin.Z + z * tileSize;
                float py = origin.Y + heights[x, z] * heightScale;

                // Compute normal from neighbors
                float hL = x > 0 ? heights[x - 1, z] : heights[x, z];
                float hR = x < w - 1 ? heights[x + 1, z] : heights[x, z];
                float hD = z > 0 ? heights[x, z - 1] : heights[x, z];
                float hU = z < h - 1 ? heights[x, z + 1] : heights[x, z];
                var normal = Vector3.Normalize(new Vector3(
                    (hL - hR) * heightScale,
                    2f * tileSize,
                    (hD - hU) * heightScale));

                var uv = new Vector2((float)x / (w - 1), (float)z / (h - 1));
                AddVertex(new Vector3(px, py, pz), normal, uv);
            }
        }

        for (int z = 0; z < h - 1; z++)
        {
            for (int x = 0; x < w - 1; x++)
            {
                int bl = baseIndex + z * w + x;
                int br = bl + 1;
                int tl = bl + w;
                int tr = tl + 1;
                AddTriangle(bl, tl, br);
                AddTriangle(br, tl, tr);
            }
        }

        return this;
    }

    // ═══════════════════════════════════════════════
    // MESH OPERATIONS
    // ═══════════════════════════════════════════════

    /// <summary>Merge another builder's geometry into this one.</summary>
    public ProceduralMeshBuilder Merge(ProceduralMeshBuilder other)
    {
        int offset = _vertices.Count;
        _vertices.AddRange(other._vertices);
        foreach (var idx in other._indices)
            _indices.Add((uint)(idx + offset));
        return this;
    }

    /// <summary>Transform all vertices with a matrix.</summary>
    public ProceduralMeshBuilder Transform(Matrix4x4 matrix)
    {
        Matrix4x4.Invert(matrix, out var inv);
        var normalMatrix = Matrix4x4.Transpose(inv);

        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Position = Vector3.Transform(v.Position, matrix);
            v.Normal = Vector3.Normalize(Vector3.TransformNormal(v.Normal, normalMatrix));
            _vertices[i] = v;
        }
        return this;
    }

    /// <summary>Translate all vertices.</summary>
    public ProceduralMeshBuilder Translate(Vector3 offset)
    {
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Position += offset;
            _vertices[i] = v;
        }
        return this;
    }

    /// <summary>Scale all vertices uniformly.</summary>
    public ProceduralMeshBuilder Scale(float factor)
    {
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Position *= factor;
            _vertices[i] = v;
        }
        return this;
    }

    /// <summary>Scale all vertices non-uniformly.</summary>
    public ProceduralMeshBuilder Scale(Vector3 factors)
    {
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Position *= factors;
            _vertices[i] = v;
        }
        return this;
    }

    /// <summary>Set vertex color for all vertices.</summary>
    public ProceduralMeshBuilder SetColor(Vector4 color)
    {
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Color = color;
            _vertices[i] = v;
        }
        return this;
    }

    /// <summary>Flip all triangle winding (reverses normals).</summary>
    public ProceduralMeshBuilder FlipNormals()
    {
        for (int i = 0; i < _indices.Count; i += 3)
            (_indices[i], _indices[i + 2]) = (_indices[i + 2], _indices[i]);

        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Normal = -v.Normal;
            _vertices[i] = v;
        }
        return this;
    }

    // ─── Normal Recomputation ───

    /// <summary>Recompute smooth normals from triangle geometry.</summary>
    public ProceduralMeshBuilder RecalculateNormals()
    {
        // Clear normals
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Normal = Vector3.Zero;
            _vertices[i] = v;
        }

        // Accumulate face normals
        for (int i = 0; i < _indices.Count; i += 3)
        {
            int a = (int)_indices[i], b = (int)_indices[i + 1], c = (int)_indices[i + 2];
            var edge1 = _vertices[b].Position - _vertices[a].Position;
            var edge2 = _vertices[c].Position - _vertices[a].Position;
            var faceNormal = Vector3.Cross(edge1, edge2);

            var va = _vertices[a]; va.Normal += faceNormal; _vertices[a] = va;
            var vb = _vertices[b]; vb.Normal += faceNormal; _vertices[b] = vb;
            var vc = _vertices[c]; vc.Normal += faceNormal; _vertices[c] = vc;
        }

        // Normalize
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Normal = Vector3.Normalize(v.Normal);
            _vertices[i] = v;
        }

        return this;
    }

    /// <summary>Compute tangent vectors for normal mapping.</summary>
    public ProceduralMeshBuilder ComputeTangents()
    {
        for (int i = 0; i < _indices.Count; i += 3)
        {
            int i0 = (int)_indices[i], i1 = (int)_indices[i + 1], i2 = (int)_indices[i + 2];
            var v0 = _vertices[i0]; var v1 = _vertices[i1]; var v2 = _vertices[i2];

            var edge1 = v1.Position - v0.Position;
            var edge2 = v2.Position - v0.Position;
            var duv1 = v1.TexCoord - v0.TexCoord;
            var duv2 = v2.TexCoord - v0.TexCoord;

            float det = duv1.X * duv2.Y - duv2.X * duv1.Y;
            if (MathF.Abs(det) < 1e-8f) continue;
            float f = 1f / det;

            var tangent = Vector3.Normalize(new Vector3(
                f * (duv2.Y * edge1.X - duv1.Y * edge2.X),
                f * (duv2.Y * edge1.Y - duv1.Y * edge2.Y),
                f * (duv2.Y * edge1.Z - duv1.Y * edge2.Z)));

            v0.Tangent += tangent; _vertices[i0] = v0;
            v1.Tangent += tangent; _vertices[i1] = v1;
            v2.Tangent += tangent; _vertices[i2] = v2;
        }

        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            v.Tangent = Vector3.Normalize(v.Tangent);
            _vertices[i] = v;
        }
        return this;
    }

    // ─── Displacement ───

    /// <summary>Displace vertices along normals using a function of position.</summary>
    public ProceduralMeshBuilder Displace(Func<Vector3, float> displacementFunc)
    {
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            float d = displacementFunc(v.Position);
            v.Position += v.Normal * d;
            _vertices[i] = v;
        }
        return this;
    }

    /// <summary>Add random noise displacement to vertices.</summary>
    public ProceduralMeshBuilder AddNoise(float strength, int seed = 42)
    {
        var rng = new Random(seed);
        for (int i = 0; i < _vertices.Count; i++)
        {
            var v = _vertices[i];
            float noise = (float)(rng.NextDouble() * 2 - 1) * strength;
            v.Position += v.Normal * noise;
            _vertices[i] = v;
        }
        return this;
    }

    // ═══════════════════════════════════════════════
    // SUBDIVISION (Loop-like, vertex split)
    // ═══════════════════════════════════════════════

    /// <summary>Subdivide the mesh N times (each triangle → 4 triangles).</summary>
    public ProceduralMeshBuilder Subdivide(int iterations = 1)
    {
        for (int iter = 0; iter < iterations; iter++)
        {
            var midpointCache = new Dictionary<long, int>();
            var newIndices = new List<uint>();

            for (int i = 0; i < _indices.Count; i += 3)
            {
                int a = (int)_indices[i], b = (int)_indices[i + 1], c = (int)_indices[i + 2];
                int ab = GetMidpoint(a, b, midpointCache);
                int bc = GetMidpoint(b, c, midpointCache);
                int ca = GetMidpoint(c, a, midpointCache);

                newIndices.Add((uint)a);  newIndices.Add((uint)ab); newIndices.Add((uint)ca);
                newIndices.Add((uint)ab); newIndices.Add((uint)b);  newIndices.Add((uint)bc);
                newIndices.Add((uint)ca); newIndices.Add((uint)ab); newIndices.Add((uint)bc);
                newIndices.Add((uint)ca); newIndices.Add((uint)bc); newIndices.Add((uint)c);
            }

            _indices.Clear();
            _indices.AddRange(newIndices);
        }
        return this;
    }

    private int GetMidpoint(int a, int b, Dictionary<long, int> cache)
    {
        long key = (long)Math.Min(a, b) << 32 | (long)Math.Max(a, b);
        if (cache.TryGetValue(key, out int mid))
            return mid;

        var va = _vertices[a];
        var vb = _vertices[b];
        var midVertex = new ProceduralVertex
        {
            Position = (va.Position + vb.Position) * 0.5f,
            Normal = Vector3.Normalize((va.Normal + vb.Normal) * 0.5f),
            TexCoord = (va.TexCoord + vb.TexCoord) * 0.5f,
            Color = (va.Color + vb.Color) * 0.5f,
            Tangent = Vector3.Normalize((va.Tangent + vb.Tangent) * 0.5f),
        };

        mid = _vertices.Count;
        _vertices.Add(midVertex);
        cache[key] = mid;
        return mid;
    }

    // ═══════════════════════════════════════════════
    // BUILD
    // ═══════════════════════════════════════════════

    /// <summary>Build the final mesh data.</summary>
    public ProceduralMeshData Build()
    {
        return new ProceduralMeshData(_vertices.ToArray(), _indices.ToArray());
    }

    /// <summary>Clear builder state for reuse.</summary>
    public ProceduralMeshBuilder Clear()
    {
        _vertices.Clear();
        _indices.Clear();
        return this;
    }

    // ═══════════════════════════════════════════════
    // CONVENIENCE STATIC BUILDERS
    // ═══════════════════════════════════════════════

    public static ProceduralMeshData CreateBox(Vector3 size) =>
        Begin().AddBox(Vector3.Zero, size).Build();

    public static ProceduralMeshData CreateSphere(float radius, int segments = 32) =>
        Begin().AddSphere(Vector3.Zero, radius, segments).Build();

    public static ProceduralMeshData CreateCylinder(float radius, float height, int segments = 24) =>
        Begin().AddCylinder(Vector3.Zero, radius, height, segments).Build();

    public static ProceduralMeshData CreatePlane(float width, float depth, int subdivisions = 8) =>
        Begin().AddPlane(Vector3.Zero, new Vector2(width, depth), subdivisions).Build();

    public static ProceduralMeshData CreateTerrain(float[,] heights, float tileSize, float heightScale = 1f) =>
        Begin().AddHeightmap(heights, Vector3.Zero, tileSize, heightScale).Build();
}
