// ═══════════════════════════════════════════════════════════════
// Animation State Machine — Phase 46
// Blend tree and state transitions for skeletal + procedural anim
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using Arch.Core;

namespace Engine.ECS.Systems;

// ─────────────────────────────────────────────────
// Animation State
// ─────────────────────────────────────────────────

public class AnimState
{
    public string Name { get; set; } = "";
    public string ClipName { get; set; } = "";          // Animation clip reference
    public float Speed { get; set; } = 1f;
    public bool Loop { get; set; } = true;
    public float BlendWeight { get; set; } = 1f;
    public List<AnimTransition> Transitions { get; set; } = new();
    public Action<Entity>? OnEnter { get; set; }
    public Action<Entity>? OnExit { get; set; }

    // Runtime
    public float NormalizedTime { get; set; } = 0f;     // 0-1 progress
    public bool IsPlaying { get; set; } = false;
}

// Predefined states
public static class AnimStates
{
    public const string Idle = "idle";
    public const string Walk = "walk";
    public const string Run = "run";
    public const string Attack = "attack";
    public const string Death = "death";
    public const string Reload = "reload";
    public const string Hit = "hit";
    public const string TurretRotate = "turret_rotate";
    public const string TrackMove = "track_move";
    public const string BarrelRecoil = "barrel_recoil";
    public const string Destroyed = "destroyed";
}

// ─────────────────────────────────────────────────
// Animation Transition
// ─────────────────────────────────────────────────

public class AnimTransition
{
    public string TargetState { get; set; } = "";
    public float BlendDuration { get; set; } = 0.2f;    // Crossfade time
    public TransitionCondition Condition { get; set; }
    public float ConditionValue { get; set; } = 0f;
    public string ConditionParam { get; set; } = "";
    public bool HasExitTime { get; set; } = false;
    public float ExitTime { get; set; } = 0.9f;         // Transition after 90% of current clip

    public AnimTransition() { Condition = TransitionCondition.Immediate; }
    public AnimTransition(string target, TransitionCondition cond, string param, float value, float blend = 0.2f)
    {
        TargetState = target;
        Condition = cond;
        ConditionParam = param;
        ConditionValue = value;
        BlendDuration = blend;
    }
}

public enum TransitionCondition
{
    Immediate,       // Always transition
    FloatGreater,    // param > value
    FloatLess,       // param < value
    BoolTrue,        // param == true
    BoolFalse,       // param == false
    Trigger,         // One-shot trigger (auto-reset)
    OnComplete,      // When current clip finishes
}

// ─────────────────────────────────────────────────
// Animation Layer
// ─────────────────────────────────────────────────

public class AnimLayer
{
    public string Name { get; set; } = "base";
    public AnimLayerBlend BlendMode { get; set; } = AnimLayerBlend.Override;
    public float Weight { get; set; } = 1f;
    public string? AvatarMask { get; set; }             // e.g., "upper_body" for aim layer
    public AnimStateMachine StateMachine { get; set; } = new();
}

public enum AnimLayerBlend { Override, Additive }

// ─────────────────────────────────────────────────
// Animation State Machine
// ─────────────────────────────────────────────────

public class AnimStateMachine
{
    public Dictionary<string, AnimState> States { get; set; } = new();
    public string CurrentStateName { get; set; } = AnimStates.Idle;
    public string? PreviousStateName { get; set; }
    public float CrossfadeProgress { get; set; } = 1f;  // 1 = fully transitioned
    public float CrossfadeDuration { get; set; } = 0.2f;

    // Parameters (shared across states for condition evaluation)
    public Dictionary<string, float> FloatParams { get; set; } = new();
    public Dictionary<string, bool> BoolParams { get; set; } = new();
    private readonly HashSet<string> _triggers = new();

    // ─── State Management ───

    public AnimState AddState(string name, string clipName = "", bool loop = true, float speed = 1f)
    {
        var state = new AnimState { Name = name, ClipName = clipName, Loop = loop, Speed = speed };
        States[name] = state;
        return state;
    }

    public void AddTransition(string fromState, string toState, TransitionCondition cond,
        string param = "", float value = 0f, float blendDuration = 0.2f)
    {
        if (States.TryGetValue(fromState, out var state))
        {
            state.Transitions.Add(new AnimTransition(toState, cond, param, value, blendDuration));
        }
    }

    public AnimState? GetCurrentState()
    {
        return States.TryGetValue(CurrentStateName, out var state) ? state : null;
    }

    // ─── Parameter Setters ───

    public void SetFloat(string name, float value) => FloatParams[name] = value;
    public void SetBool(string name, bool value) => BoolParams[name] = value;
    public void SetTrigger(string name) => _triggers.Add(name);
    public float GetFloat(string name) => FloatParams.TryGetValue(name, out var v) ? v : 0f;
    public bool GetBool(string name) => BoolParams.TryGetValue(name, out var v) && v;

    // ─── Update ───

