using System.Numerics;

namespace Engine.Rendering;

public interface IRenderer : IDisposable
{
    void Initialize();
    void OnResize(Silk.NET.Maths.Vector2D<int> size);
    void Clear(Vector4 color);
    
    void SetViewMatrix(Matrix4x4 view);
    Matrix4x4 ViewMatrix { get; }
    void Begin(Matrix4x4 view, Matrix4x4 projection);
    void Submit(string meshId, string shaderId, Matrix4x4 model, Vector4 color);
    void Submit(string meshId, string shaderId, Vector3 pos, Quaternion rot, Vector3 scale, Vector4 color);
    void ReloadMesh(string meshId, string path);
    void SetDepthMask(bool enabled); // for transparency control 🏳️
    
    // UI / 2D Overlay
    Vector2 WindowSize { get; }
    void DrawUI(Vector2 position, Vector2 size, Vector4 color);
    Vector2 WorldToScreen(Vector3 worldPos);
    
    // Environment
    void DrawGrid(Vector3 cameraPos);

    void SubmitDebug(string meshId, int expectedIndices);
    void BeginLines();
    void DrawLine(Vector3 start, Vector3 end, Vector4 color, float thickness = 0.12f);
    void EndLines();
    void End();
}
