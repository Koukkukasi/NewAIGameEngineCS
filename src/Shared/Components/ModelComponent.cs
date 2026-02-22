using MemoryPack;
using System.Numerics;

namespace Shared.Components;

[MemoryPackable]
public partial struct ModelComponent
{
    public string ModelPath = null!;
    public Vector4 Color = Vector4.One; // Default White
    public Quaternion RotationOffset = Quaternion.Identity; // Visual rotation correction
    
    public ModelComponent(string modelPath, Vector4? color = null) // Constructor overload
    {
        ModelPath = modelPath;
        Color = color ?? Vector4.One;
        RotationOffset = Quaternion.Identity;
    }
}
