using System.Numerics;
using System.Runtime.InteropServices;

namespace Engine.Rendering;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Vertex
{
    public float PX, PY, PZ;
    public float NX, NY, NZ;
    public float U, V;
    public float CR, CG, CB, CA;  // Per-vertex material color (baked from GLB materials)
    public float TX, TY, TZ;      // Tangent vector for normal mapping TBN matrix
    
    public Vertex(Vector3 pos, Vector3 norm, Vector2 uv)
    {
        PX = pos.X; PY = pos.Y; PZ = pos.Z;
        NX = norm.X; NY = norm.Y; NZ = norm.Z;
        U = uv.X; V = uv.Y;
        CR = 1f; CG = 1f; CB = 1f; CA = 1f; // Default white (no tint)
        TX = 1f; TY = 0f; TZ = 0f; // Default tangent along +X
    }

    public Vertex(Vector3 pos, Vector3 norm, Vector2 uv, Vector4 color)
    {
        PX = pos.X; PY = pos.Y; PZ = pos.Z;
        NX = norm.X; NY = norm.Y; NZ = norm.Z;
        U = uv.X; V = uv.Y;
        CR = color.X; CG = color.Y; CB = color.Z; CA = color.W;
        TX = 1f; TY = 0f; TZ = 0f;
    }
    
    public Vertex(Vector3 pos, Vector3 norm, Vector2 uv, Vector4 color, Vector3 tangent)
    {
        PX = pos.X; PY = pos.Y; PZ = pos.Z;
        NX = norm.X; NY = norm.Y; NZ = norm.Z;
        U = uv.X; V = uv.Y;
        CR = color.X; CG = color.Y; CB = color.Z; CA = color.W;
        TX = tangent.X; TY = tangent.Y; TZ = tangent.Z;
    }
}

