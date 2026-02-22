namespace Shared.Components;

public struct Experience
{
    public int Level;
    public float CurrentXP;
    public float RequiredXP;
    
    public Experience()
    {
        Level = 1;
        CurrentXP = 0;
        RequiredXP = 500; // SLOWER START (Was 50) 🧪⚡
    }
}
