using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Terrain decal system. Projects decals (tank tracks, scorch marks, blood) onto terrain
/// using deferred projected textures. Batched rendering with atlas UV lookup.
/// </summary>
public class DecalSystem : IDisposable
{
    private readonly GL _gl;
    
    // Decal instances
    private readonly List<Decal> _decals = new();
    private bool _dirty;
    
    // GPU resources
    private uint _shader;
    private uint _vao, _vbo, _instanceVbo;
    private bool _initialized;
    
    /// <summary>Maximum number of active decals.</summary>
    public int MaxDecals { get; set; } = 4096;
    
    /// <summary>Decal fade time in seconds. 0 = permanent.</summary>
    public float DefaultFadeTime { get; set; } = 0f;
    
    public int ActiveDecals => _decals.Count;
    
    public DecalSystem(GL gl)
    {
        _gl = gl;
    }
    
    public unsafe void Initialize()
    {
        // Decal quad: flat on XZ plane, centered at origin
        float[] quadVerts = {
            -0.5f, 0f, -0.5f,  0f, 0f,
             0.5f, 0f, -0.5f,  1f, 0f,
            -0.5f, 0f,  0.5f,  0f, 1f,
             0.5f, 0f, -0.5f,  1f, 0f,
             0.5f, 0f,  0.5f,  1f, 1f,
            -0.5f, 0f,  0.5f,  0f, 1f,
        };
        
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _instanceVbo = _gl.GenBuffer();
        
        _gl.BindVertexArray(_vao);
        
        // Quad geometry
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = quadVerts)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(quadVerts.Length * sizeof(float)),
                p, BufferUsageARB.StaticDraw);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 5 * sizeof(float), null);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 5 * sizeof(float), (void*)(3 * sizeof(float)));
        
        // Instance data buffer
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(MaxDecals * sizeof(DecalGPU)),
            null, BufferUsageARB.DynamicDraw);
        
        // Instance: position (vec3)
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false,
            (uint)sizeof(DecalGPU), (void*)0);
        _gl.VertexAttribDivisor(2, 1);
        
        // Instance: scale + rotation (vec3: scaleX, scaleZ, rotation)
        _gl.EnableVertexAttribArray(3);
        _gl.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false,
            (uint)sizeof(DecalGPU), (void*)(3 * sizeof(float)));
        _gl.VertexAttribDivisor(3, 1);
        
        // Instance: color + alpha (vec4)
        _gl.EnableVertexAttribArray(4);
        _gl.VertexAttribPointer(4, 4, VertexAttribPointerType.Float, false,
            (uint)sizeof(DecalGPU), (void*)(6 * sizeof(float)));
        _gl.VertexAttribDivisor(4, 1);
        
        // Instance: atlas UV offset + size (vec4: u, v, uSize, vSize)
        _gl.EnableVertexAttribArray(5);
        _gl.VertexAttribPointer(5, 4, VertexAttribPointerType.Float, false,
            (uint)sizeof(DecalGPU), (void*)(10 * sizeof(float)));
        _gl.VertexAttribDivisor(5, 1);
        
        _gl.BindVertexArray(0);
        
        CreateShader();
        _initialized = true;
        Console.WriteLine("[DecalSystem] Initialized");
    }
    
    // ═══════════════════════════════════════════════════
    // DECAL PLACEMENT
    // ═══════════════════════════════════════════════════
    
    /// <summary>Place a tank track decal segment.</summary>
    public void AddTrackMark(Vector3 position, float rotation, float width = 2f, float length = 0.8f)
    {
        AddDecal(new Decal
        {
            Position = position + Vector3.UnitY * 0.05f, // Slight offset above terrain
            Rotation = rotation,
            ScaleX = width,
            ScaleZ = length,
            Color = new Vector4(0.2f, 0.18f, 0.15f, 0.6f),
            Type = DecalType.Track,
            AtlasUV = new Vector4(0, 0, 0.25f, 0.25f), // Top-left quarter of atlas
            FadeTime = 120f, // 2 minutes
        });
    }
    
    /// <summary>Place an explosion scorch mark.</summary>
    public void AddScorchMark(Vector3 position, float radius)
    {
        AddDecal(new Decal
        {
            Position = position + Vector3.UnitY * 0.03f,
            Rotation = new Random().NextSingle() * MathF.PI * 2,
            ScaleX = radius * 2,
            ScaleZ = radius * 2,
            Color = new Vector4(0.1f, 0.08f, 0.05f, 0.8f),
            Type = DecalType.Scorch,
            AtlasUV = new Vector4(0.25f, 0, 0.25f, 0.25f),
            FadeTime = 0, // Permanent
        });
    }
    
    /// <summary>Place a blood splatter decal.</summary>
    public void AddBloodSplatter(Vector3 position, float size = 1.5f)
    {
        AddDecal(new Decal
        {
            Position = position + Vector3.UnitY * 0.04f,
            Rotation = new Random().NextSingle() * MathF.PI * 2,
            ScaleX = size,
            ScaleZ = size,
            Color = new Vector4(0.5f, 0.05f, 0.02f, 0.7f),
            Type = DecalType.Blood,
            AtlasUV = new Vector4(0.5f, 0, 0.25f, 0.25f),
            FadeTime = 60f,
        });
    }
    
    /// <summary>Place a road marking or painted line.</summary>
    public void AddRoadMarking(Vector3 position, float rotation, float width = 0.3f, float length = 3f)
    {
        AddDecal(new Decal
        {
            Position = position + Vector3.UnitY * 0.02f,
            Rotation = rotation,
            ScaleX = width,
            ScaleZ = length,
            Color = new Vector4(0.9f, 0.9f, 0.8f, 0.9f),
            Type = DecalType.RoadMark,
            AtlasUV = new Vector4(0.75f, 0, 0.25f, 0.25f),
            FadeTime = 0,
        });
    }
    
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddDecal(Decal decal)
    {
        if (_decals.Count >= MaxDecals)
        {
            // Remove oldest decal
            _decals.RemoveAt(0);
        }
        _decals.Add(decal);
        _dirty = true;
    }
    
    // ═══════════════════════════════════════════════════
    // UPDATE & RENDER
    // ═══════════════════════════════════════════════════
    
    /// <summary>Update decal fading. Call every frame.</summary>
    public void Update(float dt)
    {
        for (int i = _decals.Count - 1; i >= 0; i--)
        {
            var d = _decals[i];
            if (d.FadeTime > 0)
            {
                d.Age += dt;
                if (d.Age > d.FadeTime)
                {
                    _decals.RemoveAt(i);
                    _dirty = true;
                    continue;
                }
                // Fade alpha in last 20% of lifetime
                float fadeStart = d.FadeTime * 0.8f;
                if (d.Age > fadeStart)
                {
                    d.Color.W = d.OriginalAlpha * (1f - (d.Age - fadeStart) / (d.FadeTime * 0.2f));
                    _dirty = true;
                }
                _decals[i] = d;
            }
        }
    }
    
    /// <summary>Render all decals as instanced quads.</summary>
    public unsafe void Render(Matrix4x4 viewProj)
    {
        if (!_initialized || _decals.Count == 0) return;
        
        // Upload if dirty
        if (_dirty)
        {
            var gpuData = new DecalGPU[_decals.Count];
            for (int i = 0; i < _decals.Count; i++)
            {
                var d = _decals[i];
                gpuData[i] = new DecalGPU
                {
                    PosX = d.Position.X, PosY = d.Position.Y, PosZ = d.Position.Z,
                    ScaleX = d.ScaleX, ScaleZ = d.ScaleZ, Rotation = d.Rotation,
                    R = d.Color.X, G = d.Color.Y, B = d.Color.Z, A = d.Color.W,
                    AtlasU = d.AtlasUV.X, AtlasV = d.AtlasUV.Y,
                    AtlasSizeU = d.AtlasUV.Z, AtlasSizeV = d.AtlasUV.W
                };
            }
            
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
            fixed (DecalGPU* p = gpuData)
                _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0,
                    (nuint)(gpuData.Length * sizeof(DecalGPU)), p);
            _dirty = false;
        }
        
        _gl.UseProgram(_shader);
        _gl.UniformMatrix4(_gl.GetUniformLocation(_shader, "uViewProj"), 1, false, (float*)&viewProj);
        
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.CullFace);
        _gl.DepthMask(false); // Don't write depth for decals
        
        _gl.BindVertexArray(_vao);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, 6, (uint)_decals.Count);
        
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.CullFace);
        _gl.Disable(EnableCap.Blend);
    }
    
    private void CreateShader()
    {
        string vert = @"#version 330 core
            layout(location=0) in vec3 aPos;
            layout(location=1) in vec2 aUV;
            layout(location=2) in vec3 iPos;
            layout(location=3) in vec3 iScaleRot;  // scaleX, scaleZ, rotation
            layout(location=4) in vec4 iColor;
            layout(location=5) in vec4 iAtlas;      // u, v, sizeU, sizeV
            
            uniform mat4 uViewProj;
            
            out vec2 vUV;
            out vec4 vColor;
            out vec4 vAtlas;
            
            void main() {
                // Rotate quad around Y axis
                float c = cos(iScaleRot.z);
                float s = sin(iScaleRot.z);
                
                vec3 pos = aPos;
                pos.x *= iScaleRot.x;
                pos.z *= iScaleRot.y;
                
                vec3 rotated = vec3(
                    pos.x * c - pos.z * s,
                    pos.y,
                    pos.x * s + pos.z * c
                );
                
                vec3 worldPos = rotated + iPos;
                gl_Position = uViewProj * vec4(worldPos, 1.0);
                
                // Map UV to atlas region
                vUV = aUV;
                vColor = iColor;
                vAtlas = iAtlas;
            }";
        
        string frag = @"#version 330 core
            in vec2 vUV;
            in vec4 vColor;
            in vec4 vAtlas;
            out vec4 FragColor;
            
            void main() {
                // Atlas UV transform
                vec2 atlasUV = vAtlas.xy + vUV * vAtlas.zw;
                
                // Procedural pattern based on decal type
                // Radial gradient for scorch marks
                float dist = length(vUV - vec2(0.5));
                float radial = 1.0 - smoothstep(0.3, 0.5, dist);
                
                // Noise-like variation
                float noise = fract(sin(dot(vUV * 31.7, vec2(127.1, 311.7))) * 43758.5);
                float pattern = radial * (0.7 + 0.3 * noise);
                
                FragColor = vec4(vColor.rgb, vColor.a * pattern);
            }";
        
        uint vs = _gl.CreateShader(ShaderType.VertexShader); _gl.ShaderSource(vs, vert); _gl.CompileShader(vs);
        uint fs = _gl.CreateShader(ShaderType.FragmentShader); _gl.ShaderSource(fs, frag); _gl.CompileShader(fs);
        _shader = _gl.CreateProgram(); _gl.AttachShader(_shader, vs); _gl.AttachShader(_shader, fs); _gl.LinkProgram(_shader);
        _gl.DeleteShader(vs); _gl.DeleteShader(fs);
    }
    
    public void Dispose()
    {
        if (!_initialized) return;
        _gl.DeleteProgram(_shader);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_instanceVbo);
        _initialized = false;
    }
}

// ═══════════════════════════════════════════════════
// DATA
// ═══════════════════════════════════════════════════

public struct Decal
{
    public Vector3 Position;
    public float Rotation;
    public float ScaleX, ScaleZ;
    public Vector4 Color;
    public DecalType Type;
    public Vector4 AtlasUV; // U, V, sizeU, sizeV
    public float FadeTime;
    public float Age;
    public float OriginalAlpha;
}

public enum DecalType { Track, Scorch, Blood, RoadMark }

public struct DecalGPU
{
    public float PosX, PosY, PosZ;
    public float ScaleX, ScaleZ, Rotation;
    public float R, G, B, A;
    public float AtlasU, AtlasV, AtlasSizeU, AtlasSizeV;
}
