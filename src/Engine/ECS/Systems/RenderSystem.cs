using Arch.Core;
using Shared.Components;
using Engine.Rendering;
using System.Numerics;
using System;

namespace Engine.ECS.Systems;

public class RenderSystem : ISystem
{
    private World _world;
    private IRenderer _renderer;
    
    private QueryDescription _cameraQuery = new QueryDescription().WithAll<Transform, Camera>();
    private QueryDescription _meshQuery = new QueryDescription().WithAll<Transform, MeshRenderer>();
    private QueryDescription _modelQuery = new QueryDescription().WithAll<Transform, ModelComponent>();
    private int _cameraFailCount = 0;

    public RenderSystem(World world, IRenderer renderer)
    {
        _world = world;
        _renderer = renderer;
    }

    public void ReloadMesh(string meshId, string path) => _renderer.ReloadMesh(meshId, path);

    public void Update(float dt) 
    {
        lock (_world)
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

            if (!cameraFound)
            {
                if (_cameraFailCount++ % 120 == 0) Console.WriteLine("[RenderSystem] WARNING: No Camera Entity found in World!");
                return;
            }

            _renderer.Begin(camera.ViewMatrix, camera.ProjectionMatrix);
 
            // NAN/INVALID PROTECTION: Detect why we are seeing blue screens 🕵️‍♀️
            bool skipDraw = false;
            if (float.IsNaN(camera.ViewMatrix.M11))
            {
                if (_cameraFailCount++ % 120 == 0) Console.WriteLine("[RenderSystem] CRITICAL: Camera ViewMatrix is NaN!");
                skipDraw = true;
            }
            else if (camera.ProjectionMatrix.M11 == 0 || camera.ProjectionMatrix == Matrix4x4.Identity) 
            {
                if (_cameraFailCount++ % 120 == 0) Console.WriteLine("[RenderSystem] WARNING: Camera Projection is UNINITIALIZED (Identity or Zeros)!");
                skipDraw = true;
            }

            if (!skipDraw)
            {
                int meshCount = 0;
                
                // 1. OPAQUE PASS (Ships, Solid objects) 🚢
                // Filter out Particles to draw them last
                var opaqueQuery = new QueryDescription().WithAll<Transform, MeshRenderer>().WithNone<Shared.Components.Particle>();
                _world.Query(in opaqueQuery, (ref Transform t, ref MeshRenderer mr) =>
                {
                    meshCount++;
                    // Apply Visual Offset 🎨
                    Vector3 visualPos = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
                    Quaternion visualRot = t.Rotation * mr.RotationOffset;
                    _renderer.Submit(mr.MeshId, mr.ShaderId, visualPos, visualRot, t.Scale, mr.Color);
                });

                // 2. ENVIRONMENT PASS (Ocean, Islands) 🌊
                int modelCount = 0;
                _world.Query(in _modelQuery, (ref Transform t, ref ModelComponent mc) =>
                {
                    modelCount++;
                    Quaternion visualRot = t.Rotation * mc.RotationOffset;
                    _renderer.Submit(mc.ModelPath, "default", t.Position, visualRot, t.Scale, mc.Color);
                });

                // 3. TRANSPARENT PASS (Particles, Effects) 💨
                // Disable Depth Write for particles so they don't occlude the ocean behind them
                _renderer.SetDepthMask(false);
                
                var particleQuery = new QueryDescription().WithAll<Transform, MeshRenderer, Shared.Components.Particle>();
                _world.Query(in particleQuery, (ref Transform t, ref MeshRenderer mr) =>
                {
                    meshCount++;
                    // Apply Visual Offset 🎨
                    Vector3 visualPos = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
                    Quaternion visualRot = t.Rotation * mr.RotationOffset;
                    _renderer.Submit(mr.MeshId, mr.ShaderId, visualPos, visualRot, t.Scale, mr.Color);
                });

                _renderer.SetDepthMask(true); // Restore for UI/Next Frame

                if (_cameraFailCount % 600 == 0)
                {
                    Console.WriteLine($"[RenderSystem] Submitting {meshCount} meshes, {modelCount} models. Cam Pos: {camTransform.Position}");
                    Console.WriteLine($"[RenderSystem] ViewM: [{camera.ViewMatrix.M11:F2},{camera.ViewMatrix.M22:F2},{camera.ViewMatrix.M33:F2}] TransRow: [{camera.ViewMatrix.M41:F2},{camera.ViewMatrix.M42:F2},{camera.ViewMatrix.M43:F2}]");
                    Console.WriteLine($"[RenderSystem] ProjM: [{camera.ProjectionMatrix.M11:F2},{camera.ProjectionMatrix.M22:F2}] Near/Far factor: M33={camera.ProjectionMatrix.M33:F6} FOV={camera.FieldOfView} Near={camera.NearPlane} Far={camera.FarPlane}");
                }
            }
            
            _renderer.End();
        }
    }
}
