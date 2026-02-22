using System.Numerics;

namespace Shared.Components;

public struct Construction
{
    public float Progress;
    public float Speed;
    public System.Numerics.Vector3 TargetScale;
    
    // New Building System Fields
    public int ResourceCount;
    public float Cooldown;
    public float LastBuildTime;

    public Construction(System.Numerics.Vector3 targetScale, float speed = 0.5f)
    {
        Progress = 0;
        Speed = speed;
        TargetScale = targetScale;
        ResourceCount = 100;
        Cooldown = 0.5f;
        LastBuildTime = 0;
    }
}
