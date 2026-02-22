using System.Collections.Generic;
using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Skeletal animation component. Stores bone hierarchy, current pose,
/// and animation clip playback state.
/// </summary>
public class AnimationComponent
{
    /// <summary>
    /// All bones in the skeleton, indexed by bone ID.
    /// </summary>
    public Bone[] Bones { get; set; } = System.Array.Empty<Bone>();
    
    /// <summary>
    /// Final bone matrices (inverse bind pose × current world transform).
    /// These are passed to the vertex shader for skinning.
    /// Max 128 bones per skeleton.
    /// </summary>
    public Matrix4x4[] BoneMatrices { get; set; } = System.Array.Empty<Matrix4x4>();
    
    /// <summary>
    /// Available animation clips (e.g., "idle", "walk", "fire").
    /// </summary>
    public Dictionary<string, AnimationClip> Clips { get; set; } = new();
    
    /// <summary>
    /// Currently playing clip name.
    /// </summary>
    public string? ActiveClip { get; set; }
    
    /// <summary>
    /// Current playback time within the active clip (seconds).
    /// </summary>
    public float CurrentTime { get; set; }
    
    /// <summary>
    /// Playback speed multiplier (1.0 = normal).
    /// </summary>
    public float Speed { get; set; } = 1.0f;
    
    /// <summary>
    /// Whether the animation loops.
    /// </summary>
    public bool Loop { get; set; } = true;
    
    /// <summary>
    /// Whether animation is currently playing.
    /// </summary>
    public bool IsPlaying { get; set; }
    
    /// <summary>
    /// Blend weight for transitions between clips (0-1).
    /// </summary>
    public float BlendWeight { get; set; } = 1.0f;
    
    /// <summary>
    /// Previous clip for blending transitions.
    /// </summary>
    public string? PreviousClip { get; set; }
    public float PreviousTime { get; set; }
    
    /// <summary>
    /// Maximum bones supported by the shader.
    /// </summary>
    public const int MAX_BONES = 128;
    
    public void Play(string clipName, bool loop = true)
    {
        if (Clips.ContainsKey(clipName))
        {
            PreviousClip = ActiveClip;
            PreviousTime = CurrentTime;
            ActiveClip = clipName;
            CurrentTime = 0f;
            Loop = loop;
            IsPlaying = true;
            BlendWeight = 0f; // Start blend transition
        }
    }
    
    public void Stop()
    {
        IsPlaying = false;
    }
}

/// <summary>
/// A single bone in the skeleton hierarchy.
/// </summary>
public struct Bone
{
    /// <summary>Bone name from the glTF file.</summary>
    public string Name;
    
    /// <summary>Index of parent bone (-1 for root).</summary>
    public int ParentIndex;
    
    /// <summary>Inverse bind matrix — transforms from mesh space to bone space.</summary>
    public Matrix4x4 InverseBindMatrix;
    
    /// <summary>Local transform relative to parent (rest pose).</summary>
    public Matrix4x4 LocalTransform;
    
    public Bone(string name, int parentIndex, Matrix4x4 inverseBind, Matrix4x4 localTransform)
    {
        Name = name;
        ParentIndex = parentIndex;
        InverseBindMatrix = inverseBind;
        LocalTransform = localTransform;
    }
}

/// <summary>
/// An animation clip containing keyframe channels for multiple bones.
/// </summary>
public class AnimationClip
{
    public string Name { get; set; } = "";
    
    /// <summary>Duration of the clip in seconds.</summary>
    public float Duration { get; set; }
    
    /// <summary>Per-bone animation channels. Key = bone index.</summary>
    public Dictionary<int, BoneChannel> Channels { get; set; } = new();
}

/// <summary>
/// Animation channel for a single bone: position, rotation, scale keyframes.
/// </summary>
public class BoneChannel
{
    public List<Keyframe<Vector3>> PositionKeys { get; set; } = new();
    public List<Keyframe<Quaternion>> RotationKeys { get; set; } = new();
    public List<Keyframe<Vector3>> ScaleKeys { get; set; } = new();
    
    /// <summary>
    /// Interpolate bone transform at the given time.
    /// </summary>
    public Matrix4x4 Evaluate(float time)
    {
        var pos = InterpolateVec3(PositionKeys, time);
        var rot = InterpolateQuat(RotationKeys, time);
        var scl = InterpolateVec3(ScaleKeys, time);
        
        return Matrix4x4.CreateScale(scl) *
               Matrix4x4.CreateFromQuaternion(rot) *
               Matrix4x4.CreateTranslation(pos);
    }
    
    private static Vector3 InterpolateVec3(List<Keyframe<Vector3>> keys, float time)
    {
        if (keys.Count == 0) return Vector3.Zero;
        if (keys.Count == 1 || time <= keys[0].Time) return keys[0].Value;
        if (time >= keys[^1].Time) return keys[^1].Value;
        
        for (int i = 0; i < keys.Count - 1; i++)
        {
            if (time >= keys[i].Time && time < keys[i + 1].Time)
            {
                float t = (time - keys[i].Time) / (keys[i + 1].Time - keys[i].Time);
                return Vector3.Lerp(keys[i].Value, keys[i + 1].Value, t);
            }
        }
        return keys[^1].Value;
    }
    
    private static Quaternion InterpolateQuat(List<Keyframe<Quaternion>> keys, float time)
    {
        if (keys.Count == 0) return Quaternion.Identity;
        if (keys.Count == 1 || time <= keys[0].Time) return keys[0].Value;
        if (time >= keys[^1].Time) return keys[^1].Value;
        
        for (int i = 0; i < keys.Count - 1; i++)
        {
            if (time >= keys[i].Time && time < keys[i + 1].Time)
            {
                float t = (time - keys[i].Time) / (keys[i + 1].Time - keys[i].Time);
                return Quaternion.Slerp(keys[i].Value, keys[i + 1].Value, t);
            }
        }
        return keys[^1].Value;
    }
}

/// <summary>
/// A single keyframe with time and value.
/// </summary>
public struct Keyframe<T> where T : struct
{
    public float Time;
    public T Value;
    
    public Keyframe(float time, T value)
    {
        Time = time;
        Value = value;
    }
}
