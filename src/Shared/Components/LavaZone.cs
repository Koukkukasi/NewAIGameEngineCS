namespace Shared.Components;

/// <summary>
/// LavaZone: A hazardous floor area that deals damage over time to players/enemies.
/// 🔥 Lava pits for environmental hazards!
/// </summary>
public struct LavaZone
{
    public float DamagePerSecond; // Damage dealt per second to entities inside
    public float Radius;          // Radius of the damage zone

    public LavaZone(float damagePerSecond = 15.0f, float radius = 5.0f)
    {
        DamagePerSecond = damagePerSecond;
        Radius = radius;
    }
}
