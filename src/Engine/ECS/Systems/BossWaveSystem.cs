using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;

namespace Engine.ECS.Systems;

/// <summary>
/// Boss wave spawning system for round-based progression.
/// Spawns powerful boss enemies at milestone rounds.
/// </summary>
public class BossWaveSystem
{
    private readonly World _world;
    
    // Boss configuration
    public int BossRoundInterval { get; set; } = 5; // Boss every 5 rounds
    public float BossHealthMultiplier { get; set; } = 10f;
    public float BossDamageMultiplier { get; set; } = 3f;
    public float BossSizeMultiplier { get; set; } = 2.5f;
    
    // Pre-configured boss types
    private readonly List<BossConfig> _bossConfigs = new()
    {
        new BossConfig
        {
            Name = "Titan",
            HealthMultiplier = 15f,
            DamageMultiplier = 4f,
            Size = 3f,
            Speed = 0.6f,
            Color = new Vector4(1f, 0.2f, 0.2f, 1f), // Red
            Abilities = new[] { BossAbility.GroundSlam, BossAbility.Charge }
        },
        new BossConfig
        {
            Name = "Swarm Queen",
            HealthMultiplier = 8f,
            DamageMultiplier = 2f,
            Size = 2f,
            Speed = 0.8f,
            Color = new Vector4(0.8f, 0.2f, 0.8f, 1f), // Purple
            Abilities = new[] { BossAbility.SpawnMinions, BossAbility.AcidSpray }
        },
        new BossConfig
        {
            Name = "Siege Engine",
            HealthMultiplier = 20f,
            DamageMultiplier = 5f,
            Size = 4f,
            Speed = 0.4f,
            Color = new Vector4(0.5f, 0.5f, 0.5f, 1f), // Gray/Metal
            Abilities = new[] { BossAbility.MortarStrike, BossAbility.ShieldWall }
        },
        new BossConfig
        {
            Name = "Phantom",
            HealthMultiplier = 6f,
            DamageMultiplier = 3f,
            Size = 1.5f,
            Speed = 1.5f,
            Color = new Vector4(0.3f, 0.3f, 0.9f, 0.7f), // Translucent Blue
            Abilities = new[] { BossAbility.Teleport, BossAbility.ShadowClones }
        }
    };
    
    // Active bosses
    private readonly List<Boss> _activeBosses = new();
    
    public BossWaveSystem(World world)
    {
        _world = world;
    }
    
    /// <summary>
    /// Check if current round should spawn a boss.
    /// </summary>
    public bool ShouldSpawnBoss(int currentRound)
    {
        return currentRound > 0 && currentRound % BossRoundInterval == 0;
    }
    
    /// <summary>
    /// Spawn boss(es) for the current round.
    /// </summary>
    public List<Entity> SpawnBossWave(int currentRound, Vector3 spawnArea, float areaRadius)
    {
        var spawnedBosses = new List<Entity>();
        
        // Determine boss tier based on round
        int bossTier = currentRound / BossRoundInterval;
        int bossCount = Math.Min(bossTier, 3); // Max 3 bosses at once
        
        // Select boss type(s)
        int configIndex = (bossTier - 1) % _bossConfigs.Count;
        var bossConfig = _bossConfigs[configIndex];
        
        for (int i = 0; i < bossCount; i++)
        {
            // Calculate spawn position
            float angle = (float)(i * 2 * Math.PI / bossCount);
            Vector3 offset = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * areaRadius * 0.5f;
            Vector3 spawnPos = spawnArea + offset;
            
            // Scale stats with round
            float roundScaling = 1f + (currentRound - 1) * 0.1f;
            
            var boss = new Boss
            {
                Config = bossConfig,
                Health = 100f * bossConfig.HealthMultiplier * roundScaling,
                MaxHealth = 100f * bossConfig.HealthMultiplier * roundScaling,
                Damage = 10f * bossConfig.DamageMultiplier * roundScaling,
                Position = spawnPos,
                CurrentAbilityCooldown = 0
            };
            
            // Create ECS entity (simplified - would use actual component creation)
            var entity = _world.Create(
                new Shared.Components.Transform { Position = spawnPos, Scale = Vector3.One * bossConfig.Size },
                new Shared.Components.Health { Current = boss.Health, Max = boss.MaxHealth },
                new Shared.Components.Enemy { Tier = bossTier, IsBoss = true }
            );
            
            boss.Entity = entity;
            _activeBosses.Add(boss);
            spawnedBosses.Add(entity);
            
            Console.WriteLine($"[BossWave] Spawned {bossConfig.Name} (Tier {bossTier}) at {spawnPos} with {boss.Health} HP");
        }
        
        return spawnedBosses;
    }
    
