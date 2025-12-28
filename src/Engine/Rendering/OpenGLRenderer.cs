using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Silk.NET.Maths;
using System.Drawing;
using System.Numerics;

namespace Engine.Rendering;

public class OpenGLRenderer : IRenderer
{
    private GL _gl = null!;
    private IWindow _window;

    public OpenGLRenderer(IWindow window)
    {
        _window = window;
    }

    private Shader _shader = null!;
    private Mesh _testMesh = null!;

    private Matrix4x4 _view;
    private Matrix4x4 _projection;
    private Dictionary<string, Mesh> _meshes = new();

    public void OnResize(Vector2D<int> size)
    {
        _gl?.Viewport(0, 0, (uint)size.X, (uint)size.Y);
    }

    public void Initialize()
    {
        // Create the GL context
        _gl = _window.CreateOpenGL();
        
        // ... (Log version) ...
        unsafe 
        {
            var version = Silk.NET.Core.Native.SilkMarshal.PtrToString((nint)_gl.GetString(StringName.Version));
            var renderer = Silk.NET.Core.Native.SilkMarshal.PtrToString((nint)_gl.GetString(StringName.Renderer));
            Console.WriteLine($"OpenGL Initialized: {version}");
            Console.WriteLine($"Renderer: {renderer}");
        }

        // Load Default Assets (Hardcoded for now)
        // Load Generated Asset from Antigravity Factory
        try 
        {
                string assetPath = @"C:\Temp\Antigravity\output.glb";
                if (File.Exists(assetPath))
                {
                    var loader = new ModelLoader(_gl);
                    var externalMesh = loader.LoadModel(assetPath);
                    _meshes["test"] = externalMesh;
                    Console.WriteLine($"[ANTIGRAVITY] Asset Found at {assetPath}! Loading...");
                }
                
                // ALWAYS ensure foundational meshes exist
                CreateTestMesh();
        }
        catch (Exception ex)
        {
             Console.WriteLine($"Failed to load GLB: {ex.Message}");
             CreateTestMesh();
        }
        
        _shader = new Shader(_gl, 
            Path.Combine(AppContext.BaseDirectory, "assets/shaders/shader.vert"), 
            Path.Combine(AppContext.BaseDirectory, "assets/shaders/shader.frag"));
        
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Less);
        // _gl.Disable(EnableCap.CullFace); // Disabled for debugging winding order
        _gl.DepthFunc(DepthFunction.Less);
    }

    private void CreateTestMesh()
    {
        // ... (Vertices/Indices from before) ...
        // Cube Vertices
        var vertices = new Vertex[]
        {
            // Front face
            new Vertex(new(-0.5f, -0.5f,  0.5f), new(0, 0, 1), Vector2.Zero),
            new Vertex(new( 0.5f, -0.5f,  0.5f), new(0, 0, 1), Vector2.Zero),
            new Vertex(new( 0.5f,  0.5f,  0.5f), new(0, 0, 1), Vector2.Zero),
            new Vertex(new(-0.5f,  0.5f,  0.5f), new(0, 0, 1), Vector2.Zero),
            // Back face
            new Vertex(new(-0.5f, -0.5f, -0.5f), new(0, 0, -1), Vector2.Zero),
            new Vertex(new( 0.5f, -0.5f, -0.5f), new(0, 0, -1), Vector2.Zero),
            new Vertex(new( 0.5f,  0.5f, -0.5f), new(0, 0, -1), Vector2.Zero),
            new Vertex(new(-0.5f,  0.5f, -0.5f), new(0, 0, -1), Vector2.Zero),
        };

        // Cube Indices (Not fully correct logic for normal splitting but works for flat shaded colored cube)
        // Actually, to display a cube correctly with Shared Vertices, we just need the 8 corners if we don't care about normals/UVs being perfect per face.
        // But for a solid color block, this suffices.
        uint[] indices = 
        {
            0, 1, 2, 2, 3, 0, // Front
            5, 4, 7, 7, 6, 5, // Back
            4, 0, 3, 3, 7, 4, // Left
            1, 5, 6, 6, 2, 1, // Right
            3, 2, 6, 6, 7, 3, // Top
            4, 5, 1, 1, 0, 4  // Bottom
        };
        _testMesh = new Mesh(_gl, vertices, indices);
        _meshes.TryAdd("test", _testMesh); 
        _meshes["cube"] = _testMesh; 
    }

    public void Clear(Vector4 color)
    {
        _gl.ClearColor(color.X, color.Y, color.Z, color.W);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
    }

    public void Begin(Matrix4x4 view, Matrix4x4 projection)
    {
        _view = view;
        _projection = projection;
    }

    public void Submit(string meshId, string shaderId, Matrix4x4 model, Vector4 color)
    {
        if (!_meshes.ContainsKey(meshId) && File.Exists(meshId))
        {
            // Lazy load the model if meshId is a valid file path
            try
            {
                var loader = new ModelLoader(_gl);
                _meshes[meshId] = loader.LoadModel(meshId);
                Console.WriteLine($"[Renderer] Lazy-loaded model from {meshId}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Renderer] Failed to lazy-load model {meshId}: {ex.Message}");
                _meshes[meshId] = _testMesh; // Fallback
            }
        }

        if (_meshes.TryGetValue(meshId, out var mesh) && _shader != null) // Ignoring shaderId for now
        {
            _shader.Use();
            // Set Uniforms (Model, View, Projection)
            _shader.SetUniform("uModel", model);
            _shader.SetUniform("uView", _view);
            _shader.SetUniform("uProjection", _projection);
            _shader.SetUniform("uColor", color);
            
            // Camera position needed for shading (Specular etc, or matching camera pos)
            Matrix4x4.Invert(_view, out var invView);
            _shader.SetUniform("uViewPos", invView.Translation);
            _shader.SetUniform("uLightDir", new Vector3(0.5f, 1.0f, 0.3f)); // Match the shader default
            
            mesh.Draw(_gl);
        }
    }

    public void ReloadMesh(string meshId, string path)
    {
        try
        {
             // Clear existing from cache
            ModelCache.RemoveVertexData(Path.GetFileName(path));
            
            var loader = new ModelLoader(_gl);
            var newMesh = loader.LoadModel(path);
            
            if (_meshes.TryGetValue(meshId, out var oldMesh))
            {
                // We keep the reference in _meshes but replace the underlying data
                // In a more complex engine, we'd dispose the old mesh safely
                _meshes[meshId] = newMesh;
            }
            else
            {
                _meshes[meshId] = newMesh;
            }
            
            Console.WriteLine($"[Renderer] Mesh '{meshId}' Hot-Reloaded from {path}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Renderer] Failed to hot-reload mesh: {ex.Message}");
        }
    }

    public void End()
    {
        // End frame logic
    }

    public void Dispose()
    {
        _testMesh?.Dispose();
        _shader?.Dispose();
        _gl?.Dispose();
    }
}
