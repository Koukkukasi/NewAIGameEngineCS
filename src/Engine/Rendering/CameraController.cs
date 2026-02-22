using System;
using System.Numerics;

namespace Engine.Rendering;

/// <summary>
/// Flexible camera controller supporting multiple modes:
/// - FreeFly: WASD + mouse look
/// - Follow: tracks an entity with smooth offset
/// - Orbit: orbits around a target point
/// - TopDown: bird's-eye strategic view
/// 
/// All modes support smooth easing transitions and camera shake.
/// </summary>
public class CameraController
{
    // Current camera state
    public Vector3 Position { get; set; }
    public Vector3 Target { get; set; }
    public float Yaw { get; set; }     // Degrees
    public float Pitch { get; set; }   // Degrees
    public float Distance { get; set; } = 100f;
    public float FieldOfView { get; set; } = 50f;
    
    // Mode
    public CameraMode Mode { get; set; } = CameraMode.Follow;
    
    // Follow mode
    public Vector3 FollowOffset { get; set; } = new(-30, 50, -80);
    public float FollowSmoothness { get; set; } = 5f;
    
    // Orbit mode
    public float OrbitSpeed { get; set; } = 60f;  // Degrees/sec
    public float MinDistance { get; set; } = 20f;
    public float MaxDistance { get; set; } = 500f;
    
    // Free-fly mode  
    public float FlySpeed { get; set; } = 100f;
    public float SprintMultiplier { get; set; } = 3f;
    public float MouseSensitivity { get; set; } = 0.2f;
    
    // Top-down mode
    public float TopDownHeight { get; set; } = 200f;
    public float TopDownPanSpeed { get; set; } = 200f;
    
    // Shake effect
    private float _shakeIntensity;
    private float _shakeDuration;
    private float _shakeTimer;
    private readonly Random _shakeRng = new();
    
    // Easing / transition
    private Vector3 _transitionStart;
    private Vector3 _transitionEnd;
    private float _transitionTime;
    private float _transitionDuration;
    private bool _isTransitioning;
    
    // Input state (set externally)
    public Vector2 MoveInput { get; set; }     // WASD → (X, Z)
    public Vector2 MouseDelta { get; set; }    // Mouse movement
    public float ScrollInput { get; set; }     // Mouse wheel
    public bool Sprint { get; set; }
    
    /// <summary>
    /// Update camera position/rotation based on current mode.
    /// </summary>
    public void Update(float dt, Vector3? followTarget = null)
    {
        // Handle transitions
        if (_isTransitioning)
        {
            _transitionTime += dt;
            float t = MathF.Min(1f, _transitionTime / _transitionDuration);
            t = EaseInOutCubic(t);
            Position = Vector3.Lerp(_transitionStart, _transitionEnd, t);
            
            if (t >= 1f) _isTransitioning = false;
            return;
        }
        
        switch (Mode)
        {
            case CameraMode.FreeFly:
                UpdateFreeFly(dt);
                break;
            case CameraMode.Follow:
                UpdateFollow(dt, followTarget ?? Target);
                break;
            case CameraMode.Orbit:
                UpdateOrbit(dt);
                break;
            case CameraMode.TopDown:
                UpdateTopDown(dt);
                break;
        }
        
        // Apply shake
        UpdateShake(dt);
    }
    
    private void UpdateFreeFly(float dt)
    {
        // Mouse look
        Yaw += MouseDelta.X * MouseSensitivity;
        Pitch -= MouseDelta.Y * MouseSensitivity;
        Pitch = MathF.Max(-89f, MathF.Min(89f, Pitch));
        
        // Forward/right vectors from yaw/pitch
        float yawRad = Yaw * MathF.PI / 180f;
        float pitchRad = Pitch * MathF.PI / 180f;
        
        var forward = new Vector3(
            MathF.Cos(pitchRad) * MathF.Sin(yawRad),
            MathF.Sin(pitchRad),
            MathF.Cos(pitchRad) * MathF.Cos(yawRad)
        );
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        
        float speed = FlySpeed * (Sprint ? SprintMultiplier : 1f) * dt;
        Position += forward * MoveInput.Y * speed;
        Position += right * MoveInput.X * speed;
        
        Target = Position + forward;
    }
    
