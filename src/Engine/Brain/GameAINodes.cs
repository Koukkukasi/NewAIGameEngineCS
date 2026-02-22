using System;
using System.Numerics;
using Engine.AI.BehaviorTree;

namespace Engine.AI;

/// <summary>
/// Game-specific behavior tree nodes for AI combat and navigation.
/// </summary>
public static class GameAINodes
{
    // ============== COMBAT NODES ==============
    
    /// <summary>
    /// Check if entity has enough health to fight.
    /// </summary>
    public static ConditionNode HasHealth(float minPercent = 0.3f) => new(
        ctx => ctx.Health > minPercent * 100f,
        $"HasHealth({minPercent:P0})"
    );
    
    /// <summary>
    /// Check if entity has ammo.
    /// </summary>
    public static ConditionNode HasAmmo(float min = 1f) => new(
        ctx => ctx.Ammo >= min,
        $"HasAmmo({min})"
    );
    
    /// <summary>
    /// Check if target is in range.
    /// </summary>
    public static ConditionNode TargetInRange(float range) => new(
        ctx => Vector3.Distance(ctx.Position, ctx.TargetPosition) <= range,
        $"TargetInRange({range})"
    );
    
    /// <summary>
    /// Check if we have a valid target.
    /// </summary>
    public static ConditionNode HasTarget() => new(
        ctx => ctx.Blackboard.Has("CurrentTarget"),
        "HasTarget"
    );
    
    /// <summary>
    /// Attack current target.
    /// </summary>
    public static ActionNode AttackTarget() => new(ctx =>
    {
        // This will be integrated with the actual shooting system
        Console.WriteLine($"[BT] Attacking target at {ctx.TargetPosition}");
        ctx.Blackboard.Set("LastAttackTime", DateTime.Now);
        return NodeStatus.Success;
    }, "AttackTarget");
    
    /// <summary>
    /// Move towards target position.
    /// </summary>
    public static ActionNode MoveToTarget() => new(ctx =>
    {
        var dir = Vector3.Normalize(ctx.TargetPosition - ctx.Position);
        ctx.Blackboard.Set("MoveDirection", dir);
        
        float dist = Vector3.Distance(ctx.Position, ctx.TargetPosition);
        return dist < 2f ? NodeStatus.Success : NodeStatus.Running;
    }, "MoveToTarget");
    
    /// <summary>
    /// Flee from target (move away).
    /// </summary>
    public static ActionNode FleeFromTarget() => new(ctx =>
    {
        var dir = Vector3.Normalize(ctx.Position - ctx.TargetPosition);
        ctx.Blackboard.Set("MoveDirection", dir);
        
        float dist = Vector3.Distance(ctx.Position, ctx.TargetPosition);
        return dist > 30f ? NodeStatus.Success : NodeStatus.Running;
    }, "FleeFromTarget");
    
    /// <summary>
    /// Strafe around target (orbiting behavior).
    /// </summary>
    public static ActionNode StrafeAroundTarget() => new(ctx =>
    {
        var toTarget = ctx.TargetPosition - ctx.Position;
        var strafe = Vector3.Normalize(new Vector3(-toTarget.Z, 0, toTarget.X));
        ctx.Blackboard.Set("MoveDirection", strafe);
        return NodeStatus.Running;
    }, "StrafeAroundTarget");
    
    // ============== NAVIGATION NODES ==============
    
    /// <summary>
    /// Find nearest enemy and set as target.
    /// </summary>
    public static ActionNode FindNearestEnemy() => new(ctx =>
    {
        // Placeholder - will integrate with actual enemy query
        ctx.Blackboard.Set("CurrentTarget", ctx.TargetPosition);
        return NodeStatus.Success;
    }, "FindNearestEnemy");
    
    /// <summary>
    /// Find health pack if needed.
    /// </summary>
    public static ActionNode FindHealthPack() => new(ctx =>
    {
        // Placeholder - will integrate with pickup system
        return ctx.Health < 50f ? NodeStatus.Success : NodeStatus.Failure;
    }, "FindHealthPack");
    
    /// <summary>
    /// Find crystal objective.
    /// </summary>
    public static ActionNode FindCrystalObjective() => new(ctx =>
    {
        // Placeholder - will integrate with crystal targeting
        return NodeStatus.Success;
    }, "FindCrystalObjective");
    
    // ============== UTILITY NODES ==============
    
    /// <summary>
    /// Random chance node (succeeds X% of the time).
    /// </summary>
    public static ConditionNode RandomChance(float probability) => new(
        ctx => Random.Shared.NextDouble() < probability,
        $"RandomChance({probability:P0})"
    );
    
    /// <summary>
    /// Cooldown check - only succeed once per X seconds.
    /// </summary>
    public static ConditionNode Cooldown(string key, float seconds) => new(ctx =>
    {
        var lastTime = ctx.Blackboard.Get<DateTime>(key);
        if ((DateTime.Now - lastTime).TotalSeconds >= seconds)
        {
            ctx.Blackboard.Set(key, DateTime.Now);
            return true;
        }
        return false;
    }, $"Cooldown({key}, {seconds}s)");
    
    // ============== PRESET BEHAVIORS ==============
    
    /// <summary>
    /// Aggressive hunter: Find enemies, chase, attack.
    /// </summary>
    public static BTExecutor CreateHunterTree() => new(
        new SelectorNode(
            // Priority 1: Low health - flee
            new SequenceNode(
                new InverterNode(HasHealth(0.3f)),
                FleeFromTarget()
            ),
            // Priority 2: Attack if in range
            new SequenceNode(
                HasTarget(),
                TargetInRange(20f),
                HasAmmo(),
                AttackTarget()
            ),
            // Priority 3: Chase target
            new SequenceNode(
                HasTarget(),
                MoveToTarget()
            ),
            // Priority 4: Find new target
            FindNearestEnemy()
        )
    );
    
    /// <summary>
    /// Defensive sniper: Keep distance, strafe, shoot.
    /// </summary>
    public static BTExecutor CreateSniperTree() => new(
        new SelectorNode(
            // Priority 1: Too close - back off
            new SequenceNode(
                HasTarget(),
                TargetInRange(15f),
                FleeFromTarget()
            ),
            // Priority 2: Good range - strafe and shoot
            new SequenceNode(
                HasTarget(),
                TargetInRange(50f),
                new InverterNode(TargetInRange(15f)),
                new ParallelNode(
                    StrafeAroundTarget(),
                    new SequenceNode(
                        Cooldown("SniperShot", 1.5f),
                        HasAmmo(),
                        AttackTarget()
                    )
                )
            ),
            // Priority 3: Close distance
            new SequenceNode(
                HasTarget(),
                MoveToTarget()
            ),
            // Default: Find target
            FindNearestEnemy()
        )
    );
    
    /// <summary>
    /// Objective-focused: Prioritize crystals over combat.
    /// </summary>
    public static BTExecutor CreateObjectiveTree() => new(
        new SelectorNode(
            // Priority 1: Crystal in range - attack it
            new SequenceNode(
                FindCrystalObjective(),
                TargetInRange(15f),
                HasAmmo(),
                AttackTarget()
            ),
            // Priority 2: Move to crystal
            new SequenceNode(
                FindCrystalObjective(),
                MoveToTarget()
            ),
            // Priority 3: Defend self if attacked
            new SequenceNode(
                HasTarget(),
                TargetInRange(10f),
                HasAmmo(),
                AttackTarget()
            ),
            // Default: Find objectives
            FindCrystalObjective()
        )
    );
}
