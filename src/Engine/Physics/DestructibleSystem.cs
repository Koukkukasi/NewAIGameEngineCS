using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Physics;

/// <summary>
/// Destructible environment system with voxel-based destruction and debris.
/// </summary>
public class DestructibleSystem
{
    // Debris pool for efficiency
    private readonly List<Debris> _activeDebris = new();
    private readonly Queue<Debris> _debrisPool = new();
    
    // Configuration
    public int MaxDebrisCount { get; set; } = 500;
    public float DebrisLifetime { get; set; } = 3.0f;
    public float DebrisGravity { get; set; } = 9.81f;
    public float ExplosionForce { get; set; } = 20.0f;
    
    public DestructibleSystem()
    {
        // Pre-warm debris pool
        for (int i = 0; i < 100; i++)
            _debrisPool.Enqueue(new Debris());
    }
    
    /// <summary>
    /// Spawn debris at position with explosion force.
    /// </summary>
    public void SpawnDebris(Vector3 position, Vector3 explosionOrigin, int count = 8, float size = 0.5f)
    {
        for (int i = 0; i < count && _activeDebris.Count < MaxDebrisCount; i++)
        {
            var debris = GetDebris();
            
            // Random offset from explosion center
            var offset = new Vector3(
                (Random.Shared.NextSingle() - 0.5f) * 2f,
                (Random.Shared.NextSingle() - 0.5f) * 2f,
                (Random.Shared.NextSingle() - 0.5f) * 2f
            );
            
            debris.Position = position + offset * size;
            debris.Size = size * (0.5f + Random.Shared.NextSingle() * 0.5f);
            debris.Lifetime = DebrisLifetime * (0.5f + Random.Shared.NextSingle());
            debris.MaxLifetime = debris.Lifetime;
            
            // Calculate explosion velocity
            var dir = Vector3.Normalize(debris.Position - explosionOrigin);
            if (float.IsNaN(dir.X)) dir = Vector3.UnitY;
            
            debris.Velocity = dir * ExplosionForce * (0.5f + Random.Shared.NextSingle());
            debris.Velocity += new Vector3(0, Random.Shared.NextSingle() * ExplosionForce * 0.5f, 0);
            
            // Random rotation
            debris.AngularVelocity = new Vector3(
                (Random.Shared.NextSingle() - 0.5f) * 10f,
                (Random.Shared.NextSingle() - 0.5f) * 10f,
                (Random.Shared.NextSingle() - 0.5f) * 10f
            );
            
            // Random color variation
            debris.Color = new Vector4(
                0.3f + Random.Shared.NextSingle() * 0.4f,
                0.3f + Random.Shared.NextSingle() * 0.4f,
                0.3f + Random.Shared.NextSingle() * 0.4f,
                1.0f
            );
            
            debris.IsActive = true;
            _activeDebris.Add(debris);
        }
    }
    
    /// <summary>
    /// Create explosion at position affecting all destructibles in radius.
    /// </summary>
    public void Explode(Vector3 position, float radius, float damage, Action<Vector3, float>? onDestructibleHit = null)
    {
        // Spawn central debris
        SpawnDebris(position, position, 12, 0.3f);
        
        // Notify about damaged destructibles (for integration with ECS)
        onDestructibleHit?.Invoke(position, damage);
        
        Console.WriteLine($"[Destructible] Explosion at {position} radius={radius} damage={damage}");
    }
    
    /// <summary>
    /// Update all active debris physics.
    /// </summary>
    public void Update(float deltaTime)
    {
        for (int i = _activeDebris.Count - 1; i >= 0; i--)
        {
            var debris = _activeDebris[i];
            
            // Update lifetime
            debris.Lifetime -= deltaTime;
            if (debris.Lifetime <= 0)
            {
                debris.IsActive = false;
                ReturnDebris(debris);
                _activeDebris.RemoveAt(i);
                continue;
            }
            
            // Apply gravity
            debris.Velocity.Y -= DebrisGravity * deltaTime;
            
            // Update position
            debris.Position += debris.Velocity * deltaTime;
            debris.Rotation += debris.AngularVelocity * deltaTime;
            
            // Ground collision
            if (debris.Position.Y < 0)
            {
                debris.Position.Y = 0;
                debris.Velocity.Y = -debris.Velocity.Y * 0.3f; // Bounce
                debris.Velocity.X *= 0.8f; // Friction
                debris.Velocity.Z *= 0.8f;
                debris.AngularVelocity *= 0.5f;
            }
            
            // Fade out near end of life
            float alpha = debris.Lifetime / debris.MaxLifetime;
            debris.Color.W = alpha;
        }
    }
    
