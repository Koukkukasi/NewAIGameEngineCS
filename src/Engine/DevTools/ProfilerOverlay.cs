// ═══════════════════════════════════════════════════════════════
// Profiler Overlay — Phase 53
// Performance profiling and visualization (F4 toggle)
// ═══════════════════════════════════════════════════════════════

using System.Diagnostics;
using System.Numerics;

namespace Engine.DevTools;

// ─────────────────────────────────────────────────
// Profiler Section Timing
// ─────────────────────────────────────────────────

public class ProfilerSection
{
    public string Name { get; }
    public float LastMs { get; set; }
    public float AvgMs { get; set; }
    public float MaxMs { get; set; }
    public Vector4 Color { get; set; }
    private readonly float[] _history;
    private int _historyIndex = 0;
    private readonly Stopwatch _stopwatch = new();

    public ProfilerSection(string name, Vector4 color, int historySize = 120)
    {
        Name = name;
        Color = color;
        _history = new float[historySize];
    }

    public void Begin() => _stopwatch.Restart();

    public void End()
    {
        _stopwatch.Stop();
        LastMs = (float)_stopwatch.Elapsed.TotalMilliseconds;
        _history[_historyIndex] = LastMs;
        _historyIndex = (_historyIndex + 1) % _history.Length;

        AvgMs = _history.Where(v => v > 0).DefaultIfEmpty(0).Average();
        MaxMs = _history.Max();
    }

    public float[] GetHistory() => _history;
    public int HistoryIndex => _historyIndex;
}

// ─────────────────────────────────────────────────
// Frame Statistics
// ─────────────────────────────────────────────────

public class FrameStats
{
    public float DeltaTime { get; set; }
    public float FPS { get; set; }
    public int DrawCalls { get; set; }
    public int Triangles { get; set; }
    public int Batches { get; set; }
    public int EntityCount { get; set; }
    public int ActiveQueries { get; set; }
    public int PhysicsBodies { get; set; }
    public int ContactCount { get; set; }
    public long ManagedMemoryMB { get; set; }
    public int GC0Collections { get; set; }
    public int GC1Collections { get; set; }
    public int GC2Collections { get; set; }

    public void Update(float dt)
    {
        DeltaTime = dt;
        FPS = dt > 0 ? 1f / dt : 0;
        ManagedMemoryMB = GC.GetTotalMemory(false) / (1024 * 1024);
        GC0Collections = GC.CollectionCount(0);
        GC1Collections = GC.CollectionCount(1);
        GC2Collections = GC.CollectionCount(2);
    }
}

// ─────────────────────────────────────────────────
// Profiler Overlay
// ─────────────────────────────────────────────────

public class ProfilerOverlay
{
    private bool _visible = false;
    private readonly FrameStats _stats = new();
    private readonly Dictionary<string, ProfilerSection> _sections = new();
    private readonly float[] _fpsHistory = new float[120];
    private int _fpsHistoryIndex = 0;
    private float _fpsMin = float.MaxValue, _fpsMax = 0, _fpsAvg = 0;

    // Graph dimensions
    private const float GraphX = 10;
    private const float GraphY = 40;
    private const float GraphW = 300;
    private const float GraphH = 80;

    public static ProfilerOverlay Instance { get; } = new();

    public bool Visible
    {
        get => _visible;
        set => _visible = value;
    }

    public FrameStats Stats => _stats;

    public ProfilerOverlay()
    {
        // Register default sections
        RegisterSection("Update", new Vector4(0.3f, 0.8f, 0.3f, 1f));
        RegisterSection("Physics", new Vector4(0.8f, 0.4f, 0.2f, 1f));
        RegisterSection("Render", new Vector4(0.3f, 0.5f, 0.9f, 1f));
        RegisterSection("AI", new Vector4(0.9f, 0.8f, 0.2f, 1f));
        RegisterSection("UI", new Vector4(0.8f, 0.3f, 0.8f, 1f));
    }

    // ─── Section Management ───

    public void RegisterSection(string name, Vector4 color)
    {
        _sections[name] = new ProfilerSection(name, color);
    }

    public ProfilerSection BeginSection(string name)
    {
        if (_sections.TryGetValue(name, out var section))
        {
            section.Begin();
            return section;
        }
        // Auto-register
        RegisterSection(name, new Vector4(0.5f, 0.5f, 0.5f, 1f));
        _sections[name].Begin();
        return _sections[name];
    }

    public void EndSection(string name)
    {
        if (_sections.TryGetValue(name, out var section))
            section.End();
    }

    // ─── Update ───

    public void Update(float dt)
    {
        _stats.Update(dt);

        // FPS history
        _fpsHistory[_fpsHistoryIndex] = _stats.FPS;
        _fpsHistoryIndex = (_fpsHistoryIndex + 1) % _fpsHistory.Length;

        var validFps = _fpsHistory.Where(f => f > 0).ToArray();
        if (validFps.Length > 0)
        {
            _fpsMin = validFps.Min();
            _fpsMax = validFps.Max();
            _fpsAvg = validFps.Average();
        }

        // Toggle with F4
        // (Input check happens externally, caller should set _visible)
    }

