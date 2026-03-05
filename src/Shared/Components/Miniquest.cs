using System;

namespace Shared.Components;

public enum QuestType
{
    KillEnemies,
    CollectDiamonds,
    ReachLocation
}

public struct Miniquest
{
    public QuestType Type;
    public string Description;
    public int TargetCount;
    public int CurrentCount;
    public float RewardXP;
    public bool IsCompleted;
    public bool IsMainQuest; // If true, this quest locks the exit portal

    public Miniquest(QuestType type, string description, int target, float xp, bool isMain = false)
    {
        Type = type;
        Description = description;
        TargetCount = target;
        CurrentCount = 0;
        RewardXP = xp;
        IsCompleted = false;
        IsMainQuest = isMain;
    }
}
