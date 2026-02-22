// ═══════════════════════════════════════════════════════════════
// Physics Constraints — Phase 54
// Joint and constraint system on top of BepuPhysics
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using Arch.Core;
using BepuPhysics;
using BepuPhysics.Constraints;

namespace Engine.Physics;

// ─────────────────────────────────────────────────
// Joint Types
// ─────────────────────────────────────────────────

public enum JointType
{
    BallSocket,
    Hinge,
    Slider,
    Spring,
    Fixed,
    Distance,
}

// ─────────────────────────────────────────────────
// Joint Component
// ─────────────────────────────────────────────────

public struct JointComponent
{
    public JointType Type;
    public Entity ConnectedEntity;
    public Vector3 AnchorA;          // Local anchor on body A
    public Vector3 AnchorB;          // Local anchor on body B
    public Vector3 Axis;             // Hinge/slider axis
    public float LimitMin;           // Angular/linear min limit
    public float LimitMax;           // Angular/linear max limit
    public float SpringFrequency;    // Spring Hz
    public float SpringDamping;      // Spring damping ratio
    public float BreakForce;         // Force threshold for breakable joints (0 = unbreakable)
    public bool IsMotorEnabled;
    public float MotorTargetVelocity;
    public float MotorMaxForce;
    public ConstraintHandle? BepuHandle;  // Runtime handle
    public bool IsBroken;

    public JointComponent(JointType type)
    {
        Type = type;
        ConnectedEntity = default;
        AnchorA = Vector3.Zero;
        AnchorB = Vector3.Zero;
        Axis = Vector3.UnitY;
        LimitMin = 0;
        LimitMax = 0;
        SpringFrequency = 30f;
        SpringDamping = 1f;
        BreakForce = 0;
        IsMotorEnabled = false;
        MotorTargetVelocity = 0;
        MotorMaxForce = 100;
        BepuHandle = null;
        IsBroken = false;
    }
}

// ─────────────────────────────────────────────────
// Physics Constraint System
// ─────────────────────────────────────────────────

public class PhysicsConstraintSystem
{
    private readonly World _world;
    private Simulation? _simulation;
    private readonly List<(Entity entity, ConstraintHandle handle)> _activeConstraints = new();

    public int ActiveJointCount => _activeConstraints.Count;

    public PhysicsConstraintSystem(World world)
    {
        _world = world;
        Console.WriteLine("[PHYSICS_CONSTRAINTS] System initialized");
    }

    /// <summary>Set the BepuPhysics simulation reference.</summary>
    public void SetSimulation(Simulation simulation)
    {
        _simulation = simulation;
    }

    // ─── Joint Creation ───

    /// <summary>Create a joint between two entities.</summary>
    public ConstraintHandle? CreateJoint(Entity entityA, Entity entityB, JointComponent joint)
    {
        if (_simulation == null) return null;

        // Get physics body handles from entities
        if (!TryGetBodyHandle(entityA, out var bodyA) || !TryGetBodyHandle(entityB, out var bodyB))
        {
            Console.WriteLine("[PHYSICS_CONSTRAINTS] One or both entities missing physics body");
            return null;
        }

        ConstraintHandle handle;
        var springSettings = new SpringSettings(joint.SpringFrequency, joint.SpringDamping);

        try
        {
            switch (joint.Type)
            {
                case JointType.BallSocket:
                    handle = _simulation.Solver.Add(bodyA, bodyB,
                        new BallSocket
                        {
                            LocalOffsetA = joint.AnchorA,
                            LocalOffsetB = joint.AnchorB,
                            SpringSettings = springSettings,
                        });
                    break;

                case JointType.Hinge:
                    handle = _simulation.Solver.Add(bodyA, bodyB,
                        new AngularHinge
                        {
                            LocalHingeAxisA = joint.Axis,
                            LocalHingeAxisB = joint.Axis,
                            SpringSettings = springSettings,
                        });
                    break;

                case JointType.Slider:
                    handle = _simulation.Solver.Add(bodyA, bodyB,
                        new PointOnLineServo
                        {
                            LocalDirection = joint.Axis,
                            LocalOffsetA = joint.AnchorA,
                            LocalOffsetB = joint.AnchorB,
                            SpringSettings = springSettings,
                            ServoSettings = ServoSettings.Default,
                        });
                    break;

                case JointType.Distance:
                    var dist = Vector3.Distance(joint.AnchorA, joint.AnchorB);
                    handle = _simulation.Solver.Add(bodyA, bodyB,
                        new DistanceLimit
                        {
                            LocalOffsetA = joint.AnchorA,
                            LocalOffsetB = joint.AnchorB,
                            MinimumDistance = dist * 0.9f,
                            MaximumDistance = dist * 1.1f,
                            SpringSettings = springSettings,
                        });
                    break;

                case JointType.Fixed:
                    handle = _simulation.Solver.Add(bodyA, bodyB,
                        new Weld
                        {
                            LocalOffset = joint.AnchorB - joint.AnchorA,
                            LocalOrientation = Quaternion.Identity,
                            SpringSettings = springSettings,
                        });
                    break;

                case JointType.Spring:
                    handle = _simulation.Solver.Add(bodyA, bodyB,
                        new DistanceLimit
                        {
                            LocalOffsetA = joint.AnchorA,
                            LocalOffsetB = joint.AnchorB,
                            MinimumDistance = 0,
                            MaximumDistance = 10f,
                            SpringSettings = new SpringSettings(joint.SpringFrequency, joint.SpringDamping),
                        });
                    break;

                default:
                    return null;
            }

            _activeConstraints.Add((entityA, handle));
            Console.WriteLine($"[PHYSICS_CONSTRAINTS] Created {joint.Type} joint");
            return handle;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[PHYSICS_CONSTRAINTS] Failed to create joint: {ex.Message}");
            return null;
        }
    }

