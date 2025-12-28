using MemoryPack;

namespace Shared.Components;

[MemoryPackable]
public partial struct Lifetime
{
    public float RemainingSeconds;
    
    public Lifetime(float seconds)
    {
        RemainingSeconds = seconds;
    }
}
