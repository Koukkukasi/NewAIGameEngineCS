using System.Numerics;

namespace Engine.Rendering;

public interface IRenderer : IDisposable
{
    void Initialize();
    void OnResize(Silk.NET.Maths.Vector2D<int> size);
    void Clear(Vector4 color);
    
    void Begin(Matrix4x4 view, Matrix4x4 projection);
    void Submit(string meshId, string shaderId, Matrix4x4 model, Vector4 color);
    void ReloadMesh(string meshId, string path);
    void End();
}
