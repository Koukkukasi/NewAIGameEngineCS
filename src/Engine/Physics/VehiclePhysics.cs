using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Physics;

/// <summary>
/// Interface for physics system integration with vehicle physics.
/// Provides raycasting and collision queries.
/// </summary>
public interface IPhysicsProvider
{
    /// <summary>
    /// Cast a ray and return hit distance. Returns float.MaxValue if no hit.
    /// </summary>
    float Raycast(System.Numerics.Vector3 origin, System.Numerics.Vector3 direction, float maxDistance);
}

/// <summary>
/// Vehicle physics simulation supporting wheeled and hover vehicles.
/// Integrates with Bepu physics for collision and surface interaction.
/// </summary>
public class VehicleSystem
{
    private readonly List<Vehicle> _vehicles = new();
    private readonly IPhysicsProvider? _physics;
    
    // Global settings
    public float Gravity { get; set; } = -20f;
    public float AirDrag { get; set; } = 0.01f;
    public float GroundFriction { get; set; } = 0.95f;
    
    public VehicleSystem(IPhysicsProvider? physics = null)
    {
        _physics = physics;
    }
    
    public Vehicle CreateWheeledVehicle(Vector3 position, VehicleConfig config)
    {
        var vehicle = new WheeledVehicle(config)
        {
            Position = position,
            Rotation = Quaternion.Identity
        };
        _vehicles.Add(vehicle);
        return vehicle;
    }
    
    public Vehicle CreateHoverVehicle(Vector3 position, VehicleConfig config)
    {
        var vehicle = new HoverVehicle(config)
        {
            Position = position,
            Rotation = Quaternion.Identity
        };
        _vehicles.Add(vehicle);
        return vehicle;
    }
    
    public void Update(float dt)
    {
        foreach (var vehicle in _vehicles)
        {
            if (!vehicle.IsActive) continue;
            vehicle.Update(dt, Gravity, AirDrag, GroundFriction, _physics);
        }
    }
    
    public void RemoveVehicle(Vehicle vehicle)
    {
        _vehicles.Remove(vehicle);
    }
}

/// <summary>
/// Base vehicle configuration.
/// </summary>
public class VehicleConfig
{
    public float Mass { get; set; } = 1000f;
    public float MaxSpeed { get; set; } = 50f;
    public float Acceleration { get; set; } = 15f;
    public float BrakeForce { get; set; } = 30f;
    public float TurnSpeed { get; set; } = 2f;
    public float SuspensionHeight { get; set; } = 1.5f;
    public float SuspensionStiffness { get; set; } = 50000f;
    public float SuspensionDamping { get; set; } = 4000f;
    public Vector3 Size { get; set; } = new(2f, 1f, 4f);
}

/// <summary>
/// Base class for all vehicles.
/// </summary>
public abstract class Vehicle
{
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public Vector3 Velocity { get; set; }
    public Vector3 AngularVelocity { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsGrounded { get; protected set; }
    
    // Input (normalized -1 to 1)
    public float ThrottleInput { get; set; }
    public float SteerInput { get; set; }
    public bool BrakeInput { get; set; }
    public bool HandbrakeInput { get; set; }
    
    protected VehicleConfig Config;
    
    protected Vehicle(VehicleConfig config)
    {
        Config = config;
    }
    
    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Rotation);
    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);
    
    public abstract void Update(float dt, float gravity, float airDrag, float groundFriction, IPhysicsProvider? physics);
}

/// <summary>
/// Wheeled vehicle with suspension and tire friction.
/// </summary>
public class WheeledVehicle : Vehicle
{
    public Wheel[] Wheels { get; private set; }
    
    public WheeledVehicle(VehicleConfig config) : base(config)
    {
        // Create 4 wheels (front-left, front-right, rear-left, rear-right)
        float halfWidth = config.Size.X * 0.5f;
        float halfLength = config.Size.Z * 0.5f;
        
        Wheels = new Wheel[]
        {
            new Wheel { LocalPosition = new Vector3(-halfWidth, 0, halfLength), IsSteering = true },   // FL
            new Wheel { LocalPosition = new Vector3(halfWidth, 0, halfLength), IsSteering = true },    // FR
            new Wheel { LocalPosition = new Vector3(-halfWidth, 0, -halfLength), IsDrive = true },     // RL
            new Wheel { LocalPosition = new Vector3(halfWidth, 0, -halfLength), IsDrive = true }       // RR
        };
    }
    