    private Debris GetDebris()
    {
        return _debrisPool.Count > 0 ? _debrisPool.Dequeue() : new Debris();
    }
    
    private void ReturnDebris(Debris debris)
    {
        debris.Reset();
        _debrisPool.Enqueue(debris);
    }
    
    /// <summary>
    /// Get all active debris for rendering.
    /// </summary>
    public IReadOnlyList<Debris> GetActiveDebris() => _activeDebris;
    
    public int ActiveDebrisCount => _activeDebris.Count;
}

/// <summary>
/// Individual debris particle.
/// </summary>
public class Debris
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 Rotation;
    public Vector3 AngularVelocity;
    public Vector4 Color;
    public float Size;
    public float Lifetime;
    public float MaxLifetime;
    public bool IsActive;
    
    public void Reset()
    {
        Position = Vector3.Zero;
        Velocity = Vector3.Zero;
        Rotation = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
        Color = Vector4.One;
        Size = 1f;
        Lifetime = 0;
        MaxLifetime = 1;
        IsActive = false;
    }
    
    public Matrix4x4 GetTransform()
    {
        return Matrix4x4.CreateScale(Size) *
               Matrix4x4.CreateRotationX(Rotation.X) *
               Matrix4x4.CreateRotationY(Rotation.Y) *
               Matrix4x4.CreateRotationZ(Rotation.Z) *
               Matrix4x4.CreateTranslation(Position);
    }
}

/// <summary>
/// Ragdoll physics system with rigid body chains.
/// </summary>
public class RagdollSystem
{
    private readonly List<Ragdoll> _activeRagdolls = new();
    
    public float Gravity { get; set; } = 9.81f;
    public float GroundY { get; set; } = 0f;
    public int MaxRagdolls { get; set; } = 20;
    
    /// <summary>
    /// Spawn a ragdoll at position with initial velocity.
    /// </summary>
    public Ragdoll SpawnRagdoll(Vector3 position, Vector3 initialVelocity, float scale = 1.0f)
    {
        // Remove oldest if at limit
        while (_activeRagdolls.Count >= MaxRagdolls)
        {
            _activeRagdolls.RemoveAt(0);
        }
        
        var ragdoll = new Ragdoll(position, scale);
        
        // Apply initial velocity to all bones
        foreach (var bone in ragdoll.Bones)
        {
            bone.Velocity = initialVelocity + new Vector3(
                (Random.Shared.NextSingle() - 0.5f) * 3f,
                Random.Shared.NextSingle() * 5f,
                (Random.Shared.NextSingle() - 0.5f) * 3f
            );
        }
        
        _activeRagdolls.Add(ragdoll);
        return ragdoll;
    }
    
    /// <summary>
    /// Update all ragdoll physics.
    /// </summary>
    public void Update(float deltaTime)
    {
        foreach (var ragdoll in _activeRagdolls)
        {
            if (!ragdoll.IsActive) continue;
            
            ragdoll.Lifetime -= deltaTime;
            if (ragdoll.Lifetime <= 0)
            {
                ragdoll.IsActive = false;
                continue;
            }
            
            // Update each bone
            foreach (var bone in ragdoll.Bones)
            {
                // Gravity
                bone.Velocity.Y -= Gravity * deltaTime;
                
                // Update position
                bone.Position += bone.Velocity * deltaTime;
                
                // Ground collision
                float groundLevel = GroundY + bone.Size;
                if (bone.Position.Y < groundLevel)
                {
                    bone.Position.Y = groundLevel;
                    bone.Velocity.Y = -bone.Velocity.Y * 0.3f;
                    bone.Velocity.X *= 0.9f;
                    bone.Velocity.Z *= 0.9f;
                }
            }
            
            // Solve constraints (keep bones connected)
            for (int i = 0; i < 3; i++) // Multiple iterations for stability
            {
                foreach (var constraint in ragdoll.Constraints)
                {
                    SolveDistanceConstraint(constraint);
                }
            }
        }
        
        // Remove inactive ragdolls
        _activeRagdolls.RemoveAll(r => !r.IsActive);
    }
    