    public void Update(float dt, Entity entity)
    {
        var current = GetCurrentState();
        if (current == null) return;

        // Advance clip time
        current.NormalizedTime += dt * current.Speed;
        if (current.Loop)
            current.NormalizedTime %= 1f;
        else
            current.NormalizedTime = Math.Clamp(current.NormalizedTime, 0f, 1f);

        // Advance crossfade
        if (CrossfadeProgress < 1f)
        {
            CrossfadeProgress += dt / CrossfadeDuration;
            CrossfadeProgress = Math.Clamp(CrossfadeProgress, 0f, 1f);
        }

        // Evaluate transitions
        foreach (var transition in current.Transitions)
        {
            if (EvaluateCondition(transition, current))
            {
                TransitionTo(transition.TargetState, transition.BlendDuration, entity);
                break;
            }
        }

        // Clear consumed triggers
        _triggers.Clear();
    }

    private bool EvaluateCondition(AnimTransition transition, AnimState current)
    {
        // Check exit time
        if (transition.HasExitTime && current.NormalizedTime < transition.ExitTime)
            return false;

        return transition.Condition switch
        {
            TransitionCondition.Immediate => true,
            TransitionCondition.FloatGreater =>
                FloatParams.TryGetValue(transition.ConditionParam, out var fg) && fg > transition.ConditionValue,
            TransitionCondition.FloatLess =>
                FloatParams.TryGetValue(transition.ConditionParam, out var fl) && fl < transition.ConditionValue,
            TransitionCondition.BoolTrue =>
                BoolParams.TryGetValue(transition.ConditionParam, out var bt) && bt,
            TransitionCondition.BoolFalse =>
                BoolParams.TryGetValue(transition.ConditionParam, out var bf) && !bf,
            TransitionCondition.Trigger =>
                _triggers.Contains(transition.ConditionParam),
            TransitionCondition.OnComplete =>
                !current.Loop && current.NormalizedTime >= 0.99f,
            _ => false,
        };
    }

    public void TransitionTo(string stateName, float blendDuration, Entity entity)
    {
        if (!States.ContainsKey(stateName) || stateName == CurrentStateName) return;

        var oldState = GetCurrentState();
        oldState?.OnExit?.Invoke(entity);

        PreviousStateName = CurrentStateName;
        CurrentStateName = stateName;
        CrossfadeProgress = 0f;
        CrossfadeDuration = blendDuration;

        var newState = GetCurrentState();
        if (newState != null)
        {
            newState.NormalizedTime = 0f;
            newState.IsPlaying = true;
            newState.OnEnter?.Invoke(entity);
        }
    }

    public void ForceState(string stateName, Entity entity)
    {
        TransitionTo(stateName, 0f, entity);
        CrossfadeProgress = 1f;
    }
}

// ─────────────────────────────────────────────────
// Animation Controller Component — ECS Integration
// ─────────────────────────────────────────────────

public struct AnimationController
{
    public List<AnimLayer> Layers;
    public AnimStateMachine? BaseStateMachine => Layers?.Count > 0 ? Layers[0].StateMachine : null;

    public AnimationController()
    {
        Layers = new List<AnimLayer> { new AnimLayer { Name = "base" } };
    }

    public AnimLayer AddLayer(string name, AnimLayerBlend blend = AnimLayerBlend.Additive, float weight = 1f, string? mask = null)
    {
        var layer = new AnimLayer { Name = name, BlendMode = blend, Weight = weight, AvatarMask = mask };
        Layers.Add(layer);
        return layer;
    }
}

// ─────────────────────────────────────────────────
// Procedural Animation Helpers
// ─────────────────────────────────────────────────

public static class ProceduralAnim
{
    /// <summary>Compute turret tracking rotation towards a target.</summary>
    public static Quaternion TurretTrack(Vector3 turretPos, Vector3 targetPos, float maxRotSpeed, float dt, Quaternion currentRot)
    {
        var dir = Vector3.Normalize(targetPos - turretPos);
        var targetYaw = MathF.Atan2(dir.X, dir.Z);
        var targetRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, targetYaw);
        return Quaternion.Slerp(currentRot, targetRot, maxRotSpeed * dt);
    }

    /// <summary>Compute barrel elevation towards a target.</summary>
    public static float BarrelElevation(Vector3 barrelPos, Vector3 targetPos, float maxElevation = 0.4f)
    {
        var diff = targetPos - barrelPos;
        var dist = MathF.Sqrt(diff.X * diff.X + diff.Z * diff.Z);
        var elev = MathF.Atan2(diff.Y, dist);
        return Math.Clamp(elev, -0.1f, maxElevation);
    }

    /// <summary>Compute wheel rotation based on vehicle speed.</summary>
    public static float WheelSpin(float speed, float wheelRadius, float dt, float currentAngle)
    {
        if (wheelRadius <= 0) return currentAngle;
        return currentAngle + (speed / wheelRadius) * dt;
    }

    /// <summary>Simulate barrel recoil and return.</summary>
    public static float BarrelRecoil(float recoilProgress, float maxRecoil = 0.5f)
    {
        // Quick recoil, slow return
        if (recoilProgress < 0.15f)
            return -maxRecoil * (recoilProgress / 0.15f);
        else
            return -maxRecoil * (1f - (recoilProgress - 0.15f) / 0.85f);
    }

    /// <summary>Track belt animation UV offset based on speed.</summary>
    public static float TrackScroll(float speed, float dt, float currentOffset)
    {
        return (currentOffset + speed * dt * 0.1f) % 1f;
    }

    /// <summary>Suspension bobbing based on speed and time.</summary>
    public static float SuspensionBob(float speed, float time, float amplitude = 0.05f, float frequency = 3f)
    {
        return MathF.Sin(time * frequency * speed) * amplitude * Math.Clamp(speed * 0.1f, 0, 1);
    }
}