    public override void Update(float dt, float gravity, float airDrag, float groundFriction, IPhysicsProvider? physics)
    {
        // Gravity
        Velocity += new Vector3(0, gravity * dt, 0);
        
        // Ground check and suspension for each wheel
        IsGrounded = false;
        Vector3 suspensionForce = Vector3.Zero;
        
        foreach (var wheel in Wheels)
        {
            Vector3 worldPos = Position + Vector3.Transform(wheel.LocalPosition, Rotation);
            
            // Raycast down for ground contact
            float rayLength = Config.SuspensionHeight + 0.5f;
            // In real implementation, use physics.Raycast
            float groundY = 0; // Simplified: assume flat ground
            float groundDist = worldPos.Y - groundY;
            
            wheel.IsGrounded = groundDist < Config.SuspensionHeight;
            
            if (wheel.IsGrounded)
            {
                IsGrounded = true;
                
                // Spring force (Hooke's law)
                float compression = Config.SuspensionHeight - groundDist;
                float springForce = compression * Config.SuspensionStiffness;
                
                // Damping
                float dampingForce = -Velocity.Y * Config.SuspensionDamping;
                
                suspensionForce.Y += (springForce + dampingForce) / Wheels.Length;
                wheel.Compression = compression;
            }
            else
            {
                wheel.Compression = 0;
            }
        }
        
        // Apply suspension
        Velocity += suspensionForce * dt / Config.Mass;
        
        // Steering
        if (IsGrounded)
        {
            // Turn based on steering input
            float turnAmount = SteerInput * Config.TurnSpeed * dt * (Velocity.Length() / Config.MaxSpeed);
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turnAmount) * Rotation;
            
            // Throttle/Brake
            if (BrakeInput || HandbrakeInput)
            {
                // Braking
                float brakeAmount = Config.BrakeForce * dt;
                float speed = Velocity.Length();
                if (speed > brakeAmount)
                    Velocity *= (speed - brakeAmount) / speed;
                else
                    Velocity = Vector3.Zero;
            }
            else
            {
                // Acceleration
                Vector3 accel = Forward * ThrottleInput * Config.Acceleration * dt;
                Velocity += accel;
            }
            
            // Ground friction (lateral)
            Vector3 lateralVel = Right * Vector3.Dot(Velocity, Right);
            Velocity -= lateralVel * (1f - groundFriction);
            
            // Speed limit
            float currentSpeed = Velocity.Length();
            if (currentSpeed > Config.MaxSpeed)
                Velocity *= Config.MaxSpeed / currentSpeed;
        }
        
        // Air drag
        Velocity *= (1f - airDrag);
        
        // Update position
        Position += Velocity * dt;
        
        // Keep above ground
        if (Position.Y < 0.5f)
        {
            Position = new Vector3(Position.X, 0.5f, Position.Z);
            if (Velocity.Y < 0) Velocity = new Vector3(Velocity.X, 0, Velocity.Z);
        }
    }
}

/// <summary>
/// Hover vehicle with repulsor physics.
/// </summary>
public class HoverVehicle : Vehicle
{
    public float HoverHeight { get; set; } = 2f;
    public float HoverForce { get; set; } = 30000f;
    public float HoverDamping { get; set; } = 2000f;
    public float TiltAmount { get; set; } = 15f; // Degrees
    
    public HoverVehicle(VehicleConfig config) : base(config)
    {
        HoverHeight = config.SuspensionHeight;
    }
    
    public override void Update(float dt, float gravity, float airDrag, float groundFriction, IPhysicsProvider? physics)
    {
        // Gravity
        Velocity += new Vector3(0, gravity * dt, 0);
        
        // Hover repulsion
        float groundY = 0; // Simplified
        float distToGround = Position.Y - groundY;
        IsGrounded = distToGround < HoverHeight * 1.5f;
        
        if (distToGround < HoverHeight)
        {
            float compression = HoverHeight - distToGround;
            float repulsorForce = compression * HoverForce / Config.Mass;
            float dampingForce = -Velocity.Y * HoverDamping / Config.Mass;
            Velocity += new Vector3(0, (repulsorForce + dampingForce) * dt, 0);
        }
        
        // Steering (yaw)
        float turnAmount = SteerInput * Config.TurnSpeed * dt;
        Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turnAmount) * Rotation;
        
        // Tilt based on steering (visual effect)
        float targetTilt = -SteerInput * TiltAmount * MathF.PI / 180f;
        var tiltRotation = Quaternion.CreateFromAxisAngle(Forward, targetTilt);
        
        // Throttle
        if (!BrakeInput)
        {
            Vector3 accel = Forward * ThrottleInput * Config.Acceleration * dt;
            Velocity += accel;
        }
        else
        {
            // Braking
            float brakeAmount = Config.BrakeForce * dt;
            float speed = Velocity.Length();
            if (speed > brakeAmount)
                Velocity *= (speed - brakeAmount) / speed;
            else
                Velocity = Vector3.Zero;
        }
        
        // Strafe (hover vehicles can strafe)
        Vector3 strafeVel = Right * SteerInput * Config.Acceleration * 0.5f * dt;
        Velocity += strafeVel;
        
        // Speed limit
        float currentSpeed = Velocity.Length();
        if (currentSpeed > Config.MaxSpeed)
            Velocity *= Config.MaxSpeed / currentSpeed;
        
        // Air resistance
        Velocity *= (1f - airDrag);
        
        // Update position
        Position += Velocity * dt;
        
        // Minimum height
        if (Position.Y < 0.5f)
        {
            Position = new Vector3(Position.X, 0.5f, Position.Z);
            if (Velocity.Y < 0) Velocity = new Vector3(Velocity.X, 0, Velocity.Z);
        }
    }
}

/// <summary>
/// Individual wheel data for wheeled vehicles.
/// </summary>
public class Wheel
{
    public Vector3 LocalPosition { get; set; }
    public bool IsSteering { get; set; }
    public bool IsDrive { get; set; }
    public bool IsGrounded { get; set; }
    public float Compression { get; set; }
    public float SpinAngle { get; set; }
}
