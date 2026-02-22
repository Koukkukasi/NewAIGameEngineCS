using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.AI.GOAP;

/// <summary>
/// GOAP - Goal-Oriented Action Planning
/// An AI decision-making system that plans sequences of actions
/// to achieve goals based on world state preconditions and effects.
/// </summary>

/// <summary>
/// Represents the current state of the world as a set of key-value pairs.
/// </summary>
public class WorldState : Dictionary<string, object>
{
    public WorldState Clone()
    {
        var clone = new WorldState();
        foreach (var kvp in this)
            clone[kvp.Key] = kvp.Value;
        return clone;
    }
    
    public bool Matches(WorldState conditions)
    {
        foreach (var condition in conditions)
        {
            if (!TryGetValue(condition.Key, out var value))
                return false;
            if (!Equals(value, condition.Value))
                return false;
        }
        return true;
    }
    
    public void Apply(WorldState effects)
    {
        foreach (var effect in effects)
            this[effect.Key] = effect.Value;
    }
    
    public int Difference(WorldState goal)
    {
        int diff = 0;
        foreach (var g in goal)
        {
            if (!TryGetValue(g.Key, out var value) || !Equals(value, g.Value))
                diff++;
        }
        return diff;
    }
}

/// <summary>
/// An action the AI can take to change the world state.
/// </summary>
public class GOAPAction
{
    public string Name { get; }
    public float Cost { get; set; } = 1.0f;
    
    /// <summary>
    /// Conditions that must be true for this action to be valid.
    /// </summary>
    public WorldState Preconditions { get; } = new();
    
    /// <summary>
    /// Changes applied to the world when this action is executed.
    /// </summary>
    public WorldState Effects { get; } = new();
    
    /// <summary>
    /// Optional: Target position for movement-based actions.
    /// </summary>
    public Vector3? TargetPosition { get; set; }
    
    /// <summary>
    /// Optional: Custom validation function.
    /// </summary>
    public Func<WorldState, bool>? CustomValidator { get; set; }
    
    public GOAPAction(string name, float cost = 1.0f)
    {
        Name = name;
        Cost = cost;
    }
    
    public bool IsValid(WorldState state)
    {
        if (!state.Matches(Preconditions))
            return false;
        return CustomValidator?.Invoke(state) ?? true;
    }
    
    public WorldState ApplyEffects(WorldState state)
    {
        var newState = state.Clone();
        newState.Apply(Effects);
        return newState;
    }
}

/// <summary>
/// A goal the AI is trying to achieve.
/// </summary>
public class GOAPGoal
{
    public string Name { get; }
    public float Priority { get; set; } = 1.0f;
    
    /// <summary>
    /// The desired world state for this goal.
    /// </summary>
    public WorldState DesiredState { get; } = new();
    
    /// <summary>
    /// Optional: Condition to check if goal is relevant.
    /// </summary>
    public Func<WorldState, bool>? RelevanceCheck { get; set; }
    
    public GOAPGoal(string name, float priority = 1.0f)
    {
        Name = name;
        Priority = priority;
    }
    
    public bool IsRelevant(WorldState currentState)
    {
        return RelevanceCheck?.Invoke(currentState) ?? true;
    }
    
    public bool IsSatisfied(WorldState currentState)
    {
        return currentState.Matches(DesiredState);
    }
}

/// <summary>
/// A* planner that finds optimal action sequences.
/// </summary>
public class GOAPPlanner
{
    private readonly List<GOAPAction> _availableActions = new();
    private int _maxIterations = 1000;
    
    public void AddAction(GOAPAction action) => _availableActions.Add(action);
    public void RemoveAction(GOAPAction action) => _availableActions.Remove(action);
    public void ClearActions() => _availableActions.Clear();
    
