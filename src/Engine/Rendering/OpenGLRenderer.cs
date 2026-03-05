using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Silk.NET.Maths;
using System.Drawing;
using System.Numerics;
using System.Collections.Concurrent;

namespace Engine.Rendering;

public class OpenGLRenderer : IRenderer
{
    private GL _gl = null!;
    private IWindow _window;
    private long _frameCount = 0;

    public OpenGLRenderer(IWindow window)
    {
        _window = window;
    }

    private Shader _shader = null!;
    private Shader _gridShader = null!; // New Grid Shader
    private Shader _oceanShader = null!; // 🌊 Ocean Shader

    /// <summary>Night darkness factor 0=day, 1=full night. Set from BattleOutcomeSystem.</summary>
    public static float NightDarkness { get; set; } = 0f;
    /// <summary>Fog density factor 0=clear, 1=thick fog. Set from WeatherSystem.</summary>
    public static float FogDensity { get; set; } = 0f;
    /// <summary>Sea state 0-5. Set from WeatherSystem.</summary>
    public static float SeaState { get; set; } = 1f;
    private Shader _skyShader = null!;   // 🌅 Sky Dome Shader
    private Mesh _testMesh = null!;
    private Mesh _quadMesh = null!; 
    private float _totalTime = 0f;
    private PostProcessing? _postProcessing;
    private ShadowMapping? _shadowMapping;
    private bool _enablePostProcessing = true; // ✨ HDR bloom + tonemapping + vignette
    private Matrix4x4 _cachedLightSpace;  // Cached per-frame (avoid per-draw-call update)
    private bool _shadowReady = false;    // True when shadow map is bound for this frame
    private GPUInstancing? _gpuInstancing;  // ⚡ Instanced rendering batching system
    public GPUInstancing? Instancing => _gpuInstancing;

    private Matrix4x4 _view;
    private Matrix4x4 _projection;
    public Matrix4x4 ViewMatrix => _view;
    
    public void SetViewMatrix(Matrix4x4 view) => _view = view;

    private Vector3 _cameraPos;
    private Dictionary<string, Mesh> _meshes = new();
    private Dictionary<string, uint> _textures = new(); // Mesh ID → GL texture handle
    private Dictionary<string, (List<(Mesh mesh, uint texId, float roughness, float metallic, System.Numerics.Vector3 emissive, uint normalMapId)> parts, bool hasAnyTexture)> _loadedModels = new(); // Multi-submesh models with PBR + normal maps
    private Dictionary<string, Mesh> _mergedMeshes = new(); // All-submeshes-merged VAO for instanced rendering
    private readonly ConcurrentQueue<(string id, string path)> _pendingReloads = new();

    public void OnResize(Vector2D<int> size)
    {
        _gl?.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _postProcessing?.Resize(size.X, size.Y);
    }

    public void Initialize()
    {
        // ... (Existing Init)
        _gl = _window.CreateOpenGL();
        
        // ... (Log version) ...
        unsafe 
        {
            var version = Silk.NET.Core.Native.SilkMarshal.PtrToString((nint)_gl.GetString(StringName.Version));
            Console.WriteLine($"OpenGL Initialized: {version}");
        }

        // 2. Create Meshes (Cube, Sphere, Quad, Ship) 📦
        CreateTestMesh();
        CreateQuadMesh();
        _meshes["quad"] = _quadMesh; // Register it for 3D tests
        CreateSphereMesh(); // Ensure this is called! 🟢
        CreatePrismMesh(); // 🔷 Octagonal Prisms (Turrets/Funnels)
        CreateRampMesh();  // 🔺 Wedge/Ramp for terrain slopes
        CreateShipMesh(); // 🚢 Procedural ship hull
        CreateOceanPlaneMesh(); // 🌊 Flat plane with upward normals for ocean
        
        // 3. Load Shaders 🎨
        _shader = new Shader(_gl, 
            Path.Combine(AppContext.BaseDirectory, "Assets/shaders/shader.vert"), 
            Path.Combine(AppContext.BaseDirectory, "Assets/shaders/shader.frag"));

        _gridShader = new Shader(_gl, 
            Path.Combine(AppContext.BaseDirectory, "Assets/shaders/grid.vert"), 
            Path.Combine(AppContext.BaseDirectory, "Assets/shaders/grid.frag"));
        
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Less);
        // ENABLE CULLING — Skip back-facing polygons (massive perf win)
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
        _gl.FrontFace(FrontFaceDirection.Ccw);
        // Blending for Grid Transparency
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        // MSAA Anti-Aliasing 🔲→🔵
        _gl.Enable(EnableCap.Multisample);

