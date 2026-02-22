using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace Engine.Services;

/// <summary>
/// Debug overlay for runtime profiling and development tools.
/// Tracks frame times, memory, and custom metrics.
/// </summary>
public class DebugOverlay
{
    public static DebugOverlay Instance { get; } = new();
    
    // Frame timing
    private readonly Stopwatch _frameStopwatch = new();
    private readonly Queue<float> _frameTimes = new();
    private const int MaxFrameSamples = 120;
    
    // Custom metrics
    private readonly Dictionary<string, float> _metrics = new();
    private readonly Dictionary<string, Stopwatch> _timers = new();
    
    // Memory tracking
    private long _lastGcCount;
    private long _peakMemory;
    
    // Display state
    public bool IsVisible { get; set; } = true;
    public bool ShowExtended { get; set; } = false;
    
    // Stats
    public float CurrentFPS { get; private set; }
    public float AverageFPS { get; private set; }
    public float MinFPS { get; private set; }
    public float MaxFPS { get; private set; }
    public float FrameTimeMs { get; private set; }
    public long MemoryMB { get; private set; }
    public long GCCount { get; private set; }
    
    public void BeginFrame()
    {
        _frameStopwatch.Restart();
    }
    
    public void EndFrame()
    {
        _frameStopwatch.Stop();
        float frameMs = (float)_frameStopwatch.Elapsed.TotalMilliseconds;
        
        _frameTimes.Enqueue(frameMs);
        while (_frameTimes.Count > MaxFrameSamples)
            _frameTimes.Dequeue();
        
        FrameTimeMs = frameMs;
        CurrentFPS = frameMs > 0 ? 1000f / frameMs : 0;
        
        // Calculate averages
        float total = 0, min = float.MaxValue, max = 0;
        foreach (var t in _frameTimes)
        {
            total += t;
            if (t < min) min = t;
            if (t > max) max = t;
        }
        
        float avgMs = total / _frameTimes.Count;
        AverageFPS = avgMs > 0 ? 1000f / avgMs : 0;
        MinFPS = max > 0 ? 1000f / max : 0; // Min FPS = longest frame
        MaxFPS = min > 0 ? 1000f / min : 0; // Max FPS = shortest frame
        
        // Memory stats
        MemoryMB = GC.GetTotalMemory(false) / (1024 * 1024);
        if (MemoryMB > _peakMemory) _peakMemory = MemoryMB;
        
        long gcCount = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2);
        GCCount = gcCount - _lastGcCount;
        _lastGcCount = gcCount;
    }
    
    /// <summary>
    /// Start timing a named section.
    /// </summary>
    public void BeginSection(string name)
    {
        if (!_timers.TryGetValue(name, out var sw))
        {
            sw = new Stopwatch();
            _timers[name] = sw;
        }
        sw.Restart();
    }
    
    /// <summary>
    /// End timing a named section and record the metric.
    /// </summary>
    public void EndSection(string name)
    {
        if (_timers.TryGetValue(name, out var sw))
        {
            sw.Stop();
            _metrics[name] = (float)sw.Elapsed.TotalMilliseconds;
        }
    }
    
    /// <summary>
    /// Set a custom metric value.
    /// </summary>
    public void SetMetric(string name, float value) => _metrics[name] = value;
    
    /// <summary>
    /// Get a custom metric value.
    /// </summary>
    public float GetMetric(string name) => _metrics.GetValueOrDefault(name, 0);
    
    /// <summary>
    /// Get all section timings.
    /// </summary>
    public IReadOnlyDictionary<string, float> GetSectionTimings() => _metrics;
    
    /// <summary>
    /// Get formatted stats string for display.
    /// </summary>
    public string GetStatsString()
    {
        return $"FPS: {CurrentFPS:F0} (avg: {AverageFPS:F0}, min: {MinFPS:F0}, max: {MaxFPS:F0})\n" +
               $"Frame: {FrameTimeMs:F2}ms | Memory: {MemoryMB}MB (peak: {_peakMemory}MB)\n" +
               $"GC: {GCCount} collections this frame";
    }
    
    /// <summary>
    /// Get detailed breakdown of section timings.
    /// </summary>
    public string GetDetailedStats()
    {
        var lines = new List<string>();
        lines.Add("=== PROFILER ===");
        lines.Add(GetStatsString());
        lines.Add("");
        lines.Add("=== SECTION TIMINGS ===");
        
        foreach (var (name, time) in _metrics)
        {
            float pct = FrameTimeMs > 0 ? (time / FrameTimeMs) * 100f : 0;
            lines.Add($"  {name}: {time:F2}ms ({pct:F1}%)");
        }
        
        return string.Join("\n", lines);
    }
    
    /// <summary>
    /// Reset all stats.
    /// </summary>
    public void Reset()
    {
        _frameTimes.Clear();
        _metrics.Clear();
        _peakMemory = 0;
    }
    
    /// <summary>
    /// Print stats to console.
    /// </summary>
    public void PrintToConsole()
    {
        Console.WriteLine(ShowExtended ? GetDetailedStats() : GetStatsString());
    }
}

/// <summary>
/// Performance counters for ECS operations.
/// </summary>
public static class ECSProfiler
{
    private static int _entitiesCreated;
    private static int _entitiesDestroyed;
    private static int _queriesExecuted;
    
    public static void RecordEntityCreated() => _entitiesCreated++;
    public static void RecordEntityDestroyed() => _entitiesDestroyed++;
    public static void RecordQueryExecuted() => _queriesExecuted++;
    
    public static (int Created, int Destroyed, int Queries) GetFrame()
    {
        var result = (_entitiesCreated, _entitiesDestroyed, _queriesExecuted);
        _entitiesCreated = 0;
        _entitiesDestroyed = 0;
        _queriesExecuted = 0;
        return result;
    }
}