    /// <summary>
    /// Update boss abilities and special behaviors.
    /// </summary>
    public void Update(float dt, Vector3 playerCenter)
    {
        foreach (var boss in _activeBosses)
        {
            if (!_world.IsAlive(boss.Entity)) continue;
            
            // Update ability cooldowns
            boss.CurrentAbilityCooldown -= dt;
            
            // Use ability if off cooldown
            if (boss.CurrentAbilityCooldown <= 0 && boss.Config.Abilities.Length > 0)
            {
                var ability = boss.Config.Abilities[Random.Shared.Next(boss.Config.Abilities.Length)];
                TriggerBossAbility(boss, ability, playerCenter);
                boss.CurrentAbilityCooldown = GetAbilityCooldown(ability);
            }
        }
        
        // Remove dead bosses
        _activeBosses.RemoveAll(b => !_world.IsAlive(b.Entity));
    }
    
    private void TriggerBossAbility(Boss boss, BossAbility ability, Vector3 target)
    {
        Console.WriteLine($"[BossWave] {boss.Config.Name} uses {ability}!");
        
        switch (ability)
        {
            case BossAbility.GroundSlam:
                // AOE damage around boss
                break;
            case BossAbility.Charge:
                // Rush toward target
                break;
            case BossAbility.SpawnMinions:
                // Spawn smaller enemies
                break;
            case BossAbility.AcidSpray:
                // Cone attack
                break;
            case BossAbility.MortarStrike:
                // Artillery on target position
                break;
            case BossAbility.ShieldWall:
                // Temporary invulnerability
                break;
            case BossAbility.Teleport:
                // Blink to new position
                break;
            case BossAbility.ShadowClones:
                // Create decoy copies
                break;
        }
    }
    
    private float GetAbilityCooldown(BossAbility ability)
    {
        return ability switch
        {
            BossAbility.GroundSlam => 5f,
            BossAbility.Charge => 8f,
            BossAbility.SpawnMinions => 12f,
            BossAbility.AcidSpray => 6f,
            BossAbility.MortarStrike => 10f,
            BossAbility.ShieldWall => 15f,
            BossAbility.Teleport => 4f,
            BossAbility.ShadowClones => 10f,
            _ => 5f
        };
    }
    
    public int GetActiveBossCount() => _activeBosses.Count;
    public bool HasActiveBoss() => _activeBosses.Count > 0;
}

public class Boss
{
    public Entity Entity { get; set; }
    public BossConfig Config { get; set; } = new();
    public float Health { get; set; }
    public float MaxHealth { get; set; }
    public float Damage { get; set; }
    public Vector3 Position { get; set; }
    public float CurrentAbilityCooldown { get; set; }
}

public class BossConfig
{
    public string Name { get; set; } = "Boss";
    public float HealthMultiplier { get; set; } = 10f;
    public float DamageMultiplier { get; set; } = 3f;
    public float Size { get; set; } = 2f;
    public float Speed { get; set; } = 1f;
    public Vector4 Color { get; set; } = Vector4.One;
    public BossAbility[] Abilities { get; set; } = Array.Empty<BossAbility>();
}

public enum BossAbility
{
    GroundSlam,
    Charge,
    SpawnMinions,
    AcidSpray,
    MortarStrike,
    ShieldWall,
    Teleport,
    ShadowClones
}
