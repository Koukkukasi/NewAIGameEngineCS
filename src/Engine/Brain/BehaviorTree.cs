using System;
using System.Collections.Generic;

namespace Engine.AI.BehaviorTree;

/// <summary>
/// Node execution status for behavior tree traversal.
/// </summary>
public enum NodeStatus
{
    Running,    // Node is still executing (needs more ticks)
    Success,    // Node completed successfully
    Failure     // Node failed
}

/// <summary>
/// Base class for all behavior tree nodes.
/// </summary>
public abstract class BTNode
{
    public string Name { get; set; } = "";
    public BTNode? Parent { get; internal set; }
    
    /// <summary>
    /// Execute this node. Called every frame while the behavior tree is active.
    /// </summary>
    public abstract NodeStatus Tick(BTContext context);
    
    /// <summary>
    /// Called when node starts execution.
    /// </summary>
    public virtual void OnEnter(BTContext context) { }
    
    /// <summary>
    /// Called when node finishes execution (success or failure).
    /// </summary>
    public virtual void OnExit(BTContext context) { }
}

/// <summary>
/// Shared context passed to all nodes during execution.
/// Contains entity references, world state, and blackboard data.
/// </summary>
public class BTContext
{
    public Arch.Core.Entity Entity { get; set; }
    public Arch.Core.World World { get; set; } = null!;
    public Blackboard Blackboard { get; } = new();
    public float DeltaTime { get; set; }
    
    // Quick access to common components
    public System.Numerics.Vector3 Position { get; set; }
    public System.Numerics.Vector3 TargetPosition { get; set; }
    public float Health { get; set; }
    public float Ammo { get; set; }
}

/// <summary>
/// Key-value store for behavior tree state. Nodes can read/write data here.
/// </summary>
public class Blackboard
{
    private readonly Dictionary<string, object> _data = new();
    
    public void Set<T>(string key, T value) where T : notnull => _data[key] = value;
    public T? Get<T>(string key) => _data.TryGetValue(key, out var val) ? (T)val : default;
    public bool Has(string key) => _data.ContainsKey(key);
    public void Clear() => _data.Clear();
}

// ============== COMPOSITE NODES ==============

/// <summary>
/// Sequence: Execute children in order until one FAILS or all SUCCEED.
/// Like an AND gate - all must pass.
/// </summary>
public class SequenceNode : BTNode
{
    private readonly List<BTNode> _children = new();
    private int _currentIndex;
    
    public SequenceNode(params BTNode[] children)
    {
        foreach (var c in children) AddChild(c);
    }
    
    public void AddChild(BTNode child)
    {
        child.Parent = this;
        _children.Add(child);
    }
    
    public override void OnEnter(BTContext context) => _currentIndex = 0;
    
    public override NodeStatus Tick(BTContext context)
    {
        while (_currentIndex < _children.Count)
        {
            var status = _children[_currentIndex].Tick(context);
            
            if (status == NodeStatus.Running)
                return NodeStatus.Running;
            
            if (status == NodeStatus.Failure)
                return NodeStatus.Failure; // One failed, sequence fails
            
            _currentIndex++; // Move to next child
        }
        
        return NodeStatus.Success; // All children succeeded
    }
}

/// <summary>
/// Selector: Execute children in order until one SUCCEEDS.
/// Like an OR gate - any can pass.
/// </summary>
public class SelectorNode : BTNode
{
    private readonly List<BTNode> _children = new();
    private int _currentIndex;
    
    public SelectorNode(params BTNode[] children)
    {
        foreach (var c in children) AddChild(c);
    }
    
    public void AddChild(BTNode child)
    {
        child.Parent = this;
        _children.Add(child);
    }
    
    public override void OnEnter(BTContext context) => _currentIndex = 0;
    
    public override NodeStatus Tick(BTContext context)
    {
        while (_currentIndex < _children.Count)
        {
            var status = _children[_currentIndex].Tick(context);
            
            if (status == NodeStatus.Running)
                return NodeStatus.Running;
            
            if (status == NodeStatus.Success)
                return NodeStatus.Success; // One succeeded, selector succeeds
            
            _currentIndex++; // Try next child
        }
        
        return NodeStatus.Failure; // All children failed
    }
}

/// <summary>
/// Parallel: Execute all children simultaneously.
/// Configurable success/failure policies.
/// </summary>
public class ParallelNode : BTNode
{
    public enum Policy { RequireOne, RequireAll }
    
    private readonly List<BTNode> _children = new();
    public Policy SuccessPolicy { get; set; } = Policy.RequireAll;
    public Policy FailurePolicy { get; set; } = Policy.RequireOne;
    
    public ParallelNode(params BTNode[] children)
    {
        foreach (var c in children) AddChild(c);
    }
    
    public void AddChild(BTNode child)
    {
        child.Parent = this;
        _children.Add(child);
    }
    