    /// <summary>Toggle visibility (call when F4 is pressed).</summary>
    public void Toggle() => _visible = !_visible;

    // ─── Rendering ───

    /// <summary>Render the profiler overlay. Call with draw callbacks.</summary>
    public void Render(
        Action<Vector2, Vector2, Vector4> drawRect,
        Action<string, Vector2, float, Vector4> drawText,
        float screenWidth, float screenHeight)
    {
        if (!_visible) return;

        float x = 10, y = 10;
        float panelW = 320;
        float lineH = 16;
        float fontSize = 12f;
        var bg = new Vector4(0, 0, 0, 0.8f);
        var white = new Vector4(1, 1, 1, 1);
        var green = new Vector4(0.3f, 1f, 0.3f, 1);
        var yellow = new Vector4(1f, 1f, 0.3f, 1);
        var red = new Vector4(1f, 0.3f, 0.3f, 1);

        // Background panel
        float panelH = 200 + _sections.Count * lineH + GraphH;
        drawRect(new Vector2(x, y), new Vector2(panelW, panelH), bg);

        y += 8;

        // ─── FPS Header ───
        var fpsColor = _stats.FPS > 55 ? green : (_stats.FPS > 30 ? yellow : red);
        drawText($"FPS: {_stats.FPS:F1}  (min:{_fpsMin:F0} avg:{_fpsAvg:F0} max:{_fpsMax:F0})", new Vector2(x + 8, y), fontSize, fpsColor);
        y += lineH;
        drawText($"Frame: {_stats.DeltaTime * 1000:F2}ms", new Vector2(x + 8, y), fontSize, white);
        y += lineH + 4;

        // ─── FPS Graph ───
        drawRect(new Vector2(x + 8, y), new Vector2(panelW - 16, GraphH), new Vector4(0.1f, 0.1f, 0.1f, 0.9f));

        // Target lines
        float targetY60 = y + GraphH - (60f / 144f) * GraphH;
        float targetY30 = y + GraphH - (30f / 144f) * GraphH;
        drawRect(new Vector2(x + 8, targetY60), new Vector2(panelW - 16, 1), new Vector4(0, 1, 0, 0.3f));
        drawRect(new Vector2(x + 8, targetY30), new Vector2(panelW - 16, 1), new Vector4(1, 0, 0, 0.3f));

        // FPS bars
        float barWidth = (panelW - 16) / 120f;
        for (int i = 0; i < 120; i++)
        {
            int idx = (_fpsHistoryIndex + i) % 120;
            float fps = _fpsHistory[idx];
            if (fps <= 0) continue;

            float barH = Math.Min(fps / 144f, 1f) * GraphH;
            var barColor = fps > 55 ? green : (fps > 30 ? yellow : red);
            barColor.W = 0.7f;
            drawRect(
                new Vector2(x + 8 + i * barWidth, y + GraphH - barH),
                new Vector2(barWidth, barH),
                barColor);
        }
        y += GraphH + 8;

        // ─── Render Stats ───
        drawText($"Draw Calls: {_stats.DrawCalls}  Tris: {_stats.Triangles:N0}  Batches: {_stats.Batches}", new Vector2(x + 8, y), fontSize, white);
        y += lineH;

        // ─── ECS Stats ───
        drawText($"Entities: {_stats.EntityCount}  Queries: {_stats.ActiveQueries}", new Vector2(x + 8, y), fontSize, white);
        y += lineH;

        // ─── Physics Stats ───
        drawText($"Physics Bodies: {_stats.PhysicsBodies}  Contacts: {_stats.ContactCount}", new Vector2(x + 8, y), fontSize, white);
        y += lineH;

        // ─── Memory ───
        drawText($"Memory: {_stats.ManagedMemoryMB}MB  GC: {_stats.GC0Collections}/{_stats.GC1Collections}/{_stats.GC2Collections}", new Vector2(x + 8, y), fontSize, white);
        y += lineH + 4;

        // ─── System Breakdown ───
        drawText("System Breakdown:", new Vector2(x + 8, y), fontSize, new Vector4(0.7f, 0.7f, 0.7f, 1));
        y += lineH;

        float maxBar = 200;
        foreach (var section in _sections.Values.OrderByDescending(s => s.LastMs))
        {
            float barW = Math.Min(section.LastMs / 16.67f, 1f) * maxBar; // 16.67ms = 60fps budget
            drawRect(new Vector2(x + 8, y + 2), new Vector2(barW, lineH - 4), section.Color * new Vector4(1, 1, 1, 0.6f));
            drawText($"{section.Name}: {section.LastMs:F2}ms (avg:{section.AvgMs:F2}ms)", new Vector2(x + 12, y), fontSize, white);
            y += lineH;
        }
    }
}
