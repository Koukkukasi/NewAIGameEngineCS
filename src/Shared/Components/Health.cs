namespace Shared.Components;

public struct Health
{
    public float Current;
    public float Max;
    public float LastHitTime;
    public bool IsDead => Current <= 0;

    public Health(float max)
    {
        Max = max;
        Current = max;
        LastHitTime = -1f;
    }
}
