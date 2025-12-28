using SharpGLTF.Schema2;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

public class ModelLoader
{
    private GL _gl;

    public ModelLoader(GL gl)
    {
        _gl = gl;
    }

    public Mesh LoadModel(string path)
    {
        var model = ModelRoot.Load(path);
        // Assume first mesh and first primitive for MVP
        var mesh = model.LogicalMeshes[0];
        var primitive = mesh.Primitives[0];

        // Extract Position
        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        var normalsAccessor = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
        var uvsAccessor = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();

        var indices = primitive.GetIndices().Select(i => (uint)i).ToArray();

        var vertices = new Vertex[positions.Count];
        var rawVertices = new float[positions.Count * 8];
        Vector3 min = new Vector3(float.MaxValue);
        Vector3 max = new Vector3(float.MinValue);
        
        for (int i = 0; i < positions.Count; i++)
        {
            var pos = positions[i];
            min = Vector3.Min(min, pos);
            max = Vector3.Max(max, pos);

            var norm = normalsAccessor != null ? normalsAccessor[i] : Vector3.Zero;
            var uv = uvsAccessor != null ? uvsAccessor[i] : Vector2.Zero;

            vertices[i] = new Vertex(pos, norm, uv);

            // Raw interlace: Pos(3), Norm(3), UV(2)
            rawVertices[i * 8 + 0] = pos.X;
            rawVertices[i * 8 + 1] = pos.Y;
            rawVertices[i * 8 + 2] = pos.Z;
            rawVertices[i * 8 + 3] = norm.X;
            rawVertices[i * 8 + 4] = norm.Y;
            rawVertices[i * 8 + 5] = norm.Z;
            rawVertices[i * 8 + 6] = uv.X;
            rawVertices[i * 8 + 7] = uv.Y;
        }
        
        // Cache for physics
        ModelCache.AddVertexData(Path.GetFileName(path), rawVertices);
        
        Console.WriteLine($"[ModelLoader] Loaded Mesh: {positions.Count} Vertices, {indices.Length} Indices.");
        Console.WriteLine($"[ModelLoader] Bounds: Min({min}), Max({max})");

        return new Mesh(_gl, vertices, indices);
    }
}
