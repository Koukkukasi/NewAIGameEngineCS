using System.Numerics;

namespace Shared.Components;

// 🎨 BORDERLANDS RARITY — Diablo color coding!
public enum WeaponRarity
{
    Common,     // ⬜ White  — 60% drop
    Uncommon,   // 🟢 Green  — 25% drop
    Rare,       // 🔵 Blue   — 10% drop
    Epic,       // 🟣 Purple — 4% drop
    Legendary   // 🟠 Orange — 1% drop
}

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
    AntiAir,     // Naval AA ✈️🔫
    DepthCharge  // Naval ASW 💣🌊
}

public struct WeaponTier
{
    public WeaponType Type;
    public int Tier; // 1-5
    public float DamageMultiplier;
    public float FireRateMultiplier;
    public float ProjectileSpeedMultiplier;
    public int ProjectileCount; // Number of projectiles per shot (Shotgun = 5) 🔫
    
    // 🎨 BORDERLANDS RARITY SYSTEM
    public WeaponRarity Rarity;
    public string DisplayName;   // "Scorching Sniper of Rage"
    public Vector4 RarityColor;  // Diablo color coding
    
    // Prefix pools per rarity 🔥
    private static readonly string[] _prefixes = {
        "Scorching", "Frozen", "Volatile", "Vampiric", "Swift",
        "Blazing", "Venomous", "Thundering", "Brutal", "Arcane",
        "Phantom", "Dread", "Cursed", "Radiant", "Infernal"
    };
    
    private static readonly string[] _suffixes = {
        "of Rage", "of Precision", "of the Void", "Mk.II", "of Fury",
        "of Destruction", "of Chaos", "of the Hunt", "of Ruin", "of Doom",
        "Prime", "of the Storm", "of Ashes", "of Slaughter", "of the Abyss"
    };
    
    // 🎲 Rarity color mapping (Diablo/Borderlands)
    public static Vector4 GetRarityColor(WeaponRarity rarity) => rarity switch
    {
        WeaponRarity.Common    => new Vector4(0.9f, 0.9f, 0.9f, 1), // ⬜ White
        WeaponRarity.Uncommon  => new Vector4(0.3f, 1.0f, 0.3f, 1), // 🟢 Green
        WeaponRarity.Rare      => new Vector4(0.3f, 0.5f, 1.0f, 1), // 🔵 Blue
        WeaponRarity.Epic      => new Vector4(0.7f, 0.3f, 1.0f, 1), // 🟣 Purple
        WeaponRarity.Legendary => new Vector4(1.0f, 0.6f, 0.1f, 1), // 🟠 Orange
        _ => new Vector4(1, 1, 1, 1)
    };
    
    /// <summary>Generate a random weapon with Borderlands-style rarity roll.</summary>
    public static WeaponTier GenerateRandom(int tier = 1, WeaponType? forceType = null)
    {
        var rng = Random.Shared;
        
        // Roll rarity (Borderlands drop rates)
        float roll = (float)rng.NextDouble() * 100f;
        WeaponRarity rarity = roll switch {
            < 1f  => WeaponRarity.Legendary,  // 1%
            < 5f  => WeaponRarity.Epic,       // 4%
            < 15f => WeaponRarity.Rare,       // 10%
            < 40f => WeaponRarity.Uncommon,   // 25%
            _     => WeaponRarity.Common       // 60%
        };
        
        // Roll weapon type
        var types = new[] { WeaponType.Standard, WeaponType.Rapid, WeaponType.Heavy, 
                            WeaponType.Sniper, WeaponType.Plasma, WeaponType.Shotgun };
        WeaponType type = forceType ?? types[rng.Next(types.Length)];
        
        var weapon = new WeaponTier(type, tier, rarity);
        return weapon;
    }
    
    public WeaponTier(WeaponType type = WeaponType.Standard, int tier = 1, WeaponRarity rarity = WeaponRarity.Common)
    {
        Type = type;
        Tier = Math.Clamp(tier, 1, 5);
        Rarity = rarity;
        ProjectileCount = 1; // Default: single shot
        
        // Rarity multiplier (Common=1.0, Legendary=2.5) 📈
        float rarityScale = rarity switch {
            WeaponRarity.Common    => 1.0f,
            WeaponRarity.Uncommon  => 1.2f,
            WeaponRarity.Rare      => 1.5f,
            WeaponRarity.Epic      => 1.8f,
            WeaponRarity.Legendary => 2.5f,
            _ => 1.0f
        };
        
        float tierScale = 1.0f + (Tier - 1) * 0.25f; // +25% per tier 📈
        float totalScale = tierScale * rarityScale;

        switch (type)
        {
            case WeaponType.Rapid:
                DamageMultiplier = 0.6f * totalScale;
                FireRateMultiplier = 0.4f / totalScale; // Lower is faster 🏎️
                ProjectileSpeedMultiplier = 1.2f * totalScale;
                break;
            case WeaponType.Heavy:
                DamageMultiplier = 1.5f * totalScale;
                FireRateMultiplier = 1.5f / totalScale;
                ProjectileSpeedMultiplier = 0.8f * totalScale;
                break;
            case WeaponType.Sniper:
                DamageMultiplier = 2.0f * totalScale;
                FireRateMultiplier = 2.0f / totalScale;
                ProjectileSpeedMultiplier = 3.0f * totalScale;
                break;
            case WeaponType.Plasma:
                DamageMultiplier = 3.0f * totalScale;
                FireRateMultiplier = 3.0f / totalScale;
                ProjectileSpeedMultiplier = 0.5f * totalScale;
                break;
            case WeaponType.Shotgun:
                DamageMultiplier = 0.4f * totalScale;
                FireRateMultiplier = 1.8f / totalScale;
                ProjectileSpeedMultiplier = 0.7f * totalScale;
                ProjectileCount = 5; // 5 pellets in a cone! 🔫💥
                break;
            case WeaponType.AntiAir:
                DamageMultiplier = 0.3f * totalScale;
                FireRateMultiplier = 0.15f / totalScale;
                ProjectileSpeedMultiplier = 1.5f * totalScale;
                ProjectileCount = 1;
                break;
            default: // Standard
                DamageMultiplier = 1.0f * totalScale;
                FireRateMultiplier = 1.0f / totalScale;
                ProjectileSpeedMultiplier = 1.0f * totalScale;
                break;
        }
        
        // Generate display name: "Prefix Type Suffix" based on rarity
        RarityColor = GetRarityColor(rarity);
        var rng = Random.Shared;
        string baseName = type.ToString();
        DisplayName = rarity switch {
            WeaponRarity.Common    => baseName,
            WeaponRarity.Uncommon  => $"{_prefixes[rng.Next(_prefixes.Length)]} {baseName}",
            WeaponRarity.Rare      => $"{_prefixes[rng.Next(_prefixes.Length)]} {baseName} {_suffixes[rng.Next(_suffixes.Length)]}",
            WeaponRarity.Epic      => $"{_prefixes[rng.Next(_prefixes.Length)]} {baseName} {_suffixes[rng.Next(_suffixes.Length)]}",
            WeaponRarity.Legendary => $"⭐ {_prefixes[rng.Next(_prefixes.Length)]} {baseName} {_suffixes[rng.Next(_suffixes.Length)]}",
            _ => baseName
        };
    }
}
