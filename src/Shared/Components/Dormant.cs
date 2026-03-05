namespace Shared.Components;

public enum DormantVisualState { Sleeping, Waking, Awake }

public struct Dormant
{
    public bool IsAwake;
    public float WakeRange;
    public int RoomId; // Room-aware trigger: -1 = any room, otherwise specific room ID 🏠
    public float WakeDelay; // Staggered awakening delay (0 = instant) ⏳
    public float WakeTimer; // Current timer countdown
    public DormantVisualState VisualState;

    public Dormant(float wakeRange = 120.0f, int roomId = -1, float wakeDelay = 0f)
    {
        IsAwake = false;
        WakeRange = wakeRange;
        RoomId = roomId;
        WakeDelay = wakeDelay;
        WakeTimer = 0;
        VisualState = DormantVisualState.Sleeping;
    }
}
