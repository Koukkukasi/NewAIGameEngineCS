using System;
using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Vision component for fog of war. Each unit has a vision radius
/// and optional elevated view (height advantage).
/// </summary>
public struct VisionComponent
{
    /// <summary>Base vision radius in world units.</summary>
    public float VisionRadius;
    
    /// <summary>Whether this entity has been spotted by the opposing faction.</summary>
    public bool IsVisible;
    
    /// <summary>Whether this entity can currently see (alive and active).</summary>
    public bool CanSee;
    
    /// <summary>Height bonus to vision (elevated units see farther).</summary>
    public float HeightBonus;
    
    /// <summary>Stealth modifier (0 = fully visible, 1 = invisible). Reduces effective spot radius.</summary>
    public float StealthFactor;
    
    /// <summary>Spotting skill multiplier (higher = better at detecting hidden units).</summary>
    public float SpottingSkill;
    
    public VisionComponent(float visionRadius = 200f)
    {
        VisionRadius = visionRadius;
        IsVisible = true;
        CanSee = true;
        HeightBonus = 0;
        StealthFactor = 0;
        SpottingSkill = 1f;
    }
    
    /// <summary>
    /// Get effective vision radius including height bonus.
    /// </summary>
    public readonly float GetEffectiveRadius()
    {
        return VisionRadius + HeightBonus * 10f;
    }
}
