using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// GPU-instanced vegetation renderer. Renders thousands of grass blades and small
/// plants as billboard quads with wind animation via vertex shader.
/// </summary>
public class VegetationRenderer : IDisposable
{
    private readonly GL _gl;
    
    // Grass blade quad
    private uint _bladeVao;
    private uint _bladeVbo;
    private uint _instanceVbo;  // Per-instance data
    
    // Shader with wind animation
    private uint _shader;
    
    // Instance data
    private readonly List<GrassInstance> _instances = new();
    private bool _dirty = true;
    private int _instanceCount;
    private bool _initialized;
    
    // Settings
    public float WindStrength { get; set; } = 0.3f;
    public float WindSpeed { get; set; } = 1.5f;
    public float WindFrequency { get; set; } = 0.8f;
    public float GrassHeight { get; set; } = 1.2f;
    public float GrassWidth { get; set; } = 0.15f;
    public float FadeStartDistance { get; set; } = 200f;
    public float FadeEndDistance { get; set; } = 350f;
    
    public VegetationRenderer(GL gl)
    {
        _gl = gl;
    }
    
    public unsafe void Initialize()
    {
        // Grass blade geometry: single quad (triangle strip)
        // Vertices: bottom-left, bottom-right, top-left, top-right
        float[] bladeVerts = {
            // Position (XYZ)    UV
            -0.5f, 0.0f, 0.0f,  0.0f, 0.0f,
             0.5f, 0.0f, 0.0f,  1.0f, 0.0f,
            -0.3f, 0.5f, 0.0f,  0.2f, 0.5f,
             0.3f, 0.5f, 0.0f,  0.8f, 0.5f,
             0.0f, 1.0f, 0.0f,  0.5f, 1.0f,
        };
        
        _bladeVao = _gl.GenVertexArray();
        _bladeVbo = _gl.GenBuffer();
        _instanceVbo = _gl.GenBuffer();
        
        _gl.BindVertexArray(_bladeVao);
        
        // Blade geometry
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _bladeVbo);
        fixed (float* p = bladeVerts)
        {
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(bladeVerts.Length * sizeof(float)),
                p, BufferUsageARB.StaticDraw);
        }
        // Position
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 5 * sizeof(float), (void*)0);
        // UV
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 5 * sizeof(float), (void*)(3 * sizeof(float)));
        
        // Instance data buffer (will be filled later)
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
        // Instance position (vec3)
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, (uint)sizeof(GrassInstance), (void*)0);
        _gl.VertexAttribDivisor(2, 1);
        // Instance color (vec3)
        _gl.EnableVertexAttribArray(3);
        _gl.VertexAttribPointer(3, 3, VertexAttribPointerType.Float, false, (uint)sizeof(GrassInstance), (void*)(3 * sizeof(float)));
        _gl.VertexAttribDivisor(3, 1);
        // Instance scale + rotation (vec2: scale, rotation)
        _gl.EnableVertexAttribArray(4);
        _gl.VertexAttribPointer(4, 2, VertexAttribPointerType.Float, false, (uint)sizeof(GrassInstance), (void*)(6 * sizeof(float)));
        _gl.VertexAttribDivisor(4, 1);
        
        _gl.BindVertexArray(0);
        
        CreateShader();
        _initialized = true;
        Console.WriteLine("[VegetationRenderer] Initialized");
    }
    
    /// <summary>
    /// Populate grass instances from terrain heightmap.
    /// </summary>
    public void GenerateGrass(float[,] heights, float tileSize, float originOffset, 
        int density = 3, float minHeight = 0.5f, float maxHeight = 20f)
    {
        _instances.Clear();
        var rng = new Random(42);
        int width = heights.GetLength(0);
        int depth = heights.GetLength(1);
        
        for (int z = 0; z < depth - 1; z += density)
        {
            for (int x = 0; x < width - 1; x += density)
            {
                float h = heights[x, z];
                if (h < minHeight || h > maxHeight) continue;
                
                // Calculate slope — skip steep areas
                float hR = x < width - 1 ? heights[x + 1, z] : h;
                float hU = z < depth - 1 ? heights[x, z + 1] : h;
                float slope = MathF.Abs(hR - h) + MathF.Abs(hU - h);
                if (slope > tileSize * 0.6f) continue; // Too steep
                
                // Jitter position within cell
                float px = (x + (float)rng.NextDouble()) * tileSize + originOffset;
                float pz = (z + (float)rng.NextDouble()) * tileSize + originOffset;
                float py = h;
                
                // Vary color based on height
                float colorVar = (float)rng.NextDouble() * 0.15f;
                float g = 0.35f + colorVar;
                float r = 0.15f + colorVar * 0.5f;
                float b = 0.05f + colorVar * 0.3f;
                
                float scale = 0.8f + (float)rng.NextDouble() * 0.6f;
                float rot = (float)rng.NextDouble() * MathF.PI * 2;
                
                _instances.Add(new GrassInstance
                {
                    PosX = px, PosY = py, PosZ = pz,
                    ColorR = r, ColorG = g, ColorB = b,
                    Scale = scale, Rotation = rot
                });
            }
        }
        
        _instanceCount = _instances.Count;
        _dirty = true;
        Console.WriteLine($"[VegetationRenderer] Generated {_instanceCount} grass instances");
    }
    
    /// <summary>
    /// Upload instance data and render all vegetation.
    /// </summary>
    public unsafe void Render(Matrix4x4 view, Matrix4x4 proj, Vector3 cameraPos, float time)
    {
        if (!_initialized || _instanceCount == 0) return;
        
        // Upload if dirty
        if (_dirty)
        {
            var array = _instances.ToArray();
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _instanceVbo);
            fixed (GrassInstance* p = array)
            {
                _gl.BufferData(BufferTargetARB.ArrayBuffer, 
                    (nuint)(array.Length * sizeof(GrassInstance)),
                    p, BufferUsageARB.DynamicDraw);
            }
            _dirty = false;
        }
        
        _gl.UseProgram(_shader);
        
        // Uniforms
        unsafe
        {
            _gl.UniformMatrix4(_gl.GetUniformLocation(_shader, "uView"), 1, false, (float*)&view);
            _gl.UniformMatrix4(_gl.GetUniformLocation(_shader, "uProj"), 1, false, (float*)&proj);
        }
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uCameraPos"), cameraPos.X, cameraPos.Y, cameraPos.Z);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uTime"), time);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uWindStrength"), WindStrength);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uWindSpeed"), WindSpeed);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uWindFreq"), WindFrequency);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uGrassHeight"), GrassHeight);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uGrassWidth"), GrassWidth);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uFadeStart"), FadeStartDistance);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uFadeEnd"), FadeEndDistance);
        
        // Enable alpha blending for grass tips
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.CullFace);
        
        _gl.BindVertexArray(_bladeVao);
        _gl.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, 5, (uint)_instanceCount);
        _gl.BindVertexArray(0);
        
        _gl.Enable(EnableCap.CullFace);
        _gl.Disable(EnableCap.Blend);
    }
    
    private void CreateShader()
    {
        string vert = @"#version 330 core
            layout(location=0) in vec3 aPos;
            layout(location=1) in vec2 aUV;
            layout(location=2) in vec3 iPos;
            layout(location=3) in vec3 iColor;
            layout(location=4) in vec2 iScaleRot; // x=scale, y=rotation
            
            uniform mat4 uView;
            uniform mat4 uProj;
            uniform vec3 uCameraPos;
            uniform float uTime;
            uniform float uWindStrength;
            uniform float uWindSpeed;
            uniform float uWindFreq;
            uniform float uGrassHeight;
            uniform float uGrassWidth;
            uniform float uFadeStart;
            uniform float uFadeEnd;
            
            out vec3 vColor;
            out vec2 vUV;
            out float vAlpha;
            
            void main() {
                float scale = iScaleRot.x;
                float rot = iScaleRot.y;
                
                // Scale blade
                vec3 pos = aPos;
                pos.x *= uGrassWidth * scale;
                pos.y *= uGrassHeight * scale;
                
                // Billboard rotation (Y-axis only)
                float c = cos(rot);
                float s = sin(rot);
                vec3 rotated = vec3(
                    pos.x * c - pos.z * s,
                    pos.y,
                    pos.x * s + pos.z * c
                );
                
                // Wind displacement (top vertices only)
                float windPhase = iPos.x * uWindFreq + iPos.z * uWindFreq * 0.7 + uTime * uWindSpeed;
                float wind = sin(windPhase) * uWindStrength * aUV.y * aUV.y;
                rotated.x += wind;
                rotated.z += wind * 0.5;
                
                vec3 worldPos = rotated + iPos;
                
                // Distance fade
                float dist = distance(worldPos, uCameraPos);
                vAlpha = 1.0 - smoothstep(uFadeStart, uFadeEnd, dist);
                
                vColor = iColor;
                vUV = aUV;
                gl_Position = uProj * uView * vec4(worldPos, 1.0);
            }";
        
        string frag = @"#version 330 core
            in vec3 vColor;
            in vec2 vUV;
            in float vAlpha;
            out vec4 FragColor;
            
            void main() {
                if (vAlpha < 0.01) discard;
                
                // Darken base, lighten tips
                float tip = smoothstep(0.0, 1.0, vUV.y);
                vec3 color = vColor * (0.6 + 0.4 * tip);
                
                // Soft alpha at blade edges
                float edgeAlpha = smoothstep(0.0, 0.1, min(vUV.x, 1.0 - vUV.x));
                float tipAlpha = smoothstep(1.0, 0.85, vUV.y);
                
                FragColor = vec4(color, vAlpha * edgeAlpha * tipAlpha);
            }";
        
        uint vs = _gl.CreateShader(ShaderType.VertexShader); _gl.ShaderSource(vs, vert); _gl.CompileShader(vs);
        uint fs = _gl.CreateShader(ShaderType.FragmentShader); _gl.ShaderSource(fs, frag); _gl.CompileShader(fs);
        _shader = _gl.CreateProgram(); _gl.AttachShader(_shader, vs); _gl.AttachShader(_shader, fs); _gl.LinkProgram(_shader);
        _gl.DeleteShader(vs); _gl.DeleteShader(fs);
    }
    
    public void Dispose()
    {
        if (!_initialized) return;
        _gl.DeleteVertexArray(_bladeVao);
        _gl.DeleteBuffer(_bladeVbo);
        _gl.DeleteBuffer(_instanceVbo);
        _gl.DeleteProgram(_shader);
        _initialized = false;
    }
}

/// <summary>Per-instance grass data (position, color, scale, rotation).</summary>
public struct GrassInstance
{
    public float PosX, PosY, PosZ;
    public float ColorR, ColorG, ColorB;
    public float Scale, Rotation;
}
