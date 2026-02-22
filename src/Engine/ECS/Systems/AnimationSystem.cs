using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Skeletal animation system. Each frame, advances clip time,
/// evaluates bone keyframes, and computes final bone matrices
/// for GPU skinning.
/// </summary>
public class AnimationSystem
{
    private readonly World _world;
    
    public AnimationSystem(World world)
    {
        _world = world;
    }
    
    public void Update(float dt)
    {
        var query = new QueryDescription().WithAll<AnimationComponent>();
        
        _world.Query(in query, (ref AnimationComponent anim) =>
        {
            if (!anim.IsPlaying || anim.ActiveClip == null) return;
            if (!anim.Clips.TryGetValue(anim.ActiveClip, out var clip)) return;
            
            // Advance time
            anim.CurrentTime += dt * anim.Speed;
            
            // Handle looping / end of clip
            if (anim.CurrentTime >= clip.Duration)
            {
                if (anim.Loop)
                {
                    anim.CurrentTime %= clip.Duration;
                }
                else
                {
                    anim.CurrentTime = clip.Duration;
                    anim.IsPlaying = false;
                }
            }
            
            // Blend weight transition (smooth crossfade between clips)
            if (anim.BlendWeight < 1.0f)
            {
                anim.BlendWeight = MathF.Min(1.0f, anim.BlendWeight + dt * 5f); // 0.2s blend
            }
            
            // Evaluate bone transforms  
            EvaluateBones(anim, clip);
        });
    }
    
    private void EvaluateBones(AnimationComponent anim, AnimationClip clip)
    {
        if (anim.Bones.Length == 0) return;
        
        // Ensure bone matrices array is allocated
        if (anim.BoneMatrices.Length != anim.Bones.Length)
        {
            anim.BoneMatrices = new Matrix4x4[anim.Bones.Length];
        }
        
        // Temp array for world-space bone transforms
        var worldTransforms = new Matrix4x4[anim.Bones.Length];
        
        for (int i = 0; i < anim.Bones.Length; i++)
        {
            ref var bone = ref anim.Bones[i];
            
            // Get local transform from animation channel, or use rest pose
            Matrix4x4 localTransform;
            if (clip.Channels.TryGetValue(i, out var channel))
            {
                localTransform = channel.Evaluate(anim.CurrentTime);
                
                // Blend with previous clip if transitioning
                if (anim.BlendWeight < 1.0f && anim.PreviousClip != null &&
                    anim.Clips.TryGetValue(anim.PreviousClip, out var prevClip) &&
                    prevClip.Channels.TryGetValue(i, out var prevChannel))
                {
                    var prevTransform = prevChannel.Evaluate(anim.PreviousTime);
                    localTransform = BlendMatrices(prevTransform, localTransform, anim.BlendWeight);
                }
            }
            else
            {
                localTransform = bone.LocalTransform;
            }
            
            // Compute world transform (parent × local)
            if (bone.ParentIndex >= 0 && bone.ParentIndex < i)
            {
                worldTransforms[i] = localTransform * worldTransforms[bone.ParentIndex];
            }
            else
            {
                worldTransforms[i] = localTransform;
            }
            
            // Final skinning matrix = world transform × inverse bind pose
            anim.BoneMatrices[i] = bone.InverseBindMatrix * worldTransforms[i];
        }
    }
    
    /// <summary>
    /// Simple matrix blend via decompose-lerp-recompose.
    /// </summary>
    private static Matrix4x4 BlendMatrices(Matrix4x4 a, Matrix4x4 b, float t)
    {
        if (Matrix4x4.Decompose(a, out var scaleA, out var rotA, out var posA) &&
            Matrix4x4.Decompose(b, out var scaleB, out var rotB, out var posB))
        {
            var pos = Vector3.Lerp(posA, posB, t);
            var rot = Quaternion.Slerp(rotA, rotB, t);
            var scl = Vector3.Lerp(scaleA, scaleB, t);
            
            return Matrix4x4.CreateScale(scl) *
                   Matrix4x4.CreateFromQuaternion(rot) *
                   Matrix4x4.CreateTranslation(pos);
        }
        
        // Fallback: linear interpolation of matrix elements
        return a * (1 - t) + b * t;
    }
}