    /// <summary>
    /// Plan a sequence of actions to achieve the goal from the current state.
    /// </summary>
    public List<GOAPAction>? Plan(WorldState startState, GOAPGoal goal)
    {
        if (goal.IsSatisfied(startState))
            return new List<GOAPAction>(); // Already satisfied
        
        var openSet = new PriorityQueue<PlanNode, float>();
        var closedSet = new HashSet<string>();
        
        var startNode = new PlanNode
        {
            State = startState.Clone(),
            Actions = new List<GOAPAction>(),
            Cost = 0,
            Heuristic = startState.Difference(goal.DesiredState)
        };
        
        openSet.Enqueue(startNode, startNode.TotalCost);
        
        int iterations = 0;
        while (openSet.Count > 0 && iterations++ < _maxIterations)
        {
            var current = openSet.Dequeue();
            
            // Goal reached!
            if (goal.IsSatisfied(current.State))
            {
                Console.WriteLine($"[GOAP] Found plan for '{goal.Name}' with {current.Actions.Count} actions (cost: {current.Cost:F1})");
                return current.Actions;
            }
            
            // Create state hash for closed set
            string stateHash = GetStateHash(current.State);
            if (closedSet.Contains(stateHash))
                continue;
            closedSet.Add(stateHash);
            
            // Try all valid actions
            foreach (var action in _availableActions)
            {
                if (!action.IsValid(current.State))
                    continue;
                
                var newState = action.ApplyEffects(current.State);
                var newActions = new List<GOAPAction>(current.Actions) { action };
                
                var newNode = new PlanNode
                {
                    State = newState,
                    Actions = newActions,
                    Cost = current.Cost + action.Cost,
                    Heuristic = newState.Difference(goal.DesiredState)
                };
                
                openSet.Enqueue(newNode, newNode.TotalCost);
            }
        }
        
        Console.WriteLine($"[GOAP] No plan found for '{goal.Name}' after {iterations} iterations");
        return null; // No plan found
    }
    
    private string GetStateHash(WorldState state)
    {
        var sorted = new SortedDictionary<string, object>(state);
        return string.Join(",", sorted.Select(kvp => $"{kvp.Key}={kvp.Value}"));
    }
    
    private class PlanNode
    {
        public WorldState State { get; set; } = new();
        public List<GOAPAction> Actions { get; set; } = new();
        public float Cost { get; set; }
        public float Heuristic { get; set; }
        public float TotalCost => Cost + Heuristic;
    }
}

/// <summary>
/// GOAP Agent that maintains state and executes plans.
/// </summary>
public class GOAPAgent
{
    public WorldState CurrentState { get; } = new();
    public List<GOAPGoal> Goals { get; } = new();
    public GOAPPlanner Planner { get; } = new();
    
    private Queue<GOAPAction>? _currentPlan;
    private GOAPAction? _currentAction;
    
    public GOAPGoal? CurrentGoal { get; private set; }
    public GOAPAction? CurrentAction => _currentAction;
    public bool HasPlan => _currentPlan?.Count > 0 || _currentAction != null;
    
    /// <summary>
    /// Update the agent - replan if needed, execute current action.
    /// </summary>
    public void Update()
    {
        // Select best goal
        var relevantGoals = Goals
            .Where(g => g.IsRelevant(CurrentState) && !g.IsSatisfied(CurrentState))
            .OrderByDescending(g => g.Priority)
            .ToList();
        
        var bestGoal = relevantGoals.FirstOrDefault();
        
        // Replan if goal changed or no plan
        if (bestGoal != CurrentGoal || (!HasPlan && bestGoal != null))
        {
            CurrentGoal = bestGoal;
            if (CurrentGoal != null)
            {
                var plan = Planner.Plan(CurrentState, CurrentGoal);
                _currentPlan = plan != null ? new Queue<GOAPAction>(plan) : null;
                _currentAction = null;
            }
        }
        
        // Execute plan
        if (_currentAction == null && _currentPlan?.Count > 0)
        {
            _currentAction = _currentPlan.Dequeue();
        }
    }
    
    /// <summary>
    /// Called when the current action completes.
    /// </summary>
    public void ActionCompleted(bool success)
    {
        if (success && _currentAction != null)
        {
            // Apply effects to current state
            CurrentState.Apply(_currentAction.Effects);
        }
        else
        {
            // Action failed, invalidate plan
            _currentPlan?.Clear();
        }
        
        _currentAction = null;
    }
}

/// <summary>
/// Pre-built GOAP actions for the game.
/// </summary>
public static class GameGOAPActions
{
    public static GOAPAction MoveToEnemy() => new("MoveToEnemy", 1.0f)
    {
        Preconditions = { ["HasTarget"] = true },
        Effects = { ["InRangeOfTarget"] = true }
    };
    