    /// <summary>Remove a joint.</summary>
    public void RemoveJoint(ConstraintHandle handle)
    {
        if (_simulation == null) return;
        try
        {
            _simulation.Solver.Remove(handle);
            _activeConstraints.RemoveAll(c => c.handle.Value == handle.Value);
        }
        catch { /* Already removed */ }
    }

    // ─── Update (check breakable joints) ───

    public void Update(float dt)
    {
        if (_simulation == null) return;

        // Check breakable joints
        var query = new QueryDescription().WithAll<JointComponent>();
        _world.Query(query, (Entity entity, ref JointComponent joint) =>
        {
            if (joint.IsBroken || joint.BreakForce <= 0 || !joint.BepuHandle.HasValue)
                return;

            // Simple break check: if constraint force exceeds threshold
            // (BepuPhysics doesn't directly expose constraint forces easily,
            //  so we approximate with velocity delta)
            // In practice, you'd monitor the constraint's accumulated impulse
            // For now, mark as a TODO for full implementation
        });
    }

    // ─── Presets ───

    /// <summary>Create a door hinge between a door entity and a frame entity.</summary>
    public ConstraintHandle? CreateDoorHinge(Entity door, Entity frame, Vector3 hingePoint, Vector3 hingeAxis)
    {
        return CreateJoint(door, frame, new JointComponent(JointType.Hinge)
        {
            ConnectedEntity = frame,
            AnchorA = hingePoint,
            AnchorB = hingePoint,
            Axis = hingeAxis,
            LimitMin = 0,
            LimitMax = MathF.PI * 0.5f,
            SpringFrequency = 15f,
            SpringDamping = 1f,
        });
    }

    /// <summary>Create vehicle suspension spring.</summary>
    public ConstraintHandle? CreateSuspension(Entity wheel, Entity chassis, Vector3 attachPoint, float travel = 0.3f, float stiffness = 40f)
    {
        return CreateJoint(wheel, chassis, new JointComponent(JointType.Spring)
        {
            ConnectedEntity = chassis,
            AnchorA = Vector3.Zero,
            AnchorB = attachPoint,
            Axis = Vector3.UnitY,
            SpringFrequency = stiffness,
            SpringDamping = 3f,
            LimitMax = travel,
        });
    }

    /// <summary>Create a breakable wall joint.</summary>
    public ConstraintHandle? CreateBreakableWeld(Entity partA, Entity partB, float breakForce = 500f)
    {
        return CreateJoint(partA, partB, new JointComponent(JointType.Fixed)
        {
            ConnectedEntity = partB,
            BreakForce = breakForce,
            SpringFrequency = 60f,
            SpringDamping = 2f,
        });
    }

    /// <summary>Create a drawbridge hinge with motor.</summary>
    public ConstraintHandle? CreateDrawbridge(Entity bridge, Entity anchor, Vector3 hingePoint)
    {
        return CreateJoint(bridge, anchor, new JointComponent(JointType.Hinge)
        {
            ConnectedEntity = anchor,
            AnchorA = hingePoint,
            AnchorB = hingePoint,
            Axis = Vector3.UnitX,
            IsMotorEnabled = true,
            MotorTargetVelocity = 0,
            MotorMaxForce = 200,
            SpringFrequency = 20f,
        });
    }

    // ─── Helpers ───

    private bool TryGetBodyHandle(Entity entity, out BodyHandle bodyHandle)
    {
        bodyHandle = default;
        if (!_world.Has<Shared.Components.RigidBody>(entity))
            return false;

        var pb = _world.Get<Shared.Components.RigidBody>(entity);
        bodyHandle = pb.Handle;
        return true;
    }

    public void Clear()
    {
        if (_simulation != null)
        {
            foreach (var (_, handle) in _activeConstraints)
            {
                try { _simulation.Solver.Remove(handle); }
                catch { }
            }
        }
        _activeConstraints.Clear();
    }
}
