using System.Numerics;
using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct Camera
{
    public float FieldOfView; // Degrees
    public float NearPlane;
    public float FarPlane;
    
    // We store matrices here so the Renderer system can read them easily
    [MemoryPackIgnore] public Matrix4x4 ViewMatrix;
    [MemoryPackIgnore] public Matrix4x4 ProjectionMatrix;

    public Camera(float fov, float near, float far)
    {
        FieldOfView = fov;
        NearPlane = near;
        FarPlane = far;
        ViewMatrix = Matrix4x4.Identity;
        ProjectionMatrix = Matrix4x4.Identity;
    }
}