    private void UpdateFollow(float dt, Vector3 target)
    {
        // Smooth follow
        float t = 1f - MathF.Exp(-FollowSmoothness * dt);
        Target = Vector3.Lerp(Target, target, t);
        
        // Apply offset with yaw rotation
        float yawRad = Yaw * MathF.PI / 180f;
        var rotatedOffset = new Vector3(
            FollowOffset.X * MathF.Cos(yawRad) - FollowOffset.Z * MathF.Sin(yawRad),
            FollowOffset.Y,
            FollowOffset.X * MathF.Sin(yawRad) + FollowOffset.Z * MathF.Cos(yawRad)
        );
        
        var desiredPos = Target + rotatedOffset;
        Position = Vector3.Lerp(Position, desiredPos, t);
        
        // Scroll to zoom
        Distance = MathF.Max(MinDistance, MathF.Min(MaxDistance, Distance - ScrollInput * 10f));
        var zoomDir = Vector3.Normalize(Position - Target);
        Position = Target + zoomDir * Distance;
    }
    
    private void UpdateOrbit(float dt)
    {
        // Mouse drag rotates
        Yaw += MouseDelta.X * OrbitSpeed * dt;
        Pitch -= MouseDelta.Y * OrbitSpeed * dt;
        Pitch = MathF.Max(-80f, MathF.Min(80f, Pitch));
        
        // Scroll zooms
        Distance = MathF.Max(MinDistance, MathF.Min(MaxDistance, Distance - ScrollInput * 10f));
        
        // Compute position on sphere
        float yawRad = Yaw * MathF.PI / 180f;
        float pitchRad = Pitch * MathF.PI / 180f;
        
        Position = Target + new Vector3(
            Distance * MathF.Cos(pitchRad) * MathF.Sin(yawRad),
            Distance * MathF.Sin(pitchRad),
            Distance * MathF.Cos(pitchRad) * MathF.Cos(yawRad)
        );
    }
    
    private void UpdateTopDown(float dt)
    {
        float speed = TopDownPanSpeed * dt;
        Position += new Vector3(MoveInput.X * speed, 0, MoveInput.Y * speed);
        Position = new Vector3(Position.X, TopDownHeight, Position.Z);
        Target = new Vector3(Position.X, 0, Position.Z);
        
        // Scroll adjusts height
        TopDownHeight = MathF.Max(50f, MathF.Min(500f, TopDownHeight - ScrollInput * 20f));
        
        Pitch = -90f;
    }
    
    // ═══════════════════════════════════════════════════
    // CAMERA SHAKE
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Trigger camera shake (e.g., on explosion).
    /// </summary>
    public void Shake(float intensity, float duration)
    {
        _shakeIntensity = MathF.Max(_shakeIntensity, intensity);
        _shakeDuration = MathF.Max(_shakeDuration, duration);
        _shakeTimer = 0f;
    }
    
    private void UpdateShake(float dt)
    {
        if (_shakeDuration <= 0) return;
        
        _shakeTimer += dt;
        if (_shakeTimer >= _shakeDuration)
        {
            _shakeDuration = 0;
            _shakeIntensity = 0;
            return;
        }
        
        float decay = 1f - (_shakeTimer / _shakeDuration);
        float offsetX = ((float)_shakeRng.NextDouble() * 2 - 1) * _shakeIntensity * decay;
        float offsetY = ((float)_shakeRng.NextDouble() * 2 - 1) * _shakeIntensity * decay;
        float offsetZ = ((float)_shakeRng.NextDouble() * 2 - 1) * _shakeIntensity * decay * 0.5f;
        
        Position += new Vector3(offsetX, offsetY, offsetZ);
    }
    
    // ═══════════════════════════════════════════════════
    // TRANSITIONS
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Smoothly transition camera to a new position over duration seconds.
    /// </summary>
    public void TransitionTo(Vector3 newPosition, float duration = 1.5f)
    {
        _transitionStart = Position;
        _transitionEnd = newPosition;
        _transitionDuration = duration;
        _transitionTime = 0f;
        _isTransitioning = true;
    }
    
    /// <summary>
    /// Switch camera mode with optional smooth transition.
    /// </summary>
    public void SwitchMode(CameraMode newMode, bool smooth = true)
    {
        if (smooth && newMode != Mode)
        {
            // Store position for blend
            _transitionStart = Position;
        }
        Mode = newMode;
    }
    
    /// <summary>
    /// Get the view matrix for the current camera state.
    /// </summary>
    public Matrix4x4 GetViewMatrix()
    {
        return Matrix4x4.CreateLookAt(Position, Target, Vector3.UnitY);
    }
    
    private static float EaseInOutCubic(float t)
    {
        return t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3) / 2f;
    }
}

public enum CameraMode
{
    FreeFly,
    Follow,
    Orbit,
    TopDown
}
