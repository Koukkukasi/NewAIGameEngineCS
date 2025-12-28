using System.Numerics;
using Silk.NET.OpenGL;
using System.Runtime.InteropServices;

namespace Engine.Rendering;

public class Mesh : IDisposable
{
    public VertexArrayObject<Vertex, uint> VAO { get; private set; }
    public BufferObject<Vertex> VBO { get; private set; }
    public BufferObject<uint> EBO { get; private set; }
    public int IndexCount { get; private set; }

    public Mesh(GL gl, Vertex[] vertices, uint[] indices)
    {
        IndexCount = indices.Length;

        VBO = new BufferObject<Vertex>(gl, vertices, BufferTargetARB.ArrayBuffer);
        EBO = new BufferObject<uint>(gl, indices, BufferTargetARB.ElementArrayBuffer);
        VAO = new VertexArrayObject<Vertex, uint>(gl, VBO, EBO);

        // Layout: 0=Pos, 1=Normal, 2=UV
        unsafe 
        {
            // Vertex Size in Bytes
            uint stride = (uint)sizeof(Vertex);

            // Position (vec3) -> Offset 0
            VAO.VertexAttributePointer(0, 3, VertexAttribPointerType.Float, stride, 0);
            
            // Normal (vec3) -> Offset 12 (3 floats * 4 bytes)
            VAO.VertexAttributePointer(1, 3, VertexAttribPointerType.Float, stride, 12);
            
            // TexCoord (vec2) -> Offset 24 (6 floats * 4 bytes)
            VAO.VertexAttributePointer(2, 2, VertexAttribPointerType.Float, stride, 24);
        }
    }

    public void Draw(GL gl)
    {
        VAO.Bind();
        unsafe
        {
            gl.DrawElements(PrimitiveType.Triangles, (uint)IndexCount, DrawElementsType.UnsignedInt, (void*)0);
        }
    }

    public void Dispose()
    {
        VAO.Dispose();
        VBO.Dispose();
        EBO.Dispose();
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Vertex
{
    public float PX, PY, PZ;
    public float NX, NY, NZ;
    public float U, V;
    
    // Auto-generate constructor helpers if needed, or just set manually.
    public Vertex(Vector3 pos, Vector3 norm, Vector2 uv)
    {
        PX = pos.X; PY = pos.Y; PZ = pos.Z;
        NX = norm.X; NY = norm.Y; NZ = norm.Z;
        U = uv.X; V = uv.Y;
    }
}
