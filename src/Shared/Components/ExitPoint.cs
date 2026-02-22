using System;

namespace Shared.Components;

public struct ExitPoint
{
    public bool IsActive;
    public int RequiredGoals;
    public int ActivatedGoals;
    public float PulseStartTime;

    public ExitPoint(int requiredGoals = 3, bool isActive = false)
    {
        IsActive = isActive;
        RequiredGoals = requiredGoals;
        ActivatedGoals = 0;
        PulseStartTime = 0;
    }
}
