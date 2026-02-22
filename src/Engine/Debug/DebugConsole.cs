using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Debug;

/// <summary>
/// In-engine debug console and stats overlay. Renders performance stats,
/// accepts runtime commands, and draws debug visualizations.
/// Uses the UI quad technique for text-free display (bars, numbers as rects).
/// </summary>
public class DebugConsole : IDisposable
{
    private readonly GL _gl;
    
    // Stats
    private float _fps;
    private float _frameTime;
    private float _frameTimeAccum;
    private int _frameCount;
    private float _statsTimer;
    
    // History for graphs
    private readonly float[] _fpsHistory = new float[120];
    private int _fpsHistoryIdx;
    
    // Console state
    private readonly List<string> _logLines = new(256);
    private bool _consoleVisible;
    
    // Shader + VAO for rendering debug overlays
    private uint _shader;
    private uint _vao, _vbo;
    private readonly List<DebugVertex> _vertices = new(2048);
    private bool _initialized;
    
    private int _screenWidth, _screenHeight;
    
    // Stats to display
    public int DrawCalls { get; set; }
    public int EntityCount { get; set; }
    public int CulledCount { get; set; }
    public int TriangleCount { get; set; }
    public float MemoryMB { get; set; }
    public bool ShowStats { get; set; } = true;
    public bool ShowFPSGraph { get; set; } = true;
    public bool ShowConsole => _consoleVisible;
    
    // Wireframe toggle
    public bool WireframeMode { get; set; }
    
    // Debug draw
    public bool ShowBoundingBoxes { get; set; }
    public bool ShowNavGrid { get; set; }
    public bool ShowPaths { get; set; }
    
    public DebugConsole(GL gl)
    {
        _gl = gl;
    }
    
