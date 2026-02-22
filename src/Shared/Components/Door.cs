using System;

namespace Shared.Components;

public struct Door
{
    public bool IsOpen;
    public float OpenProgress; // 0.0 (Closed) to 1.0 (Open)
    public float BaseY;        // Original Y position
    public float Reach;        // How far the door moves (e.g., 4.0f)
    public float Proximity;    // Distance to trigger opening
    public int RequiredTriggerId; // 🔘 If > 0, proximity is ignored, needs Switch/Plate

    public Door(float baseY, float reach = 6.0f, float proximity = 12.0f)
    {
        IsOpen = false;
        OpenProgress = 0;
        BaseY = baseY;
        Reach = reach;
        Proximity = proximity;
    }
}
