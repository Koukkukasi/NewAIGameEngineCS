using System.Numerics;
namespace Shared.Components;

public struct Projectile 
{
    public int OwnerId; // Player ID (1 or 2)
    public int OwnerEntityId; // ECS unique ID for raycast ignore
    public FactionType Faction;
    public float Damage;
    public float TrailTimer; // Timer for spawning trail particles
    public bool IsBallistic;
    public Vector3 Velocity; // Stored velocity — no physics needed
    public float TargetHeight; // Y-Level for non-ballistic (2.0 for cannons, 0.0 for torpedoes)

    public Projectile(int ownerId, int ownerEntityId, FactionType faction, float damage = 10.0f, bool isBallistic = false, Vector3 velocity = default, float targetHeight = 2.0f)
    {
        OwnerId = ownerId;
        OwnerEntityId = ownerEntityId;
        Faction = faction;
        Damage = damage;
        TrailTimer = 0;
        IsBallistic = isBallistic;
        Velocity = velocity;
        TargetHeight = targetHeight;
    }
}