// ─────────────────────────────────────────────────
// Animation State Machine System (ECS Tick)
// ─────────────────────────────────────────────────

public class AnimationStateMachineSystem
{
    private readonly World _world;

    public AnimationStateMachineSystem(World world) { _world = world; }

    public void Update(float dt)
    {
        var query = new QueryDescription().WithAll<AnimationController>();
        _world.Query(query, (Entity entity, ref AnimationController controller) =>
        {
            if (controller.Layers == null) return;

            foreach (var layer in controller.Layers)
            {
                layer.StateMachine.Update(dt, entity);
            }
        });
    }
}

// ─────────────────────────────────────────────────
// Preset State Machines
// ─────────────────────────────────────────────────

public static class AnimPresets
{
    /// <summary>Tank animation state machine: idle, moving, firing, destroyed.</summary>
    public static AnimStateMachine TankStateMachine()
    {
        var sm = new AnimStateMachine();

        sm.AddState(AnimStates.Idle, "tank_idle", loop: true);
        sm.AddState(AnimStates.TrackMove, "tank_move", loop: true, speed: 1.5f);
        sm.AddState(AnimStates.BarrelRecoil, "tank_fire", loop: false, speed: 2f);
        sm.AddState(AnimStates.Destroyed, "tank_destroyed", loop: false);

        // Transitions
        sm.AddTransition(AnimStates.Idle, AnimStates.TrackMove, TransitionCondition.FloatGreater, "speed", 0.1f, 0.3f);
        sm.AddTransition(AnimStates.TrackMove, AnimStates.Idle, TransitionCondition.FloatLess, "speed", 0.1f, 0.5f);
        sm.AddTransition(AnimStates.Idle, AnimStates.BarrelRecoil, TransitionCondition.Trigger, "fire", 0, 0.05f);
        sm.AddTransition(AnimStates.TrackMove, AnimStates.BarrelRecoil, TransitionCondition.Trigger, "fire", 0, 0.05f);
        sm.AddTransition(AnimStates.BarrelRecoil, AnimStates.Idle, TransitionCondition.OnComplete, blendDuration: 0.3f);

        // Any state → destroyed
        sm.AddTransition(AnimStates.Idle, AnimStates.Destroyed, TransitionCondition.BoolTrue, "is_dead");
        sm.AddTransition(AnimStates.TrackMove, AnimStates.Destroyed, TransitionCondition.BoolTrue, "is_dead");
        sm.AddTransition(AnimStates.BarrelRecoil, AnimStates.Destroyed, TransitionCondition.BoolTrue, "is_dead");

        return sm;
    }

    /// <summary>Infantry animation state machine: idle, walk, run, attack, death.</summary>
    public static AnimStateMachine InfantryStateMachine()
    {
        var sm = new AnimStateMachine();

        sm.AddState(AnimStates.Idle, "infantry_idle", loop: true);
        sm.AddState(AnimStates.Walk, "infantry_walk", loop: true);
        sm.AddState(AnimStates.Run, "infantry_run", loop: true, speed: 1.5f);
        sm.AddState(AnimStates.Attack, "infantry_fire", loop: false);
        sm.AddState(AnimStates.Reload, "infantry_reload", loop: false, speed: 0.8f);
        sm.AddState(AnimStates.Hit, "infantry_hit", loop: false, speed: 2f);
        sm.AddState(AnimStates.Death, "infantry_death", loop: false);

        sm.AddTransition(AnimStates.Idle, AnimStates.Walk, TransitionCondition.FloatGreater, "speed", 0.1f);
        sm.AddTransition(AnimStates.Walk, AnimStates.Run, TransitionCondition.FloatGreater, "speed", 3f);
        sm.AddTransition(AnimStates.Run, AnimStates.Walk, TransitionCondition.FloatLess, "speed", 3f);
        sm.AddTransition(AnimStates.Walk, AnimStates.Idle, TransitionCondition.FloatLess, "speed", 0.1f);
        sm.AddTransition(AnimStates.Idle, AnimStates.Attack, TransitionCondition.Trigger, "fire");
        sm.AddTransition(AnimStates.Attack, AnimStates.Reload, TransitionCondition.OnComplete, blendDuration: 0.2f);
        sm.AddTransition(AnimStates.Reload, AnimStates.Idle, TransitionCondition.OnComplete, blendDuration: 0.3f);

        // Any state → death
        foreach (var state in new[] { AnimStates.Idle, AnimStates.Walk, AnimStates.Run, AnimStates.Attack, AnimStates.Reload })
            sm.AddTransition(state, AnimStates.Death, TransitionCondition.BoolTrue, "is_dead");

        return sm;
    }
}
