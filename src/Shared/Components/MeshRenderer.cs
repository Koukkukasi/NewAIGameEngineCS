using System.Numerics;
using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct MeshRenderer
{
    // ID or Name of the mesh asset to render (e.g. "cube", "ship")
    public string MeshId = null!; 
    
    // ID of the shader to use (e.g. "default")
    public string ShaderId = null!;
    
    public Vector4 Color;
    public Vector3 Offset;
    public Quaternion RotationOffset;
    
    public MeshRenderer(string meshId, string shaderId = "default")
    {
        MeshId = meshId;
        ShaderId = shaderId;
        Color = Vector4.One;
        Offset = Vector3.Zero;
        RotationOffset = Quaternion.Identity;
    }
}