    public override NodeStatus Tick(BTContext context)
    {
        int successCount = 0, failureCount = 0;
        
        foreach (var child in _children)
        {
            var status = child.Tick(context);
            if (status == NodeStatus.Success) successCount++;
            else if (status == NodeStatus.Failure) failureCount++;
        }
        
        // Check failure first
        if (FailurePolicy == Policy.RequireOne && failureCount > 0)
            return NodeStatus.Failure;
        if (FailurePolicy == Policy.RequireAll && failureCount == _children.Count)
            return NodeStatus.Failure;
        
        // Check success
        if (SuccessPolicy == Policy.RequireOne && successCount > 0)
            return NodeStatus.Success;
        if (SuccessPolicy == Policy.RequireAll && successCount == _children.Count)
            return NodeStatus.Success;
        
        return NodeStatus.Running;
    }
}

// ============== DECORATOR NODES ==============

/// <summary>
/// Inverter: Inverts the result of its child (Success ↔ Failure).
/// </summary>
public class InverterNode : BTNode
{
    private readonly BTNode _child;
    
    public InverterNode(BTNode child)
    {
        _child = child;
        _child.Parent = this;
    }
    
    public override NodeStatus Tick(BTContext context)
    {
        var status = _child.Tick(context);
        return status switch
        {
            NodeStatus.Success => NodeStatus.Failure,
            NodeStatus.Failure => NodeStatus.Success,
            _ => status
        };
    }
}

/// <summary>
/// Repeater: Repeats child N times or until failure.
/// </summary>
public class RepeaterNode : BTNode
{
    private readonly BTNode _child;
    private readonly int _repeatCount; // -1 = infinite
    private int _currentCount;
    
    public RepeaterNode(BTNode child, int repeatCount = -1)
    {
        _child = child;
        _child.Parent = this;
        _repeatCount = repeatCount;
    }
    
    public override void OnEnter(BTContext context) => _currentCount = 0;
    
    public override NodeStatus Tick(BTContext context)
    {
        var status = _child.Tick(context);
        
        if (status == NodeStatus.Running)
            return NodeStatus.Running;
        
        if (status == NodeStatus.Failure)
            return NodeStatus.Failure; // Stop on failure
        
        _currentCount++;
        if (_repeatCount > 0 && _currentCount >= _repeatCount)
            return NodeStatus.Success; // Completed all repetitions
        
        return NodeStatus.Running; // Keep repeating
    }
}

/// <summary>
/// SuccessRepeater: Always succeeds, runs child forever.
/// </summary>
public class SuccessRepeaterNode : BTNode
{
    private readonly BTNode _child;
    
    public SuccessRepeaterNode(BTNode child)
    {
        _child = child;
        _child.Parent = this;
    }
    
    public override NodeStatus Tick(BTContext context)
    {
        _child.Tick(context);
        return NodeStatus.Running; // Never terminates
    }
}

// ============== LEAF/ACTION NODES ==============

/// <summary>
/// Condition: Returns Success if condition is true, else Failure.
/// </summary>
public class ConditionNode : BTNode
{
    private readonly Func<BTContext, bool> _condition;
    
    public ConditionNode(Func<BTContext, bool> condition, string name = "Condition")
    {
        _condition = condition;
        Name = name;
    }
    
    public override NodeStatus Tick(BTContext context)
    {
        return _condition(context) ? NodeStatus.Success : NodeStatus.Failure;
    }
}

/// <summary>
/// Action: Executes a function and returns its status.
/// </summary>
public class ActionNode : BTNode
{
    private readonly Func<BTContext, NodeStatus> _action;
    
    public ActionNode(Func<BTContext, NodeStatus> action, string name = "Action")
    {
        _action = action;
        Name = name;
    }
    
    public override NodeStatus Tick(BTContext context) => _action(context);
}

/// <summary>
/// Wait: Waits for specified duration, then succeeds.
/// </summary>
public class WaitNode : BTNode
{
    private readonly float _duration;
    private float _elapsed;
    
    public WaitNode(float seconds)
    {
        _duration = seconds;
        Name = $"Wait({seconds}s)";
    }
    
    public override void OnEnter(BTContext context) => _elapsed = 0;
    
    public override NodeStatus Tick(BTContext context)
    {
        _elapsed += context.DeltaTime;
        return _elapsed >= _duration ? NodeStatus.Success : NodeStatus.Running;
    }
}

/// <summary>
/// Log: Prints a message and succeeds. Useful for debugging.
/// </summary>
public class LogNode : BTNode
{
    private readonly string _message;
    
    public LogNode(string message)
    {
        _message = message;
        Name = $"Log({message})";
    }
    
    public override NodeStatus Tick(BTContext context)
    {
        Console.WriteLine($"[BT] {_message}");
        return NodeStatus.Success;
    }
}

// ============== BEHAVIOR TREE ROOT ==============

/// <summary>
/// The main behavior tree executor. Owns the root node and context.
/// </summary>
public class BTExecutor
{
    public BTNode Root { get; }
    public BTContext Context { get; } = new();
    
    public BTExecutor(BTNode root)
    {
        Root = root;
    }
    
    /// <summary>
    /// Tick the entire tree. Call this every frame.
    /// </summary>
    public NodeStatus Tick(float deltaTime)
    {
        Context.DeltaTime = deltaTime;
        return Root.Tick(Context);
    }
}
