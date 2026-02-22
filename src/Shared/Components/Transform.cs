using System.Numerics;
using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct Transform
{
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;

    public Transform(Vector3 position)
    {
        Position = position;
        Rotation = Quaternion.Identity;
        Scale = Vector3.One;
    }

    [MemoryPackIgnore]
    public Matrix4x4 WorldMatrix 
    {
        get
        {
             // Standard Row-Major Order: Scale -> Rotate -> Translate
             // This aligns with System.Numerics and, when uploaded with transpose:false,
             // provides the correct column-major representation for OpenGL.
             return Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);
        }
    }

    public Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Rotation);
    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);
}
