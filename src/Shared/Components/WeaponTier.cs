namespace Shared.Components;

public enum WeaponType
{
    Standard,
    Rapid,
    Heavy,
    Sniper,
    Plasma,
    Shotgun, // 🔫 5-round burst in a cone!
    HeavyCannon, // Naval ⚓
    LightCannon, // Naval ⚓
    Torpedo,     // Naval ⚓
    AntiAir      // Naval AA ✈️🔫
}

public struct WeaponTier
{
    public WeaponType Type;
    public int Tier; // 1-5
    public float DamageMultiplier;
    public float FireRateMultiplier;
    public float ProjectileSpeedMultiplier;
    public int ProjectileCount; // Number of projectiles per shot (Shotgun = 5) 🔫
    
    public WeaponTier(WeaponType type = WeaponType.Standard, int tier = 1)
    {
        Type = type;
        Tier = Math.Clamp(tier, 1, 5);
        ProjectileCount = 1; // Default: single shot
        
        float tierScale = 1.0f + (Tier - 1) * 0.25f; // +25% per tier 📈

        switch (type)
        {
            case WeaponType.Rapid:
                DamageMultiplier = 0.6f * tierScale;
                FireRateMultiplier = 0.4f / tierScale; // Lower is faster 🏎️
                ProjectileSpeedMultiplier = 1.2f * tierScale;
                break;
            case WeaponType.Heavy:
                DamageMultiplier = 1.5f * tierScale;
                FireRateMultiplier = 1.5f / tierScale;
                ProjectileSpeedMultiplier = 0.8f * tierScale;
                break;
            case WeaponType.Sniper:
                DamageMultiplier = 2.0f * tierScale;
                FireRateMultiplier = 2.0f / tierScale;
                ProjectileSpeedMultiplier = 3.0f * tierScale;
                break;
            case WeaponType.Plasma:
                DamageMultiplier = 3.0f * tierScale;
                FireRateMultiplier = 3.0f / tierScale;
                ProjectileSpeedMultiplier = 0.5f * tierScale;
                break;
            case WeaponType.Shotgun:
                DamageMultiplier = 0.4f * tierScale;     // Lower per-pellet damage
                FireRateMultiplier = 1.8f / tierScale;   // Slow fire rate
                ProjectileSpeedMultiplier = 0.7f * tierScale;
                ProjectileCount = 5; // 5 pellets in a cone! 🔫💥
                break;
            case WeaponType.AntiAir:
                DamageMultiplier = 0.3f * tierScale;       // Low damage per tracer
                FireRateMultiplier = 0.15f / tierScale;    // Very rapid fire 🏎️
                ProjectileSpeedMultiplier = 1.5f * tierScale; // Fast tracers
                ProjectileCount = 1;
                break;
            default: // Standard
                DamageMultiplier = 1.0f * tierScale;
                FireRateMultiplier = 1.0f / tierScale;
                ProjectileSpeedMultiplier = 1.0f * tierScale;
                break;
        }
    }
}
