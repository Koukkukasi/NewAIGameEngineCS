using Arch.Core;
using Shared.Components;
using Engine.Rendering;
using System.Numerics;

namespace Engine.ECS.Systems;

public class RenderSystem : ISystem
{
    private World _world;
    private IRenderer _renderer;
    
    private QueryDescription _cameraQuery = new QueryDescription().WithAll<Transform, Camera>();
    private QueryDescription _meshQuery = new QueryDescription().WithAll<Transform, MeshRenderer>();
    private QueryDescription _modelQuery = new QueryDescription().WithAll<Transform, ModelComponent>();

    public RenderSystem(World world, IRenderer renderer)
    {
        _world = world;
        _renderer = renderer;
    }

    public void ReloadMesh(string meshId, string path) => _renderer.ReloadMesh(meshId, path);

    public void Update(float dt) 
    {
        // Find Main Camera
        Camera camera = default;
        Transform camTransform = default;
        bool cameraFound = false;

        _world.Query(in _cameraQuery, (ref Transform t, ref Camera c) =>
        {
            if (!cameraFound) // Just take first camera for now
            {
                camera = c;
                camTransform = t;
                cameraFound = true;
            }
        });

        if (!cameraFound) return;

        _renderer.Begin(camera.ViewMatrix, camera.ProjectionMatrix);

        _world.Query(in _meshQuery, (ref Transform t, ref MeshRenderer mr) =>
        {
            _renderer.Submit(mr.MeshId, mr.ShaderId, t.WorldMatrix, mr.Color);
        });

        _world.Query(in _modelQuery, (ref Transform t, ref ModelComponent mc) =>
        {
            // Use path as MeshId, renderer should handle lazy loading or we pre-load it
            _renderer.Submit(mc.ModelPath, "default", t.WorldMatrix, Vector4.One);
        });
        
        _renderer.End();
    }
}