    public unsafe void Initialize(int screenWidth, int screenHeight)
    {
        _screenWidth = screenWidth;
        _screenHeight = screenHeight;
        
        // Create simple colored-quad shader
        CreateShader();
        
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(2048 * sizeof(DebugVertex)), null, BufferUsageARB.DynamicDraw);
        
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, (uint)sizeof(DebugVertex), (void*)0);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, (uint)sizeof(DebugVertex), (void*)8);
        
        _gl.BindVertexArray(0);
        
        _initialized = true;
        Log("DebugConsole initialized");
        Log("Commands: wireframe, stats, graph, bbox, navgrid, paths");
    }
    
    /// <summary>
    /// Update frame timing stats. Call every frame.
    /// </summary>
    public void Update(float dt)
    {
        _frameCount++;
        _frameTimeAccum += dt;
        _statsTimer += dt;
        
        if (_statsTimer >= 0.25f) // Update 4x/sec
        {
            _fps = _frameCount / _statsTimer;
            _frameTime = _frameTimeAccum / _frameCount * 1000f;
            
            _fpsHistory[_fpsHistoryIdx] = _fps;
            _fpsHistoryIdx = (_fpsHistoryIdx + 1) % _fpsHistory.Length;
            
            _frameCount = 0;
            _frameTimeAccum = 0;
            _statsTimer = 0;
        }
    }
    
    /// <summary>
    /// Process a console command.
    /// </summary>
    public void ExecuteCommand(string command)
    {
        Log($"> {command}");
        var parts = command.Trim().ToLowerInvariant().Split(' ');
        
        switch (parts[0])
        {
            case "wireframe":
                WireframeMode = !WireframeMode;
                Log($"Wireframe: {WireframeMode}");
                break;
            case "stats":
                ShowStats = !ShowStats;
                Log($"Stats: {ShowStats}");
                break;
            case "graph":
                ShowFPSGraph = !ShowFPSGraph;
                Log($"FPS Graph: {ShowFPSGraph}");
                break;
            case "bbox":
                ShowBoundingBoxes = !ShowBoundingBoxes;
                Log($"Bounding boxes: {ShowBoundingBoxes}");
                break;
            case "navgrid":
                ShowNavGrid = !ShowNavGrid;
                Log($"NavGrid: {ShowNavGrid}");
                break;
            case "paths":
                ShowPaths = !ShowPaths;
                Log($"Paths: {ShowPaths}");
                break;
            case "clear":
                _logLines.Clear();
                break;
            case "help":
                Log("wireframe | stats | graph | bbox | navgrid | paths | clear");
                break;
            default:
                Log($"Unknown command: {parts[0]}");
                break;
        }
    }
    
    /// <summary>Add a line to the console log.</summary>
    public void Log(string message)
    {
        _logLines.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        if (_logLines.Count > 200) _logLines.RemoveAt(0);
    }
    
    /// <summary>Toggle console visibility.</summary>
    public void ToggleConsole() => _consoleVisible = !_consoleVisible;
    
    /// <summary>
    /// Render debug overlay: stats panel, FPS graph, console.
    /// </summary>
    public unsafe void Render()
    {
        if (!_initialized) return;
        
        _vertices.Clear();
        
        if (ShowStats)
            DrawStatsPanel();
        
        if (ShowFPSGraph)
            DrawFPSGraph();
        
        if (_consoleVisible)
            DrawConsolePanel();
        
        if (_vertices.Count == 0) return;
        
        // Render all debug quads
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        
        _gl.UseProgram(_shader);
        _gl.Uniform2(_gl.GetUniformLocation(_shader, "uScreen"), (float)_screenWidth, (float)_screenHeight);
        
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        
        var array = _vertices.ToArray();
        fixed (DebugVertex* p = array)
        {
            _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, (nuint)(array.Length * sizeof(DebugVertex)), p);
        }
        
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_vertices.Count);
        
        _gl.BindVertexArray(0);
        _gl.Disable(EnableCap.Blend);
        _gl.Enable(EnableCap.DepthTest);
    }
    
    // ═══════════════════════════════════════════════════
    // DRAWING HELPERS
    // ═══════════════════════════════════════════════════
    
    private void DrawStatsPanel()
    {
        float x = 10, y = 10, w = 220, h = 120;
        
        // Background panel
        DrawRect(x, y, w, h, new Vector4(0, 0, 0, 0.7f));
        
        // FPS bar (green = good, red = bad)
        float fpsPct = MathF.Min(1f, _fps / 60f);
        var fpsColor = fpsPct > 0.8f ? new Vector4(0.2f, 0.9f, 0.2f, 1) :
                       fpsPct > 0.5f ? new Vector4(0.9f, 0.9f, 0.2f, 1) :
                                       new Vector4(0.9f, 0.2f, 0.2f, 1);
        DrawRect(x + 5, y + 5, 60 * fpsPct, 8, fpsColor);
        
        // Frame time bar
        float ftPct = MathF.Min(1f, _frameTime / 33.3f); // 33ms = 30fps baseline
        DrawRect(x + 5, y + 18, 60 * (1f - ftPct), 8, new Vector4(0.3f, 0.7f, 0.9f, 1));
        
        // Draw calls indicator (white blocks, 1 per 100 draw calls)
        int dcBlocks = Math.Min(20, DrawCalls / 100);
        for (int i = 0; i < dcBlocks; i++)
        {
            DrawRect(x + 5 + i * 6, y + 35, 4, 8, new Vector4(1, 1, 1, 0.7f));
        }
        
        // Entity count indicator (blue blocks)
        int entityBlocks = Math.Min(20, EntityCount / 50);
        for (int i = 0; i < entityBlocks; i++)
        {
            DrawRect(x + 5 + i * 6, y + 50, 4, 8, new Vector4(0.3f, 0.5f, 1, 0.7f));
        }
        
        // Culled percentage bar (purple)
        float culledPct = EntityCount > 0 ? (float)CulledCount / EntityCount : 0;
        DrawRect(x + 5, y + 65, 100 * culledPct, 8, new Vector4(0.7f, 0.3f, 0.9f, 0.8f));
        
        // Memory bar (orange)
        float memPct = MathF.Min(1f, MemoryMB / 1024f);
        DrawRect(x + 5, y + 80, 100 * memPct, 8, new Vector4(0.9f, 0.6f, 0.2f, 0.8f));
        
        // Triangle count bar (cyan)
        float triPct = MathF.Min(1f, TriangleCount / 1000000f);
        DrawRect(x + 5, y + 95, 100 * triPct, 8, new Vector4(0.2f, 0.8f, 0.8f, 0.8f));
    }
    
    private void DrawFPSGraph()
    {
        float gx = 10, gy = 140, gw = 220, gh = 60;
        
        // Background
        DrawRect(gx, gy, gw, gh, new Vector4(0, 0, 0, 0.5f));
        
        // 60 FPS target line (green)
        float y60 = gy + gh - (60f / 120f) * gh;
        DrawRect(gx, y60, gw, 1, new Vector4(0, 0.5f, 0, 0.5f));
        
        // FPS bars
        float barW = gw / _fpsHistory.Length;
        for (int i = 0; i < _fpsHistory.Length; i++)
        {
            int idx = (_fpsHistoryIdx + i) % _fpsHistory.Length;
            float fps = _fpsHistory[idx];
            float h = (fps / 120f) * gh;
            float bx = gx + i * barW;
            float by = gy + gh - h;
            
            var col = fps >= 55 ? new Vector4(0.2f, 0.8f, 0.2f, 0.6f) :
                      fps >= 30 ? new Vector4(0.8f, 0.8f, 0.2f, 0.6f) :
                                  new Vector4(0.8f, 0.2f, 0.2f, 0.6f);
            
            if (h > 1) DrawRect(bx, by, barW - 0.5f, h, col);
        }
    }
    
    private void DrawConsolePanel()
    {
        float cx = 10, cy = _screenHeight * 0.5f, cw = _screenWidth - 20, ch = _screenHeight * 0.4f;
        
        // Background
        DrawRect(cx, cy, cw, ch, new Vector4(0, 0, 0, 0.85f));
        
        // Show recent log lines as colored bars
        int maxLines = (int)(ch / 14);
        int startIdx = Math.Max(0, _logLines.Count - maxLines);
        for (int i = startIdx; i < _logLines.Count; i++)
        {
            float lineY = cy + 5 + (i - startIdx) * 14;
            var line = _logLines[i];
            
            // Color code by content
            var color = line.Contains("error", StringComparison.OrdinalIgnoreCase) ? new Vector4(1, 0.3f, 0.3f, 0.8f) :
                        line.Contains(">") ? new Vector4(0.3f, 0.8f, 1, 0.8f) :
                        new Vector4(0.7f, 0.7f, 0.7f, 0.5f);
            
            DrawRect(cx + 5, lineY, MathF.Min(line.Length * 6, cw - 10), 10, color);
        }
    }
    
    private void DrawRect(float x, float y, float w, float h, Vector4 color)
    {
        var tl = new DebugVertex(x, y, color);
        var tr = new DebugVertex(x + w, y, color);
        var bl = new DebugVertex(x, y + h, color);
        var br = new DebugVertex(x + w, y + h, color);
        
        _vertices.Add(tl); _vertices.Add(bl); _vertices.Add(tr);
        _vertices.Add(tr); _vertices.Add(bl); _vertices.Add(br);
    }
    
    private void CreateShader()
    {
        string vert = @"#version 330 core
            layout(location=0) in vec2 aPos;
            layout(location=1) in vec4 aColor;
            uniform vec2 uScreen;
            out vec4 vColor;
            void main() {
                vec2 ndc = (aPos / uScreen) * 2.0 - 1.0;
                ndc.y = -ndc.y;
                gl_Position = vec4(ndc, 0, 1);
                vColor = aColor;
            }";
        
        string frag = @"#version 330 core
            in vec4 vColor;
            out vec4 FragColor;
            void main() { FragColor = vColor; }";
        
        uint vs = _gl.CreateShader(ShaderType.VertexShader); _gl.ShaderSource(vs, vert); _gl.CompileShader(vs);
        uint fs = _gl.CreateShader(ShaderType.FragmentShader); _gl.ShaderSource(fs, frag); _gl.CompileShader(fs);
        _shader = _gl.CreateProgram(); _gl.AttachShader(_shader, vs); _gl.AttachShader(_shader, fs); _gl.LinkProgram(_shader);
        _gl.DeleteShader(vs); _gl.DeleteShader(fs);
    }
    
    public void Resize(int w, int h) { _screenWidth = w; _screenHeight = h; }
    
    public void Dispose()
    {
        if (!_initialized) return;
        _gl.DeleteProgram(_shader);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteBuffer(_vbo);
        _initialized = false;
    }
}

public struct DebugVertex
{
    public float X, Y;
    public float R, G, B, A;
    
    public DebugVertex(float x, float y, Vector4 color)
    {
        X = x; Y = y;
        R = color.X; G = color.Y; B = color.Z; A = color.W;
    }
}
