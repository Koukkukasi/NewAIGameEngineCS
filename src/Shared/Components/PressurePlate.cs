using System;

namespace Shared.Components;

public struct PressurePlate
{
    public bool IsPressed;
    public int TriggerId;      // 🔘 Matches with Door.RequiredTriggerId
    public float Radius;       // Activation distance
    public float LastPressTime;

    public PressurePlate(int triggerId, float radius = 4.5f)
    {
        IsPressed = false;
        TriggerId = triggerId;
        Radius = radius;
        LastPressTime = 0;
    }
}
