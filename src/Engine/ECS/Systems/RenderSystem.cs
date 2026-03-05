using Arch.Core;
using Shared.Components;
using Engine.Rendering;
using System.Numerics;
using System;
using System.Collections.Generic;

namespace Engine.ECS.Systems;

public class RenderSystem : ISystem
{
    private World _world;
    private IRenderer _renderer;
    
    private QueryDescription _cameraQuery = new QueryDescription().WithAll<Transform, Camera>();
    private QueryDescription _meshQuery = new QueryDescription().WithAll<Transform, MeshRenderer>();
    private QueryDescription _modelQuery = new QueryDescription().WithAll<Transform, ModelComponent>();
    private QueryDescription _opaqueQuery = new QueryDescription().WithAll<Transform, MeshRenderer>().WithNone<Shared.Components.Particle>();
    private QueryDescription _particleQuery = new QueryDescription().WithAll<Transform, MeshRenderer, Shared.Components.Particle>();
    private int _cameraFailCount = 0;
    
    // GPU Instancing state
    private bool _instancingReady = false;
    private HashSet<string> _registeredBatches = new();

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
 
            // NAN/INVALID PROTECTION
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
                bool useInstancing = GameEngine.Instance?.IsMaritimeMode == true;
                var glRenderer = _renderer as OpenGLRenderer;
                var instancing = glRenderer?.Instancing;
                
                if (useInstancing && instancing != null)
                {
                    RenderInstanced(camera, camTransform, glRenderer!, instancing);
                }
                else
                {
                    RenderImmediate(camera, camTransform);
                }
                
