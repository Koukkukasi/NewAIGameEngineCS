using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;

namespace Engine.DevTools;

/// <summary>
/// AI Visualization system for debugging AI behavior at runtime.
/// Renders paths, targets, decision states, and behavior trees.
/// </summary>
public class AIVisualization
{
    // Singleton
    private static AIVisualization? _instance;
    public static AIVisualization Instance => _instance ??= new AIVisualization();
    
    // State
    public bool IsEnabled { get; set; } = false;
    public World? World { get; set; }
    
    // Visualization options
    public bool ShowPaths { get; set; } = true;
    public bool ShowTargetLines { get; set; } = true;
    public bool ShowThreatRadius { get; set; } = true;
    public bool ShowBehaviorState { get; set; } = true;
    public bool ShowVisionCones { get; set; } = false;
    public bool ShowDecisionHistory { get; set; } = false;
    
    // Colors
    public Vector4 PathColor { get; set; } = new(0, 1, 0, 0.8f);        // Green
    public Vector4 TargetLineColor { get; set; } = new(1, 0, 0, 0.8f);   // Red
    public Vector4 ThreatColor { get; set; } = new(1, 0.5f, 0, 0.3f);    // Orange
    public Vector4 VisionColor { get; set; } = new(0, 0.5f, 1, 0.2f);    // Blue
    
    // Cached debug data
    private readonly List<PathVisualization> _paths = new();
    private readonly List<TargetLineVisualization> _targetLines = new();
    private readonly List<StateLabel> _stateLabels = new();
    private readonly List<Circle> _threatCircles = new();
    
    // Decision history for replay
    private readonly Dictionary<int, List<DecisionRecord>> _decisionHistory = new();
    private const int MAX_HISTORY = 100;
    
    /// <summary>
    /// Toggle visualization (bind to hotkey, e.g. F11).
    /// </summary>
    public void Toggle() => IsEnabled = !IsEnabled;
    
    /// <summary>
    /// Clear all visualization data (call at start of frame).
    /// </summary>
    public void BeginFrame()
    {
        _paths.Clear();
        _targetLines.Clear();
        _stateLabels.Clear();
        _threatCircles.Clear();
    }
    
    /// <summary>
    /// Record path for visualization.
    /// </summary>
    public void AddPath(int entityId, List<Vector3> nodes, Vector4? color = null)
    {
        if (!ShowPaths) return;
        _paths.Add(new PathVisualization
        {
            EntityId = entityId,
            Nodes = new List<Vector3>(nodes),
            Color = color ?? PathColor
        });
    }
    
    /// <summary>
    /// Record target line for visualization.
    /// </summary>
    public void AddTargetLine(Vector3 origin, Vector3 target, Vector4? color = null)
    {
        if (!ShowTargetLines) return;
        _targetLines.Add(new TargetLineVisualization
        {
            Origin = origin,
            Target = target,
            Color = color ?? TargetLineColor
        });
    }
    
    /// <summary>
    /// Record behavior state label.
    /// </summary>
    public void AddStateLabel(Vector3 position, string state, string? subState = null, Vector4? color = null)
    {
        if (!ShowBehaviorState) return;
        _stateLabels.Add(new StateLabel
        {
            Position = position,
            State = state,
            SubState = subState ?? "",
            Color = color ?? new Vector4(1, 1, 1, 1)
        });
    }
    
    /// <summary>
    /// Record threat/detection radius.
    /// </summary>
    public void AddThreatRadius(Vector3 center, float radius, Vector4? color = null)
    {
        if (!ShowThreatRadius) return;
        _threatCircles.Add(new Circle
        {
            Center = center,
            Radius = radius,
            Color = color ?? ThreatColor
        });
    }
    
    /// <summary>
    /// Record a decision for history replay.
    /// </summary>
    public void RecordDecision(int entityId, string decisionType, string choice, float score)
    {
        if (!ShowDecisionHistory) return;
        
        if (!_decisionHistory.TryGetValue(entityId, out var history))
        {
            history = new List<DecisionRecord>();
            _decisionHistory[entityId] = history;
        }
        
        history.Add(new DecisionRecord
        {
            Timestamp = DateTime.Now,
            DecisionType = decisionType,
            Choice = choice,
            Score = score
        });
        
        // Trim old entries
        while (history.Count > MAX_HISTORY)
            history.RemoveAt(0);
    }
    
    // Getters for rendering
    public IReadOnlyList<PathVisualization> GetPaths() => _paths;
    public IReadOnlyList<TargetLineVisualization> GetTargetLines() => _targetLines;
    public IReadOnlyList<StateLabel> GetStateLabels() => _stateLabels;
    public IReadOnlyList<Circle> GetThreatCircles() => _threatCircles;
    public IReadOnlyDictionary<int, List<DecisionRecord>> GetDecisionHistory() => _decisionHistory;
    
    /// <summary>
    /// Generate debug line primitives for rendering.
    /// </summary>
    public List<DebugLine> GetDebugLines()
    {
        var lines = new List<DebugLine>();
        
        // Path lines
        foreach (var path in _paths)
        {
            for (int i = 0; i < path.Nodes.Count - 1; i++)
            {
                lines.Add(new DebugLine
                {
                    Start = path.Nodes[i],
                    End = path.Nodes[i + 1],
                    Color = path.Color
                });
            }
        }
        
        // Target lines
        foreach (var target in _targetLines)
        {
            lines.Add(new DebugLine
            {
                Start = target.Origin,
                End = target.Target,
                Color = target.Color
            });
        }
        
        // Threat circles (approximated as octagon)
        foreach (var circle in _threatCircles)
        {
            int segments = 16;
            for (int i = 0; i < segments; i++)
            {
                float angle1 = (float)(i * 2 * Math.PI / segments);
                float angle2 = (float)((i + 1) * 2 * Math.PI / segments);
                
                lines.Add(new DebugLine
                {
                    Start = circle.Center + new Vector3(MathF.Cos(angle1), 0, MathF.Sin(angle1)) * circle.Radius,
                    End = circle.Center + new Vector3(MathF.Cos(angle2), 0, MathF.Sin(angle2)) * circle.Radius,
                    Color = circle.Color
                });
            }
        }
        
        return lines;
    }
    
    /// <summary>
    /// Get text summary for console/overlay.
    /// </summary>
    public string GetSummaryText()
    {
        return $"AI Viz: {_paths.Count} paths, {_targetLines.Count} targets, {_stateLabels.Count} states";
    }
}

// Data structures for visualization
public struct PathVisualization
{
    public int EntityId;
    public List<Vector3> Nodes;
    public Vector4 Color;
}

public struct TargetLineVisualization
{
    public Vector3 Origin;
    public Vector3 Target;
    public Vector4 Color;
}

public struct StateLabel
{
    public Vector3 Position;
    public string State;
    public string SubState;
    public Vector4 Color;
}

public struct Circle
{
    public Vector3 Center;
    public float Radius;
    public Vector4 Color;
}

public struct DebugLine
{
    public Vector3 Start;
    public Vector3 End;
    public Vector4 Color;
}

public class DecisionRecord
{
    public DateTime Timestamp { get; set; }
    public string DecisionType { get; set; } = "";
    public string Choice { get; set; } = "";
    public float Score { get; set; }
}