    public static GOAPAction AttackEnemy() => new("AttackEnemy", 0.5f)
    {
        Preconditions = { ["InRangeOfTarget"] = true, ["HasAmmo"] = true },
        Effects = { ["EnemyDead"] = true }
    };
    
    public static GOAPAction FindHealthPack() => new("FindHealthPack", 2.0f)
    {
        Preconditions = { ["LowHealth"] = true },
        Effects = { ["AtHealthPack"] = true }
    };
    
    public static GOAPAction UseHealthPack() => new("UseHealthPack", 0.5f)
    {
        Preconditions = { ["AtHealthPack"] = true },
        Effects = { ["LowHealth"] = false, ["FullHealth"] = true }
    };
    
    public static GOAPAction Reload() => new("Reload", 1.5f)
    {
        Preconditions = { ["HasAmmo"] = false, ["HasReserveAmmo"] = true },
        Effects = { ["HasAmmo"] = true }
    };
    
    public static GOAPAction MoveToAmmoPack() => new("MoveToAmmoPack", 2.0f)
    {
        Preconditions = { },
        Effects = { ["AtAmmoPack"] = true }
    };
    
    public static GOAPAction PickUpAmmo() => new("PickUpAmmo", 0.5f)
    {
        Preconditions = { ["AtAmmoPack"] = true },
        Effects = { ["HasReserveAmmo"] = true, ["HasAmmo"] = true }
    };
    
    public static GOAPAction MoveToCrystal() => new("MoveToCrystal", 1.5f)
    {
        Preconditions = { },
        Effects = { ["InRangeOfCrystal"] = true }
    };
    
    public static GOAPAction AttackCrystal() => new("AttackCrystal", 0.5f)
    {
        Preconditions = { ["InRangeOfCrystal"] = true, ["HasAmmo"] = true },
        Effects = { ["CrystalDestroyed"] = true }
    };
    
    public static GOAPAction TakeCover() => new("TakeCover", 1.0f)
    {
        Preconditions = { ["UnderFire"] = true },
        Effects = { ["InCover"] = true, ["UnderFire"] = false }
    };
    
    /// <summary>
    /// Create a combat-focused agent.
    /// </summary>
    public static GOAPAgent CreateCombatAgent()
    {
        var agent = new GOAPAgent();
        
        // Add actions
        agent.Planner.AddAction(MoveToEnemy());
        agent.Planner.AddAction(AttackEnemy());
        agent.Planner.AddAction(FindHealthPack());
        agent.Planner.AddAction(UseHealthPack());
        agent.Planner.AddAction(Reload());
        agent.Planner.AddAction(TakeCover());
        
        // Add goals
        agent.Goals.Add(new GOAPGoal("Survive", 10.0f)
        {
            DesiredState = { ["LowHealth"] = false },
            RelevanceCheck = state => state.TryGetValue("LowHealth", out var v) && (bool)v
        });
        
        agent.Goals.Add(new GOAPGoal("KillEnemy", 5.0f)
        {
            DesiredState = { ["EnemyDead"] = true },
            RelevanceCheck = state => state.TryGetValue("HasTarget", out var v) && (bool)v
        });
        
        return agent;
    }
    
    /// <summary>
    /// Create an objective-focused agent.
    /// </summary>
    public static GOAPAgent CreateObjectiveAgent()
    {
        var agent = new GOAPAgent();
        
        // Add actions
        agent.Planner.AddAction(MoveToCrystal());
        agent.Planner.AddAction(AttackCrystal());
        agent.Planner.AddAction(MoveToAmmoPack());
        agent.Planner.AddAction(PickUpAmmo());
        agent.Planner.AddAction(FindHealthPack());
        agent.Planner.AddAction(UseHealthPack());
        
        // Add goals
        agent.Goals.Add(new GOAPGoal("DestroyCrystal", 8.0f)
        {
            DesiredState = { ["CrystalDestroyed"] = true }
        });
        
        agent.Goals.Add(new GOAPGoal("GetAmmo", 3.0f)
        {
            DesiredState = { ["HasAmmo"] = true },
            RelevanceCheck = state => !state.TryGetValue("HasAmmo", out var v) || !(bool)v
        });
        
        return agent;
    }
}
