using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.UI;

/// <summary>
/// Screen-space UI rendering system. Renders panels, labels, health bars,
/// and icons using orthographic projection and the texture atlas.
/// </summary>
public class UIRenderer : IDisposable
{
    private readonly GL _gl;
    private uint _shader;
    private uint _vao;
    private uint _vbo;
    
    // Batch rendering
    private readonly List<UIVertex> _vertices = new(4096);
    private int _drawCalls;
    private bool _initialized;
    
    // Screen dimensions for orthographic projection
    public int ScreenWidth { get; private set; }
    public int ScreenHeight { get; private set; }
    
    public UIRenderer(GL gl)
    {
        _gl = gl;
    }
    
    public unsafe void Initialize(int screenWidth, int screenHeight)
    {
        ScreenWidth = screenWidth;
        ScreenHeight = screenHeight;
        
        // Create UI shader (embedded)
        CreateShader();
        
        // Create dynamic vertex buffer
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(4096 * sizeof(UIVertex)), null, BufferUsageARB.DynamicDraw);
        
        // Position (2 floats)
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, (uint)sizeof(UIVertex), (void*)0);
        // UV (2 floats)
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, (uint)sizeof(UIVertex), (void*)8);
        // Color (4 floats)
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, (uint)sizeof(UIVertex), (void*)16);
        
        _gl.BindVertexArray(0);
        
        _initialized = true;
        Console.WriteLine($"[UIRenderer] Initialized {screenWidth}x{screenHeight}");
    }
    
    /// <summary>
    /// Begin a new UI frame.
    /// </summary>
    public void Begin()
    {
        _vertices.Clear();
        _drawCalls = 0;
    }
    
    /// <summary>
    /// Draw a filled rectangle.
    /// </summary>
    public void DrawRect(float x, float y, float w, float h, Vector4 color)
    {
        AddQuad(x, y, w, h, 0, 0, 0, 0, color);
    }
    
    /// <summary>
    /// Draw a rectangle with rounded appearance (via color gradient).
    /// </summary>
    public void DrawPanel(float x, float y, float w, float h, Vector4 bgColor, float borderWidth = 2)
    {
        // Border
        var borderColor = new Vector4(bgColor.X * 0.5f, bgColor.Y * 0.5f, bgColor.Z * 0.5f, bgColor.W);
        DrawRect(x - borderWidth, y - borderWidth, w + borderWidth * 2, h + borderWidth * 2, borderColor);
        // Background
        DrawRect(x, y, w, h, bgColor);
    }
    
    /// <summary>
    /// Draw a health bar (background + fill).
    /// </summary>
    public void DrawHealthBar(float x, float y, float w, float h, float fillPct, Vector4? fillColor = null, Vector4? bgColor = null)
    {
        fillPct = MathF.Max(0, MathF.Min(1, fillPct));
        
        var bg = bgColor ?? new Vector4(0.2f, 0.2f, 0.2f, 0.8f);
        var fg = fillColor ?? HealthColor(fillPct);
        
        // Background
        DrawRect(x, y, w, h, bg);
        // Fill
        DrawRect(x, y, w * fillPct, h, fg);
    }
    
    /// <summary>
    /// Draw a progress bar with label background.
    /// </summary>
    public void DrawProgressBar(float x, float y, float w, float h, float pct, string label, Vector4 color)
    {
        DrawPanel(x, y, w, h, new Vector4(0.1f, 0.1f, 0.1f, 0.8f));
        DrawRect(x + 2, y + 2, (w - 4) * MathF.Max(0, MathF.Min(1, pct)), h - 4, color);
    }
    
    /// <summary>
    /// Draw a minimap frame.
    /// </summary>
    public void DrawMinimap(float x, float y, float size, Vector4 bgColor)
    {
        // Border
        DrawRect(x - 2, y - 2, size + 4, size + 4, new Vector4(0.3f, 0.3f, 0.3f, 0.9f));
        // Background
        DrawRect(x, y, size, size, bgColor);
    }
    
    /// <summary>
    /// Draw a dot on the minimap at a relative position.
    /// </summary>
    public void DrawMinimapDot(float minimapX, float minimapY, float minimapSize, 
        float worldX, float worldZ, float worldHalfSize, float dotSize, Vector4 color)
    {
        float relX = (worldX + worldHalfSize) / (worldHalfSize * 2);
        float relZ = (worldZ + worldHalfSize) / (worldHalfSize * 2);
        
        float px = minimapX + relX * minimapSize - dotSize * 0.5f;
        float py = minimapY + relZ * minimapSize - dotSize * 0.5f;
        
        DrawRect(px, py, dotSize, dotSize, color);
    }
    
    /// <summary>
    /// Flush all accumulated UI geometry to the GPU and render.
    /// </summary>
    public unsafe void End()
    {
        if (!_initialized || _vertices.Count == 0) return;
        
        // Disable depth test for UI
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        
        _gl.UseProgram(_shader);
        
        // Set orthographic projection
        _gl.Uniform2(_gl.GetUniformLocation(_shader, "uScreenSize"), (float)ScreenWidth, (float)ScreenHeight);
        
        // Upload vertex data
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        
        var array = _vertices.ToArray();
        fixed (UIVertex* ptr = array)
        {
            _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, 
                (nuint)(array.Length * sizeof(UIVertex)), ptr);
        }
        
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_vertices.Count);
        _drawCalls = 1;
        
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.Blend);
        _gl.Enable(EnableCap.DepthTest);
    }
    
    public void Resize(int width, int height)
    {
        ScreenWidth = width;
        ScreenHeight = height;
    }
    
    private void AddQuad(float x, float y, float w, float h,
        float u0, float v0, float u1, float v1, Vector4 color)
    {
        var tl = new UIVertex(x, y, u0, v0, color);
        var tr = new UIVertex(x + w, y, u1, v0, color);
        var bl = new UIVertex(x, y + h, u0, v1, color);
        var br = new UIVertex(x + w, y + h, u1, v1, color);
        
        _vertices.Add(tl); _vertices.Add(bl); _vertices.Add(tr);
        _vertices.Add(tr); _vertices.Add(bl); _vertices.Add(br);
    }
    
    private static Vector4 HealthColor(float pct)
    {
        if (pct > 0.6f) return new Vector4(0.2f, 0.8f, 0.2f, 0.9f);  // Green
        if (pct > 0.3f) return new Vector4(0.9f, 0.7f, 0.1f, 0.9f);  // Yellow
        return new Vector4(0.9f, 0.2f, 0.1f, 0.9f);                   // Red
    }
    
    private void CreateShader()
    {
        string vertSrc = @"
            #version 330 core
            layout (location = 0) in vec2 aPos;
            layout (location = 1) in vec2 aTexCoord;
            layout (location = 2) in vec4 aColor;
            
            uniform vec2 uScreenSize;
            
            out vec2 vTexCoord;
            out vec4 vColor;
            
            void main() {
                // Convert pixel coords to NDC
                vec2 ndc = (aPos / uScreenSize) * 2.0 - 1.0;
                ndc.y = -ndc.y; // Flip Y (screen origin = top-left)
                gl_Position = vec4(ndc, 0.0, 1.0);
                vTexCoord = aTexCoord;
                vColor = aColor;
            }
        ";
        
        string fragSrc = @"
            #version 330 core
            in vec2 vTexCoord;
            in vec4 vColor;
            out vec4 FragColor;
            
            void main() {
                FragColor = vColor;
            }
        ";
        
        uint vert = _gl.CreateShader(ShaderType.VertexShader);
        _gl.ShaderSource(vert, vertSrc);
        _gl.CompileShader(vert);
        
        uint frag = _gl.CreateShader(ShaderType.FragmentShader);
        _gl.ShaderSource(frag, fragSrc);
        _gl.CompileShader(frag);
        
        _shader = _gl.CreateProgram();
        _gl.AttachShader(_shader, vert);
        _gl.AttachShader(_shader, frag);
        _gl.LinkProgram(_shader);
        
        _gl.DeleteShader(vert);
        _gl.DeleteShader(frag);
    }
    
    public void Dispose()
    {
        if (_initialized)
        {
            _gl.DeleteProgram(_shader);
            _gl.DeleteVertexArray(_vao);
            _gl.DeleteBuffer(_vbo);
            _initialized = false;
        }
    }
}

/// <summary>
/// UI vertex: screen position, UV, color.
/// </summary>
public struct UIVertex
{
    public float X, Y;         // Screen position (pixels)
    public float U, V;         // UV for texture atlas
    public float R, G, B, A;   // Color
    
    public UIVertex(float x, float y, float u, float v, Vector4 color)
    {
        X = x; Y = y; U = u; V = v;
        R = color.X; G = color.Y; B = color.Z; A = color.W;
    }
}