        // 4. Load Ocean Shader 🌊
        var oceanVertPath = Path.Combine(AppContext.BaseDirectory, "Assets/shaders/ocean.vert");
        var oceanFragPath = Path.Combine(AppContext.BaseDirectory, "Assets/shaders/ocean.frag");
        if (File.Exists(oceanVertPath) && File.Exists(oceanFragPath))
        {
            try
            {
                _oceanShader = new Shader(_gl, oceanVertPath, oceanFragPath);
                Console.WriteLine("[Renderer] 🌊 Ocean shader loaded!");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Renderer] ⚠️ Ocean shader failed (using default): {ex.Message}");
                _oceanShader = null!;
            }
        }

        // 4b. Load Sky Shader 🌅
        var skyVertPath = Path.Combine(AppContext.BaseDirectory, "Assets/shaders/sky.vert");
        var skyFragPath = Path.Combine(AppContext.BaseDirectory, "Assets/shaders/sky.frag");
        if (File.Exists(skyVertPath) && File.Exists(skyFragPath))
        {
            try
            {
                _skyShader = new Shader(_gl, skyVertPath, skyFragPath);
                Console.WriteLine("[Renderer] 🌅 Sky dome shader loaded!");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Renderer] ⚠️ Sky shader failed (using clear color): {ex.Message}");
                _skyShader = null!;
            }
        }

        // 5. Post-Processing Pipeline (Bloom + HDR + Tonemapping) ✨
        try
        {
            _postProcessing = new PostProcessing(_gl);
            _postProcessing.Initialize(_window.Size.X, _window.Size.Y);
            _postProcessing.BloomThreshold = 1.0f;   // Only very bright highlights bloom (explosions, muzzle flashes)
            _postProcessing.BloomIntensity = 0.35f;  // Subtle glow, not overwhelming
            _postProcessing.Exposure = 1.0f;          // Neutral — no double-amplification
            _postProcessing.BloomPasses = 4;          // 4 passes at half-res = soft spread
            _postProcessing.VignetteStrength = 0.25f; // Gentle cinematic edge darkening
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Renderer] ⚠️ PostProcessing init failed (non-fatal): {ex.Message}");
            _postProcessing = null;
        }
        
        // 6. Shadow Mapping 🌑
        try
        {
            _shadowMapping = new ShadowMapping(_gl)
            {
                ShadowMapSize = 2048,
                ShadowOrthoSize = 20000f,  // 20km coverage — covers the 32km battlefield
                ShadowFar = 48000f,
                ShadowBias = 0.002f,
                PCFSamples = 2           // 5x5 PCF kernel
            };
            _shadowMapping.Initialize();
            Console.WriteLine("[Renderer] 🌑 Shadow mapping initialized (2048x2048)");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Renderer] ⚠️ Shadow mapping init failed (non-fatal): {ex.Message}");
            _shadowMapping = null;
        }

        // 6.5 GPU Instancing ⚡
        try
        {
            _gpuInstancing = new GPUInstancing(_gl);
            _gpuInstancing.Initialize();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Renderer] ⚠️ GPUInstancing init failed (non-fatal): {ex.Message}");
            _gpuInstancing = null;
        }

        // 7. VSync OFF for smooth uncapped framerate
        try
        {
            _window.GLContext?.SwapInterval(0);
            Console.WriteLine("[Renderer] ⚡ SwapInterval set to 0 (VSync OFF)");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Renderer] ⚠️ SwapInterval(0) failed: {ex.Message}");
        }
    }

    public void DrawGrid(Vector3 cameraPos)
    {
        if (_gridShader == null || _quadMesh == null) return;

        // Alpha blending for transparent grid lines — pure overlay, no depth interaction
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);  // No depth write
        _gl.Disable(EnableCap.DepthTest);  // No depth test — always draws as overlay

        _gridShader.Use();
        _gridShader.SetUniform("uView", _view);
        _gridShader.SetUniform("uProj", _projection);
        
        // --- 🛰️ CENTERED INFINITE GRID PROTOCOL ---
        var pos = new Vector3(cameraPos.X, 15.0f, cameraPos.Z);
        var model = Matrix4x4.CreateRotationX(-MathF.PI / 2.0f) * 
                    Matrix4x4.CreateScale(50000.0f) * 
                    Matrix4x4.CreateTranslation(pos); 
        
        _gridShader.SetUniform("uModel", model); 
        _gridShader.SetUniform("uCameraPos", cameraPos);

        _quadMesh.Draw(_gl);

        // Restore depth state
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.Blend);
    }


    private void CreateTestMesh()
    {
        // 1. Define the 8 Corners of a Cube
        // Center is (0,0,0), Size is 1x1x1
        var vertices = new Vertex[]
        {
            // Front Face (Z+)
            new Vertex(new(-0.5f, -0.5f,  0.5f), new(0, 0, 1), new(0, 0)), // 0
            new Vertex(new( 0.5f, -0.5f,  0.5f), new(0, 0, 1), new(1, 0)), // 1
            new Vertex(new( 0.5f,  0.5f,  0.5f), new(0, 0, 1), new(1, 1)), // 2
            new Vertex(new(-0.5f,  0.5f,  0.5f), new(0, 0, 1), new(0, 1)), // 3
            
            // Back Face (Z-)
            new Vertex(new(-0.5f, -0.5f, -0.5f), new(0, 0, -1), new(1, 0)), // 4
            new Vertex(new( 0.5f, -0.5f, -0.5f), new(0, 0, -1), new(0, 0)), // 5
            new Vertex(new( 0.5f,  0.5f, -0.5f), new(0, 0, -1), new(0, 1)), // 6
            new Vertex(new(-0.5f,  0.5f, -0.5f), new(0, 0, -1), new(1, 1)), // 7
        };

        // 2. Define the 36 Connections (12 Triangles)
        uint[] indices = 
        {
            0, 1, 2, 2, 3, 0, // Front
            5, 4, 7, 7, 6, 5, // Back
            4, 0, 3, 3, 7, 4, // Left
            1, 5, 6, 6, 2, 1, // Right
            3, 2, 6, 6, 7, 3, // Top
            4, 5, 1, 1, 0, 4  // Bottom
        };

        // 3. Create and Register
        _testMesh = new Mesh(_gl, vertices, indices);
        _meshes["cube"] = _testMesh;

        // 4. VERIFICATION LOG
        Console.WriteLine($"[Renderer] Cube Mesh Created: {vertices.Length} Verts, {indices.Length} Indices.");
    }

    private void CreateOceanPlaneMesh()
    {
        // Flat horizontal plane - all normals UP (0,1,0) - no diagonal seam
        var vertices = new Vertex[]
        {
            new Vertex(new(-0.5f, 0.0f, -0.5f), new(0, 1, 0), new(0, 0)),
            new Vertex(new( 0.5f, 0.0f, -0.5f), new(0, 1, 0), new(1, 0)),
            new Vertex(new( 0.5f, 0.0f,  0.5f), new(0, 1, 0), new(1, 1)),
            new Vertex(new(-0.5f, 0.0f,  0.5f), new(0, 1, 0), new(0, 1)),
        };
        uint[] indices = { 0, 2, 1, 0, 3, 2 };
        _meshes["ocean_plane"] = new Mesh(_gl, vertices, indices);
        Console.WriteLine("[Renderer] Ocean Plane Mesh Created.");
    }

    private void CreateQuadMesh()
    {
        // Standard Unit Quad (0 to 1) for UI ease? Or Centered (-0.5 to 0.5)? 
        // Centered matches the Scaling logic in DrawUI easier.
        var vertices = new Vertex[]
        {
            new Vertex(new(-0.5f, -0.5f, 0.0f), new(0, 0, 1), new(0, 0)),
            new Vertex(new( 0.5f, -0.5f, 0.0f), new(0, 0, 1), new(1, 0)),
            new Vertex(new( 0.5f,  0.5f, 0.0f), new(0, 0, 1), new(1, 1)),
            new Vertex(new(-0.5f,  0.5f, 0.0f), new(0, 0, 1), new(0, 1)),
        };

        uint[] indices = { 0, 1, 2, 2, 3, 0 };
        _quadMesh = new Mesh(_gl, vertices, indices);
    }

    private void CreateSphereMesh()
    {
        // Simple UV Sphere
        List<Vertex> vertices = new();
        List<uint> indices = new();
        int rings = 24;
        int sectors = 24;
        float radius = 0.5f;

        for (int r = 0; r <= rings; r++)
        {
            float phi = MathF.PI * r / rings;
            for (int s = 0; s <= sectors; s++)
            {
                float theta = 2 * MathF.PI * s / sectors;
                float x = radius * MathF.Sin(phi) * MathF.Cos(theta);
                float y = radius * MathF.Cos(phi);
                float z = radius * MathF.Sin(phi) * MathF.Sin(theta);

                Vector3 pos = new Vector3(x, y, z);
                vertices.Add(new Vertex(pos, Vector3.Normalize(pos), new Vector2((float)s / sectors, (float)r / rings)));
            }
        }

        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < sectors; s++)
            {
                uint first = (uint)(r * (sectors + 1) + s);
                uint second = first + (uint)sectors + 1;

                indices.Add(first);
                indices.Add(second);
                indices.Add(first + 1);

                indices.Add(second);
                indices.Add(second + 1);
                indices.Add(first + 1);
            }
        }

        var sphereMesh = new Mesh(_gl, vertices.ToArray(), indices.ToArray());
        _meshes["sphere"] = sphereMesh;

        // Phase 8: Terrain Mesh 🏔️
        if (Services.MapCreator.Heights != null)
        {
            _meshes["terrain"] = TerrainMeshFactory.CreateTerrainMesh(_gl, Services.MapCreator.Heights, Services.MapCreator.TileSize);
        }
    }

    private void CreatePrismMesh()
    {
        // 8-Sided Prism (Octagon) for Turrets/Funnels
        // Radius 0.5, Height 1.0, Centered at (0,0,0) like a cube
        List<Vertex> vertices = new();
        List<uint> indices = new();
        int sides = 8;
        float radius = 0.5f;
        float height = 1.0f;
        float halfH = height / 2.0f;

        // Top Center (0) & Bot Center (1)
        vertices.Add(new Vertex(new(0, halfH, 0), new(0, 1, 0), new(0.5f, 0.5f)));
        vertices.Add(new Vertex(new(0, -halfH, 0), new(0, -1, 0), new(0.5f, 0.5f)));

        uint centerTop = 0;
        uint centerBot = 1;

        // Ring Vertices
        for (int i = 0; i < sides; i++)
        {
            float angle = (float)(i * 2 * Math.PI / sides);
            float dx = (float)Math.Cos(angle) * radius;
            float dz = (float)Math.Sin(angle) * radius; // Z-fwd
            
            // Normals point out
            Vector3 norm = Vector3.Normalize(new Vector3(dx, 0, dz));

            // Top rim
            vertices.Add(new Vertex(new(dx, halfH, dz), norm, new(0, 0)));
            // Bot rim
            vertices.Add(new Vertex(new(dx, -halfH, dz), norm, new(0, 1)));
        }

        // Indices
        // Ring verts start at 2. Each side i gives 2 verts: 2+i*2 (top), 2+i*2+1 (bot)
        uint ringStart = 2;
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            uint t0 = ringStart + (uint)(i * 2);
            uint b0 = ringStart + (uint)(i * 2 + 1);
            uint t1 = ringStart + (uint)(next * 2);
            uint b1 = ringStart + (uint)(next * 2 + 1);

            // Side quad (2 tris)
            indices.AddRange(new uint[] { b0, t1, t0, b0, b1, t1 });

            // Top cap triangle
            indices.AddRange(new uint[] { centerTop, t0, t1 });

            // Bot cap triangle
            indices.AddRange(new uint[] { centerBot, b1, b0 });
        }

        var prismMesh = new Mesh(_gl, vertices.ToArray(), indices.ToArray());
        _meshes["prism"] = prismMesh;
        Console.WriteLine($"[Renderer] Prism Mesh Created: {vertices.Count} Verts");
    }

    private void CreateRampMesh()
    {
        // Wedge/Ramp mesh — a triangular prism for terrain slopes
        // Bottom is flat, top slopes from Y=-0.5 at Z=-0.5 to Y=+0.5 at Z=+0.5
        // Size: 1x1x1 like the cube, centered at origin
        //
        //  Side view (looking from -X):
        //    Back(-Z)  Front(+Z)
        //       +--------+  Y=+0.5 (top-front)
        //       |       /
        //       |     /
        //       |   /    <- Slope face (45°)
        //       | /
        //       +--------+  Y=-0.5 (bottom)
        //
        var slopeNorm = Vector3.Normalize(new Vector3(0, 1, -1)); // 45° slope normal

        var verts = new Vertex[]
        {
            // Slope face (top) — 2 tris
            new Vertex(new(-0.5f, -0.5f, -0.5f), slopeNorm, new(0, 0)), // 0 back-left-bottom
            new Vertex(new( 0.5f, -0.5f, -0.5f), slopeNorm, new(1, 0)), // 1 back-right-bottom
            new Vertex(new( 0.5f,  0.5f,  0.5f), slopeNorm, new(1, 1)), // 2 front-right-top
            new Vertex(new(-0.5f,  0.5f,  0.5f), slopeNorm, new(0, 1)), // 3 front-left-top

            // Bottom face — flat
            new Vertex(new(-0.5f, -0.5f, -0.5f), new(0, -1, 0), new(0, 0)), // 4
            new Vertex(new( 0.5f, -0.5f, -0.5f), new(0, -1, 0), new(1, 0)), // 5
            new Vertex(new( 0.5f, -0.5f,  0.5f), new(0, -1, 0), new(1, 1)), // 6
            new Vertex(new(-0.5f, -0.5f,  0.5f), new(0, -1, 0), new(0, 1)), // 7

            // Back face (Z-) — triangle
            new Vertex(new(-0.5f, -0.5f, -0.5f), new(0, 0, -1), new(0, 0)), // 8
            new Vertex(new( 0.5f, -0.5f, -0.5f), new(0, 0, -1), new(1, 0)), // 9

            // Front face (Z+) — triangle at top
            new Vertex(new(-0.5f, -0.5f,  0.5f), new(0, 0, 1), new(0, 0)), // 10
            new Vertex(new( 0.5f, -0.5f,  0.5f), new(0, 0, 1), new(1, 0)), // 11
            new Vertex(new( 0.5f,  0.5f,  0.5f), new(0, 0, 1), new(1, 1)), // 12
            new Vertex(new(-0.5f,  0.5f,  0.5f), new(0, 0, 1), new(0, 1)), // 13

            // Left face (-X) — triangle
            new Vertex(new(-0.5f, -0.5f, -0.5f), new(-1, 0, 0), new(0, 0)), // 14
            new Vertex(new(-0.5f, -0.5f,  0.5f), new(-1, 0, 0), new(1, 0)), // 15
            new Vertex(new(-0.5f,  0.5f,  0.5f), new(-1, 0, 0), new(1, 1)), // 16

            // Right face (+X) — triangle
            new Vertex(new( 0.5f, -0.5f, -0.5f), new(1, 0, 0), new(0, 0)), // 17
            new Vertex(new( 0.5f, -0.5f,  0.5f), new(1, 0, 0), new(1, 0)), // 18
            new Vertex(new( 0.5f,  0.5f,  0.5f), new(1, 0, 0), new(1, 1)), // 19
        };

        uint[] indices =
        {
            // Slope face (2 tris)
            0, 2, 1,  0, 3, 2,
            // Bottom (2 tris)
            4, 5, 6,  4, 6, 7,
            // Back — triangle only (single tri from bottom to bottom)
            8, 9, 8,  // degenerate — skip, back is only visible edge
            // Front face (2 tris — full quad)
            10, 11, 12,  10, 12, 13,
            // Left side (1 tri)
            14, 15, 16,
            // Right side (1 tri)
            17, 19, 18,
        };

        var rampMesh = new Mesh(_gl, verts, indices);
        _meshes["ramp"] = rampMesh;
        Console.WriteLine($"[Renderer] Ramp Mesh Created: {verts.Length} Verts");
    }

    private void CreateShipMesh()
    {
        // 🚢 Enhanced procedural warship — Hull Only (Details via Entities)
        var profile = new (float x, float z)[]
        {
            (0.00f,  0.50f),  // Bow tip
            (0.08f,  0.48f),  // Bow edge
            (0.18f,  0.44f),  // Bow flare
            (0.30f,  0.36f),  // Forward shoulder
            (0.40f,  0.22f),  // Forward beam
            (0.48f,  0.08f),  // Forward midship
            (0.50f, -0.05f),  // Max beam
            (0.49f, -0.18f),  // Aft midship
            (0.45f, -0.30f),  // Aft quarter
            (0.38f, -0.40f),  // Stern quarter
            (0.28f, -0.47f),  // Stern taper
            (0.18f, -0.50f),  // Stern edge
        };
        
        float deckY = 0.10f;
        float keelY = -0.20f;

        List<Vertex> verts = new();
        List<uint> idx = new();
        int pCount = profile.Length;

        // --- HULL SHELL ---
        for (int i = 0; i < pCount; i++)
        {
            var (x, z) = profile[i];
            float keelX = x * 0.5f;
            verts.Add(new Vertex(new( x, deckY, z), new(0, 1, 0), new((float)i / pCount, 0)));
            verts.Add(new Vertex(new(-x, deckY, z), new(0, 1, 0), new((float)i / pCount, 1)));
            verts.Add(new Vertex(new( keelX, keelY, z), new(0, -1, 0), new((float)i / pCount, 0)));
            verts.Add(new Vertex(new(-keelX, keelY, z), new(0, -1, 0), new((float)i / pCount, 1)));
        }
        for (int i = 0; i < pCount - 1; i++)
        {
            uint b = (uint)(i * 4);
            idx.AddRange(new uint[] { b, b+4, b+5, b, b+5, b+1 }); // deck
            idx.AddRange(new uint[] { b, b+2, b+6, b, b+6, b+4 }); // port
            idx.AddRange(new uint[] { b+1, b+5, b+7, b+1, b+7, b+3 }); // starboard
            idx.AddRange(new uint[] { b+2, b+7, b+6, b+2, b+3, b+7 }); // keel
        }
        // Stern face
        uint sb = (uint)((pCount - 1) * 4);
        idx.AddRange(new uint[] { sb, sb+1, sb+3, sb, sb+3, sb+2 });

        // --- Helper: Add a box at position with size ---
        void AddBox(float cx, float cy, float cz, float sx, float sy, float sz)
        {
            uint bv = (uint)verts.Count;
            float hx = sx/2, hy = sy/2, hz = sz/2;
            // 8 corner verts
            verts.Add(new Vertex(new(cx-hx, cy+hy, cz+hz), new(0,1,0), new(0,0)));  // 0: top front left
            verts.Add(new Vertex(new(cx+hx, cy+hy, cz+hz), new(0,1,0), new(1,0)));  // 1: top front right
            verts.Add(new Vertex(new(cx+hx, cy+hy, cz-hz), new(0,1,0), new(1,1)));  // 2: top back right
            verts.Add(new Vertex(new(cx-hx, cy+hy, cz-hz), new(0,1,0), new(0,1)));  // 3: top back left
            verts.Add(new Vertex(new(cx-hx, cy-hy, cz+hz), new(0,-1,0), new(0,0))); // 4: bot front left
            verts.Add(new Vertex(new(cx+hx, cy-hy, cz+hz), new(0,-1,0), new(1,0))); // 5: bot front right
            verts.Add(new Vertex(new(cx+hx, cy-hy, cz-hz), new(0,-1,0), new(1,1))); // 6: bot back right
            verts.Add(new Vertex(new(cx-hx, cy-hy, cz-hz), new(0,-1,0), new(0,1))); // 7: bot back left
            // Top
            idx.AddRange(new uint[] { bv, bv+1, bv+2, bv, bv+2, bv+3 });
            // Front
            idx.AddRange(new uint[] { bv+4, bv+5, bv+1, bv+4, bv+1, bv });
            // Back
            idx.AddRange(new uint[] { bv+7, bv+3, bv+2, bv+7, bv+2, bv+6 });
            // Left
            idx.AddRange(new uint[] { bv+7, bv+4, bv, bv+7, bv, bv+3 });
            // Right
            idx.AddRange(new uint[] { bv+5, bv+6, bv+2, bv+5, bv+2, bv+1 });
            // Bottom
            idx.AddRange(new uint[] { bv+7, bv+6, bv+5, bv+7, bv+5, bv+4 });
        }

        // --- BRIDGE / SUPERSTRUCTURE (Keep Main Block) ---
        AddBox(0, 0.22f, -0.03f,  0.30f, 0.20f, 0.18f);  // Base bridge block
        
        // Removed baked turrets/funnels — use ShipDetail entities instead

        var shipMesh = new Mesh(_gl, verts.ToArray(), idx.ToArray());
        _meshes["ship"] = shipMesh;
        Console.WriteLine($"[Renderer] 🧱 INTERNAL Ship Placeholder: {verts.Count} Verts, {idx.Count/3} Tris");
    }

    public void Clear(Vector4 color)
    {
        _gl.ClearColor(color.X, color.Y, color.Z, color.W);
        _gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
    }

    public void SetDepthMask(bool enabled)
    {
        _gl.DepthMask(enabled);
    }

    public void Begin(Matrix4x4 view, Matrix4x4 projection)
    {
        // VSync stays ON — no per-frame override needed

        // 0. CLEAR — Use mode-appropriate sky color
        if (GameEngine.Instance?.IsMaritimeMode == true)
            _gl.ClearColor(0.12f, 0.18f, 0.35f, 1.0f); // Dark blue (overridden by sky dome)
        else
            _gl.ClearColor(0.42f, 0.52f, 0.38f, 1.0f); // Green-grey haze — blends with terrain edge
        _gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
        
        // 1. NUCLEAR OPTION: DISABLE ALL SAFETY CHECKS
        _gl.Disable(EnableCap.CullFace);   // Draw both sides
        _gl.Enable(EnableCap.DepthTest);    // depth test ON for correct layering
        
        // 2. STORE MATRICES (Fix: Allow Identity)
        _view = view;
        _projection = projection;

        // Removed: Console diagnostic logging (perf)
        _frameCount++;

        // 5. CALCULATE CAMERA POS (must be before shadow update)
        if (Matrix4x4.Invert(_view, out var inv))
        {
            _cameraPos = inv.Translation;
        }

        // PERF: Update shadow light matrix ONCE per frame (was per draw call!)
        _shadowReady = false;
        if (_shadowMapping != null)
        {
            _shadowMapping.UpdateLightSpaceMatrix(_cameraPos);
            _cachedLightSpace = _shadowMapping.LightSpaceMatrix;
            _shadowReady = true;
        }

        // 3. APPLY SHADER GLOBALS (Optimization) 🚅
        if (_shader != null)
        {
            _shader.Use();
            _shader.SetUniform("uView", _view);
            _shader.SetUniform("uProj", _projection);
            _shader.SetUniform("uViewPos", _cameraPos); // FIX: Pass Camera Pos for Specular/Rim 💡✨
            _shader.SetUniform("uUseLighting", 1); // LIT mode by default 💡
            _shader.SetUniform("uTime", _totalTime); // ⏱️ Animated shader effects
        }

        _totalTime += 0.016f;

        // 6. POST-PROCESSING: Render to HDR framebuffer
        if (_enablePostProcessing) _postProcessing?.BeginScene();

        // 7. DRAW SKY DOME (only for maritime mode — tank mode uses clear color sky) 🌅
        if (GameEngine.Instance?.IsMaritimeMode == true)
            DrawSkyDome();
    }

    public void Submit(string meshId, string shaderId, Vector3 pos, Quaternion rot, Vector3 scale, Vector4 color)
    {
        // Check for multi-submesh loaded model first
        if (_loadedModels.TryGetValue(meshId, out var modelData))
        {
            if (shaderId == "ocean" && _oceanShader != null)
            {
                if (modelData.parts.Count > 0)
                    SubmitOcean(modelData.parts[0].mesh, pos, rot, scale, color);
                return;
            }
            // Shader already bound in Begin() — no redundant Use() needed
            bool unlit = (shaderId == "unlit");
            SubmitLoadedModel(modelData, pos, rot, scale, color, unlit);
            return;
        }

        if (!_meshes.TryGetValue(meshId, out var mesh))
        {
             // LAZY LOAD: If mesh not found, assume ID is a File Path and try to load it
             try 
             {
                 Console.WriteLine($"[OpenGLRenderer] Lazy Loading Mesh: {meshId}...");
                 string finalPath = meshId;
                 if (!File.Exists(finalPath))
                 {
                     finalPath = Path.Combine(AppContext.BaseDirectory, meshId);
                 }
                 
                 if (File.Exists(finalPath))
                 {
                     var loader = new ModelLoader(_gl);
                     // V24: Load as multi-part model with textures for "Master Grade" materials
                     var loaded = loader.LoadModelWithTextures(finalPath);
                     
                     var parts = new List<(Mesh mesh, uint texId, float roughness, float metallic, System.Numerics.Vector3 emissive, uint normalMapId)>();
                     foreach (var sm in loaded.SubMeshes)
                     {
                         uint texId = sm.HasTexture ? CreateGLTexture(sm.TextureData, sm.TextureWidth, sm.TextureHeight) : 0;
                         parts.Add((sm.Mesh, texId, sm.Roughness, sm.Metallic, sm.Emissive, 0));
                     }
                     
                     _loadedModels[meshId] = (parts, loaded.HasTexture);
                     if (parts.Count > 0) _meshes[meshId] = parts[0].mesh;
                     
                     // Create merged mesh for instanced rendering (all submeshes → single VAO)
                     if (parts.Count > 1)
                     {
                         var mergedLoader = new ModelLoader(_gl);
                         var mergedMesh = mergedLoader.LoadModel(finalPath);
                         _mergedMeshes[meshId] = mergedMesh;
                     }
                     else if (parts.Count == 1)
                     {
                         _mergedMeshes[meshId] = parts[0].mesh;
                     }

                     Console.WriteLine($"[OpenGLRenderer] Loaded textured V24 model '{Path.GetFileName(meshId)}' with {parts.Count} submeshes");
                     
                     // Now render it
                     _shader.Use();
                     bool unlit2 = (shaderId == "unlit");
                     SubmitLoadedModel(_loadedModels[meshId], pos, rot, scale, color, unlit2);
                     return;
                 }
                 else
                 {
                     return; 
                 }
             }
             catch (Exception ex)
             {
                 Console.WriteLine($"[OpenGLRenderer] Failed to load model '{meshId}': {ex.Message}\n{ex.StackTrace}");
                 _meshes[meshId] = null!; // Cache failure to avoid retry spam
                 return;
             }
        }

        if (mesh != null)
        {
            // Route to ocean shader for animated waves
            if (shaderId == "ocean" && _oceanShader != null)
            {
                SubmitOcean(mesh, pos, rot, scale, color);
                return;
            }
            // Shader already bound in Begin() — no redundant Use() needed
            bool unlit = (shaderId == "unlit");
            SubmitMesh(mesh, pos, rot, scale, color, unlit, 0, false);
        }
    }

    /// <summary>
    /// Render a multi-submesh model, binding the correct texture per sub-mesh.
    /// </summary>
    private void SubmitLoadedModel((List<(Mesh mesh, uint texId, float roughness, float metallic, System.Numerics.Vector3 emissive, uint normalMapId)> parts, bool hasAnyTexture) model, 
        Vector3 pos, Quaternion rot, Vector3 scale, Vector4 color, bool unlit)
    {
        // Subtle 15% faction tint — enough to tell fleets apart without washing out materials
        // Red (1,0,0) → (1.0, 0.85, 0.85) — warm cast
        // Blue (0,0,1) → (0.85, 0.85, 1.0) — cool cast
        const float tint = 0.15f;
        Vector4 modelColor = new Vector4(
            1.0f - tint * (1.0f - color.X),
            1.0f - tint * (1.0f - color.Y),
            1.0f - tint * (1.0f - color.Z),
            color.W
        );
        
        foreach (var (mesh, texId, roughness, metallic, emissive, normalMapId) in model.parts)
        {
            SubmitMesh(mesh, pos, rot, scale, modelColor, unlit, texId, texId != 0, roughness, metallic, emissive, normalMapId);
        }
    }
    
    public void QueueReload(string meshId, string path)
    {
        _pendingReloads.Enqueue((meshId, path));
    }

    private void SubmitMesh(Mesh mesh, System.Numerics.Vector3 pos, System.Numerics.Quaternion rot, System.Numerics.Vector3 scale, System.Numerics.Vector4 color, bool unlit = false, uint textureId = 0, bool useTexture = false, float roughness = 0.5f, float metallic = 0.0f, System.Numerics.Vector3 emissive = default, uint normalMapId = 0)
    {
        // uTime already set once per frame in Begin()
        _shader.SetUniform("uPosition", pos);
        _shader.SetUniform("uRotation", rot);
        _shader.SetUniform("uScale", scale);
        _shader.SetUniform("uColor", color);

        if (unlit)
        {
            // FAST PATH: Unlit particles skip ALL lighting/shadow/texture/PBR setup ⚡
            _shader.SetUniform("uUseLighting", 0);
            _shader.SetUniform("uUseTexture", 0);
            _shader.SetUniform("uUseNormalMap", 0);
            _shader.SetUniform("uUseShadows", 0);
            mesh.Draw(_gl);
            return;
        }

        // Full lit path — textures, normal maps, shadows, PBR
        // Texture binding 🎨
        if (useTexture && textureId != 0)
        {
            _gl.ActiveTexture(TextureUnit.Texture0);
            _gl.BindTexture(TextureTarget.Texture2D, textureId);
            _shader.SetUniform("uTexture", 0);
            _shader.SetUniform("uUseTexture", 1);
        }
        else
        {
            _shader.SetUniform("uUseTexture", 0);
        }
        
        // Normal map binding 🗺️
        if (normalMapId != 0)
        {
            _gl.ActiveTexture(TextureUnit.Texture1);
            _gl.BindTexture(TextureTarget.Texture2D, normalMapId);
            _shader.SetUniform("uNormalMap", 1);
            _shader.SetUniform("uUseNormalMap", 1);
        }
        else
        {
            _shader.SetUniform("uUseNormalMap", 0);
        }
        
        // Shadow map binding 🌑 (light matrix cached per-frame in Begin())
        if (_shadowReady)
        {
            _shadowMapping!.BindShadowMap(5);
            _shader.SetUniform("uShadowMap", 5);
            _shader.SetUniform("uLightSpaceMatrix", _cachedLightSpace);
            _shader.SetUniform("uShadowBias", _shadowMapping.ShadowBias);
            _shader.SetUniform("uPCFSamples", _shadowMapping.PCFSamples);
            _shader.SetUniform("uUseShadows", 1);
        }
        else
        {
            _shader.SetUniform("uUseShadows", 0);
        }

        _shader.SetUniform("uUseLighting", 1); // Lit 💡
        _shader.SetUniform("uViewPos", _cameraPos);
        
        // PBR material uniforms — defaults preserve existing visual look
        _shader.SetUniform("uRoughness", roughness);
        _shader.SetUniform("uMetallic", metallic);
        _shader.SetUniform("uEmissive", emissive);
        
        mesh.Draw(_gl);
        
        // Unbind textures after drawing
        if (useTexture && textureId != 0)
        {
            _gl.ActiveTexture(TextureUnit.Texture0);
            _gl.BindTexture(TextureTarget.Texture2D, 0);
        }
        if (normalMapId != 0)
        {
            _gl.ActiveTexture(TextureUnit.Texture1);
            _gl.BindTexture(TextureTarget.Texture2D, 0);
        }
    }

    /// <summary>
    /// Create an OpenGL texture from raw RGBA pixel data.
    /// </summary>
    private uint CreateGLTexture(byte[] pixels, int width, int height)
    {
        uint texId = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texId);
        
        // Upload pixel data
        unsafe
        {
            fixed (byte* ptr = pixels)
            {
                _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, 
                    (uint)width, (uint)height, 0, 
                    PixelFormat.Rgba, PixelType.UnsignedByte, ptr);
            }
        }
        
        // Generate mipmaps for better quality at distance
        _gl.GenerateMipmap(TextureTarget.Texture2D);
        
        // Filtering
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        
        // Wrapping
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        
        _gl.BindTexture(TextureTarget.Texture2D, 0);
        return texId;
    }


    public void Submit(string meshId, string shaderId, Matrix4x4 model, Vector4 color)
    {
        // ... (Keep existing for compatibility but we move to Atomic)
        if (_meshes.TryGetValue(meshId, out var mesh) && _shader != null)
        {
            _shader.Use();
            // Fallback: Send identity for Pos/Rot/Scale if using legacy matrix
            _shader.SetUniform("uPosition", Vector3.Zero);
            _shader.SetUniform("uRotation", Quaternion.Identity);
            _shader.SetUniform("uScale", Vector3.One);
            // This uModel will be ignored by the new Atomic Shader unless we update it
            // For now, we prefer the Vector overload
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

    public void BeginLines()
    {
        if (_shader == null) return;
        _shader.Use();
        _shader.SetUniform("uView", _view);
        _shader.SetUniform("uProj", _projection);
        _shader.SetUniform("uUseLighting", 0);
    }

    public void EndLines()
    {
    }

    public void DrawLine(Vector3 start, Vector3 end, Vector4 color, float thickness = 0.12f)
    {
        if (!_meshes.TryGetValue("cube", out var cube)) return;
        
        Vector3 dir = end - start;
        float len = dir.Length();
        if (len < 0.0001f) return;
        
        Vector3 pos = start + dir * 0.5f;
        
        // --- STABLE ALIGNMENT 🛡️ ---
        var lookAt = Matrix4x4.CreateLookAt(start, end, Math.Abs(Vector3.Dot(Vector3.Normalize(dir), Vector3.UnitY)) > 0.99f ? Vector3.UnitX : Vector3.UnitY);
        if (Matrix4x4.Invert(lookAt, out var inv))
        {
            Quaternion rot = Quaternion.CreateFromRotationMatrix(inv);
            // Optimized: No shader.Use() inside loop 🚀
            _shader.SetUniform("uPosition", pos);
            _shader.SetUniform("uRotation", rot);
            _shader.SetUniform("uScale", new Vector3(thickness, thickness, len));
            _shader.SetUniform("uColor", color);
            cube.Draw(_gl);
        }
    }

    public void SubmitDebug(string meshId, int expectedIndices)
    {
        if (_meshes.TryGetValue(meshId, out var mesh))
        {
            _shader.Use();
            Console.WriteLine($"[Renderer] DebugSubmit: Mesh '{meshId}' with {expectedIndices} intended indices.");
            mesh.Draw(_gl);
        }
    }

    public void End()
    {
        // Post-processing: Apply bloom + tonemapping and render to screen
        if (_enablePostProcessing) _postProcessing?.EndScene();
    }

    /// <summary>
    /// Get mesh VAO and IndexCount for instanced rendering batch setup.
    /// Returns (0,0) if mesh isn't loaded yet or not found.
    /// </summary>
    public (uint vao, int indexCount) GetMeshInfo(string meshId)
    {
        // Check merged meshes first — single VAO with ALL submeshes for instancing
        if (_mergedMeshes.TryGetValue(meshId, out var merged) && merged != null)
        {
            return (merged.VAO, merged.IndexCount);
        }
        // Fallback to loaded model parts[0]
        if (_loadedModels.TryGetValue(meshId, out var model) && model.parts.Count > 0)
        {
            var mesh = model.parts[0].mesh;
            return (mesh.VAO, mesh.IndexCount);
        }
        // Then check primitive meshes
        if (_meshes.TryGetValue(meshId, out var primMesh) && primMesh != null)
        {
            return (primMesh.VAO, primMesh.IndexCount);
        }
        return (0, 0);
    }

    /// <summary>
    /// Check if a meshId is a loaded GLB model (has per-material textures).
    /// These should be rendered via Submit() not instancing.
    /// </summary>
    public bool IsLoadedModel(string meshId) => _loadedModels.ContainsKey(meshId);

    /// <summary>
    /// Trigger lazy loading of a mesh if not yet loaded. Call during scene setup.
    /// </summary>
    public void EnsureMeshLoaded(string meshId)
    {
        if (_meshes.ContainsKey(meshId) || _loadedModels.ContainsKey(meshId)) return;
        // Submit with dummy data to trigger lazy load
        Submit(meshId, "default", Vector3.Zero, Quaternion.Identity, Vector3.Zero, Vector4.Zero);
    }

    public Vector2 WindowSize => new Vector2(_window.Size.X, _window.Size.Y);

    public void DrawUI(System.Numerics.Vector2 position, System.Numerics.Vector2 size, System.Numerics.Vector4 color)
    {
        if (_shader == null || _quadMesh == null) return;

        // 1. NUCLEAR UI STATE
        _gl.Disable(EnableCap.DepthTest);  // Always draw on top
        _gl.Disable(EnableCap.CullFace);   // DRAW BOTH SIDES (Fixes the "Triangle" bug)
        
        _shader.Use();

        // 2. ORTHOGRAPHIC PROJECTION
        var ortho = System.Numerics.Matrix4x4.CreateOrthographicOffCenter(0, _window.Size.X, _window.Size.Y, 0, -1, 1);
        
        // 3. TRANSFORM
        _shader.SetUniform("uPosition", new System.Numerics.Vector3(position.X + size.X / 2, position.Y + size.Y / 2, 0));
        _shader.SetUniform("uRotation", System.Numerics.Quaternion.Identity);
        _shader.SetUniform("uScale", new System.Numerics.Vector3(size.X, size.Y, 1.0f));

        _shader.SetUniform("uProj", ortho);
        _shader.SetUniform("uView", System.Numerics.Matrix4x4.Identity);
        _shader.SetUniform("uColor", color);
        _shader.SetUniform("uUseLighting", 0); // Flat color

        _quadMesh.Draw(_gl);

        // Restore State
        _gl.Enable(EnableCap.DepthTest);
    }

    public Vector2 WorldToScreen(Vector3 worldPos)
    {
        // 1. Transform to Clip Space
        Vector4 clipSpace = Vector4.Transform(new Vector4(worldPos, 1.0f), _view * _projection);
        
        if (clipSpace.W <= 0) return new Vector2(-1000, -1000); // Behind camera

        // 2. Perspective Divide (NDC)
        Vector3 ndc = new Vector3(clipSpace.X / clipSpace.W, clipSpace.Y / clipSpace.W, clipSpace.Z / clipSpace.W);

        // 3. Transform to Screen Space
        return new Vector2(
            (ndc.X + 1.0f) * 0.5f * _window.Size.X,
            (1.0f - (ndc.Y + 1.0f) * 0.5f) * _window.Size.Y // Flip Y for screen space (0,0 is top-left)
        );
    }

    /// <summary>
    /// Render procedural sky dome — gradient sky with sun, haze, and cloud wisps.
    /// Rendered as a sphere centered on camera with depth write disabled.
    /// </summary>
    private void DrawSkyDome()
    {
        if (_skyShader == null || !_meshes.TryGetValue("sphere", out var sphereMesh)) return;

        // Disable depth writing so sky is always behind everything
        _gl.DepthMask(false);
        _gl.DepthFunc(DepthFunction.Lequal); // Pass at equal depth (far plane)

        _skyShader.Use();
        _skyShader.SetUniform("uView", _view);
        _skyShader.SetUniform("uProj", _projection);
        _skyShader.SetUniform("uCameraPos", _cameraPos);
        _skyShader.SetUniform("uTime", _totalTime);
        _skyShader.SetUniform("uNightFactor", NightDarkness);
        _skyShader.SetUniform("uFogDensity", FogDensity);
        // Sun direction — matches key light in shader.frag for consistency
        _skyShader.SetUniform("uSunDir", Vector3.Normalize(new Vector3(0.5f, 0.8f, 0.3f)));

        sphereMesh.Draw(_gl);

        // Restore depth state
        _gl.DepthMask(true);
        _gl.DepthFunc(DepthFunction.Less);

        // Restore main shader for subsequent draws
        _shader?.Use();
    }

    public void Dispose()
    {
        _testMesh?.Dispose();
        _quadMesh?.Dispose();
        _shader?.Dispose();
        _skyShader?.Dispose();
        _oceanShader?.Dispose();
        _postProcessing?.Dispose();
        _gl?.Dispose();
    }

    /// <summary>
    /// Submit ocean plane with animated wave shader.
    /// </summary>
    public void SubmitOcean(Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Vector4 color)
    {
        var shader = _oceanShader ?? _shader; // fallback to default if ocean shader missing
        shader.Use();
        shader.SetUniform("uTime", _totalTime);
        shader.SetUniform("uNightFactor", NightDarkness);
        shader.SetUniform("uFogDensity", FogDensity);
        shader.SetUniform("uSeaState", SeaState);
        shader.SetUniform("uView", _view);
        shader.SetUniform("uProj", _projection);
        shader.SetUniform("uPosition", pos);
        shader.SetUniform("uRotation", rot);
        shader.SetUniform("uScale", scale);
        shader.SetUniform("uColor", color);
        shader.SetUniform("uViewPos", _cameraPos);
        mesh.Draw(_gl);
        // Restore main shader for subsequent draws
        _shader.Use();
    }
}