    private void SolveDistanceConstraint(RagdollConstraint constraint)
    {
        var delta = constraint.BoneB.Position - constraint.BoneA.Position;
        float currentDist = delta.Length();
        
        if (currentDist < 0.001f) return;
        
        float diff = (currentDist - constraint.RestLength) / currentDist;
        var correction = delta * diff * 0.5f;
        
        constraint.BoneA.Position += correction;
        constraint.BoneB.Position -= correction;
    }
    
    public IReadOnlyList<Ragdoll> GetActiveRagdolls() => _activeRagdolls;
}

/// <summary>
/// Ragdoll skeleton with bones and constraints.
/// </summary>
public class Ragdoll
{
    public List<RagdollBone> Bones { get; } = new();
    public List<RagdollConstraint> Constraints { get; } = new();
    public bool IsActive { get; set; } = true;
    public float Lifetime { get; set; } = 10f;
    
    public Ragdoll(Vector3 position, float scale = 1.0f)
    {
        // Create humanoid skeleton
        // Torso
        var hip = AddBone("hip", position, 0.3f * scale);
        var spine = AddBone("spine", position + Vector3.UnitY * 0.4f * scale, 0.25f * scale);
        var chest = AddBone("chest", position + Vector3.UnitY * 0.8f * scale, 0.3f * scale);
        var head = AddBone("head", position + Vector3.UnitY * 1.2f * scale, 0.2f * scale);
        
        // Arms
        var leftShoulder = AddBone("left_shoulder", position + new Vector3(-0.4f, 0.7f, 0) * scale, 0.15f * scale);
        var leftElbow = AddBone("left_elbow", position + new Vector3(-0.7f, 0.5f, 0) * scale, 0.12f * scale);
        var leftHand = AddBone("left_hand", position + new Vector3(-0.95f, 0.3f, 0) * scale, 0.1f * scale);
        
        var rightShoulder = AddBone("right_shoulder", position + new Vector3(0.4f, 0.7f, 0) * scale, 0.15f * scale);
        var rightElbow = AddBone("right_elbow", position + new Vector3(0.7f, 0.5f, 0) * scale, 0.12f * scale);
        var rightHand = AddBone("right_hand", position + new Vector3(0.95f, 0.3f, 0) * scale, 0.1f * scale);
        
        // Legs
        var leftHip = AddBone("left_hip", position + new Vector3(-0.2f, -0.1f, 0) * scale, 0.15f * scale);
        var leftKnee = AddBone("left_knee", position + new Vector3(-0.22f, -0.5f, 0) * scale, 0.12f * scale);
        var leftFoot = AddBone("left_foot", position + new Vector3(-0.24f, -0.9f, 0) * scale, 0.1f * scale);
        
        var rightHip = AddBone("right_hip", position + new Vector3(0.2f, -0.1f, 0) * scale, 0.15f * scale);
        var rightKnee = AddBone("right_knee", position + new Vector3(0.22f, -0.5f, 0) * scale, 0.12f * scale);
        var rightFoot = AddBone("right_foot", position + new Vector3(0.24f, -0.9f, 0) * scale, 0.1f * scale);
        
        // Create constraints
        Connect(hip, spine);
        Connect(spine, chest);
        Connect(chest, head);
        
        Connect(chest, leftShoulder);
        Connect(leftShoulder, leftElbow);
        Connect(leftElbow, leftHand);
        
        Connect(chest, rightShoulder);
        Connect(rightShoulder, rightElbow);
        Connect(rightElbow, rightHand);
        
        Connect(hip, leftHip);
        Connect(leftHip, leftKnee);
        Connect(leftKnee, leftFoot);
        
        Connect(hip, rightHip);
        Connect(rightHip, rightKnee);
        Connect(rightKnee, rightFoot);
    }
    
    private RagdollBone AddBone(string name, Vector3 position, float size)
    {
        var bone = new RagdollBone { Name = name, Position = position, Size = size };
        Bones.Add(bone);
        return bone;
    }
    
    private void Connect(RagdollBone a, RagdollBone b)
    {
        Constraints.Add(new RagdollConstraint
        {
            BoneA = a,
            BoneB = b,
            RestLength = Vector3.Distance(a.Position, b.Position)
        });
    }
}

public class RagdollBone
{
    public string Name { get; set; } = "";
    public Vector3 Position;
    public Vector3 Velocity;
    public float Size;
}

public class RagdollConstraint
{
    public RagdollBone BoneA { get; set; } = null!;
    public RagdollBone BoneB { get; set; } = null!;
    public float RestLength { get; set; }
}
