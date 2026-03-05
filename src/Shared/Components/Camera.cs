using System.Numerics;
using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct Camera
{
    public float FieldOfView; // Degrees
    public float NearPlane;
    public float FarPlane;
    public float Yaw;   // Degrees
    public float Pitch; // Degrees
    
    // We store matrices here so the Renderer system can read them easily
    [MemoryPackIgnore] public Matrix4x4 ViewMatrix;
    [MemoryPackIgnore] public Matrix4x4 ProjectionMatrix;

    public Camera(float fov, float near, float far)
    {
        FieldOfView = fov;
        NearPlane = near;
        FarPlane = far;
        Yaw = -90f; // Default looking forward
        Pitch = 0f;
        ViewMatrix = Matrix4x4.Identity;
        ProjectionMatrix = Matrix4x4.Identity;
        ShakeIntensity = 0;
        ShakeTimer = 0;
    }
    
    // 📳 SCREEN SHAKE
    [MemoryPackIgnore] public float ShakeIntensity;
    [MemoryPackIgnore] public float ShakeTimer;
}