                // Draw grid LAST — pure alpha overlay on top of everything
                _renderer.DrawGrid(camTransform.Position);
            }
            
            _renderer.End();
        }
    }

    /// <summary>
    /// Maritime mode: Batch all entities by mesh type → single draw call per mesh type via GPUInstancing.
    /// </summary>
    private void RenderInstanced(Camera camera, Transform camTransform, OpenGLRenderer glRenderer, GPUInstancing instancing)
    {
        int meshCount = 0;
        int culledCount = 0;
        int batchCount = 0;
        Vector3 camPos = camTransform.Position;
        const float CULL_DIST_SQ = 8000f * 8000f;
        int specialCount = 0;

        // 1. Clear all instance data from previous frame
        instancing.ClearInstances();

        // 2. Collect opaque entities — batch default-shader entities, Submit special-shader ones
        _world.Query(in _opaqueQuery, (ref Transform t, ref MeshRenderer mr) =>
        {
            // Distance cull
            float dx = t.Position.X - camPos.X;
            float dz = t.Position.Z - camPos.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq > CULL_DIST_SQ) { culledCount++; return; }

            // Only ocean needs its special shader — everything else can batch
            if (mr.ShaderId == "ocean")
            {
                Vector3 vp = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
                Quaternion vr = t.Rotation * mr.RotationOffset;
                _renderer.Submit(mr.MeshId, mr.ShaderId, vp, vr, t.Scale, mr.Color);
                specialCount++;
                return;
            }

            // Loaded GLB models → Submit() for per-material textures (ships, aircraft)
            if (glRenderer.IsLoadedModel(mr.MeshId))
            {
                Vector3 visualPos = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
                Quaternion visualRot = t.Rotation * mr.RotationOffset;
                _renderer.Submit(mr.MeshId, mr.ShaderId, visualPos, visualRot, t.Scale, mr.Color);
                specialCount++;
                return;
            }

            // Ensure batch exists for this mesh type
            if (!_registeredBatches.Contains(mr.MeshId))
            {
                var (vao, indexCount) = glRenderer.GetMeshInfo(mr.MeshId);
                if (vao == 0)
                {
                    // Mesh not loaded yet — fall back to Submit (triggers lazy load)
                    Vector3 visualPos = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
                    Quaternion visualRot = t.Rotation * mr.RotationOffset;
                    _renderer.Submit(mr.MeshId, mr.ShaderId, visualPos, visualRot, t.Scale, mr.Color);
                    meshCount++;
                    return;
                }
                instancing.GetOrCreateBatch(mr.MeshId, vao, indexCount);
                _registeredBatches.Add(mr.MeshId);
            }

            // Build model matrix from Transform
            Vector3 visualPosition = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
            Quaternion visualRotation = t.Rotation * mr.RotationOffset;
            Matrix4x4 model = Matrix4x4.CreateScale(t.Scale)
                * Matrix4x4.CreateFromQuaternion(visualRotation)
                * Matrix4x4.CreateTranslation(visualPosition);

            instancing.AddInstance(mr.MeshId, model, mr.Color);
            meshCount++;
        });

        // 3. Environment pass (ocean — always uses Submit for special ocean shader)
        int modelCount = 0;
        _world.Query(in _modelQuery, (ref Transform t, ref ModelComponent mc) =>
        {
            modelCount++;
            Quaternion visualRot = t.Rotation * mc.RotationOffset;
            _renderer.Submit(mc.ModelPath, "default", t.Position, visualRot, t.Scale, mc.Color);
        });

        // 4. Render all batched instances in ONE call per mesh type ⚡
        Vector3 lightDir = Vector3.Normalize(new Vector3(-0.3f, -0.8f, -0.5f)); // Higher sun angle
        Vector3 lightColor = new Vector3(1.2f, 1.15f, 1.1f); // Brighter sunlight
        Vector3 ambientColor = new Vector3(0.55f, 0.55f, 0.55f); // Neutral ambient — ship materials render true to life
        instancing.Render(camera.ViewMatrix, camera.ProjectionMatrix, lightDir, lightColor, ambientColor);
        batchCount = instancing.TotalBatches;

        // Log draw call savings every 120 frames
        if (GameEngine.Instance != null && GameEngine.Instance.FrameCount % 120 == 0)
            Console.WriteLine($"[PERF-DRAW] Instanced: {meshCount}→{batchCount} | Special: {specialCount} | Culled: {culledCount} | Saved: {instancing.DrawCallsSaved}");
    }

    /// <summary>
    /// RPG / Tank mode: Traditional per-entity Submit (unchanged behavior).
    /// </summary>
    private void RenderImmediate(Camera camera, Transform camTransform)
    {
        int meshCount = 0;
        int culledCount = 0;
        Vector3 camPos = camTransform.Position;
        const float CULL_DIST_SQ = 8000f * 8000f;
        const float PARTICLE_CULL_DIST_SQ = 2000f * 2000f;
        
        // 1. OPAQUE PASS (Ships, Solid objects) 🚢
        _world.Query(in _opaqueQuery, (ref Transform t, ref MeshRenderer mr) =>
        {
            float dx = t.Position.X - camPos.X;
            float dz = t.Position.Z - camPos.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq > CULL_DIST_SQ) { culledCount++; return; }
            
            meshCount++;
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
        _renderer.SetDepthMask(false);
        _world.Query(in _particleQuery, (ref Transform t, ref MeshRenderer mr) =>
        {
            float dx = t.Position.X - camPos.X;
            float dz = t.Position.Z - camPos.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq > PARTICLE_CULL_DIST_SQ) { culledCount++; return; }
            
            meshCount++;
            Vector3 visualPos = t.Position + Vector3.Transform(mr.Offset, t.Rotation);
            Quaternion visualRot = t.Rotation * mr.RotationOffset;
            _renderer.Submit(mr.MeshId, mr.ShaderId, visualPos, visualRot, t.Scale, mr.Color);
        });
        _renderer.SetDepthMask(true);

        // Log draw call count every 120 frames
        if (GameEngine.Instance != null && GameEngine.Instance.FrameCount % 120 == 0)
            Console.WriteLine($"[PERF-DRAW] Meshes: {meshCount} | Culled: {culledCount} | Models: {modelCount}");
    }
}
