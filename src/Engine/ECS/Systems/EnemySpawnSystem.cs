using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Services;

namespace Engine.ECS.Systems;

/// <summary>
/// Handles enemy spawning logic — wave management, difficulty scaling, and team distribution.
/// Extracted from GameLogicSystem to reduce monolith complexity.
/// </summary>
public class EnemySpawnSystem : ISystem
{
    private readonly World _world;
    private float _spawnTimer;
    private readonly QueryDescription _enemyQuery = new QueryDescription().WithAll<Enemy, Transform, RigidBody>();

    public EnemySpawnSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        // Skip when auto-respawn is disabled (e.g., Tank/Maritime mode)
        if (GameEngine.Instance == null || GameEngine.Instance.DisableAutoRespawn) return;

        _spawnTimer += dt;

        int currLevel = GameEngine.Instance.CurriculumLevel;
        int maxEnemies = 50 + (currLevel * 10);
        int enemyCount = _world.CountEntities(_enemyQuery);

        if (_spawnTimer >= 0.4f && enemyCount < maxEnemies)
        {
            SpawnEnemy(currLevel);
            _spawnTimer = 0;
        }
    }

    public void SpawnEnemy(int? levelOverride = null)
    {
        int currLevel = levelOverride ?? GameEngine.Instance?.CurriculumLevel ?? 0;
        int maxEnemies = 50 + (currLevel * 10);
        int enemyCount = _world.CountEntities(_enemyQuery);
        if (enemyCount >= maxEnemies) return;

        // TEAM SOLDIERS — Alternate between RED and BLUE
        int teamId = enemyCount % 2;
        float mapWidth = MapCreator.Width * MapCreator.TileSize;
        float mapHeight = MapCreator.Height * MapCreator.TileSize;

        Vector3 spawnPos = new Vector3(100, 8, 100);
        bool foundDispersedSpot = false;

        for (int i = 0; i < 100; i++)
        {
            // Spawn on team's side: RED on left (0-40%), BLUE on right (60-100%)
            float xMin = teamId == 0 ? 0.1f : 0.6f;
            float xMax = teamId == 0 ? 0.4f : 0.9f;
            float spawnX = (xMin + (float)Random.Shared.NextDouble() * (xMax - xMin)) * mapWidth;
            float spawnZ = (0.1f + (float)Random.Shared.NextDouble() * 0.8f) * mapHeight;

            var raw = new Vector3(spawnX, 8, spawnZ);
            var safe = MapCreator.GetNearestSafeSpot(raw);

            // Dispersion Check
            bool tooClose = false;
            float distToP1 = Vector3.Distance(safe, MapCreator.P1Start);
            float distToP2 = Vector3.Distance(safe, MapCreator.P2Start);
            if (distToP1 < 50.0f || distToP2 < 50.0f) tooClose = true;

            if (!tooClose)
            {
                _world.Query(in _enemyQuery, (ref Transform et) =>
                {
                    if (Vector3.Distance(safe, et.Position) < 25.0f) tooClose = true;
                });
            }

            if (!tooClose)
            {
                int tx = (int)(safe.X / MapCreator.TileSize);
                int tz = (int)(safe.Z / MapCreator.TileSize);
                if (MapCreator.MapData != null && tx >= 0 && tx < MapCreator.Width && tz >= 0 && tz < MapCreator.Height)
                    if (MapCreator.MapData[tx, tz] == 0) { spawnPos = safe; foundDispersedSpot = true; break; }
            }
        }

        if (!foundDispersedSpot) return;

        var randomRot = Quaternion.CreateFromYawPitchRoll(
            (float)Random.Shared.NextDouble() * 6f,
            (float)Random.Shared.NextDouble() * 6f, 0);
        Vector3 tumbleSpeed = new Vector3(
            (float)Random.Shared.NextDouble() - 0.5f,
            (float)Random.Shared.NextDouble() - 0.5f,
            (float)Random.Shared.NextDouble() - 0.5f) * 5.0f;

        int level = currLevel;
        if (Random.Shared.NextDouble() < 0.05)
            Console.WriteLine($"[EnemySpawn] Spawning Enemy at Curriculum Level: {level}");

        // --- DIFFICULTY SCALING ---
        float baseHealth = 10.0f + (level * 10.0f);
        float speedMult = 1.0f + (level * 0.1f);
        float damageMult = 1.0f + (level * 0.15f);

        // --- ENEMY EVOLUTION ---
        EnemyType eType = EnemyType.Stalker;
        int roll = Random.Shared.Next(0, 100);

        if (level == 0)
        {
            eType = roll < 60 ? EnemyType.Swarmer : EnemyType.Stalker;
        }
        else if (level >= 3)
        {
            if (roll < 30) eType = EnemyType.Swarmer;
            else if (roll < 55) eType = EnemyType.Stalker;
            else if (roll < 80) eType = EnemyType.Sniper;
            else eType = EnemyType.Tank;
        }
        else
        {
            eType = (EnemyType)Random.Shared.Next(0, 4);
        }

        Vector4 eColor = new Vector4(1, 0.5f, 0, 1);
        float eScale = 1.0f;
        float eHealth = baseHealth;
        float eSpeed = 4.0f;
        float eMass = 1.0f;
        string eMesh = "cube";
        WeaponTier wt = new WeaponTier(WeaponType.Standard, 1);

        switch (eType)
        {
            case EnemyType.Swarmer:
                eHealth = baseHealth * 0.5f;
                eScale = 0.8f;
                eSpeed = 8.0f;
                wt = new WeaponTier(WeaponType.Rapid, 1);
                wt.DamageMultiplier = 0.5f * damageMult;
                eColor = new Vector4(1, 0.2f, 0.6f, 1);
                break;
            case EnemyType.Tank:
                eHealth = baseHealth * 4.0f;
                eScale = 2.5f;
                eSpeed = 1.5f;
                eMass = 5.0f;
                eMesh = "sphere";
                wt = new WeaponTier(WeaponType.Heavy, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 1.5f * damageMult;
                eColor = new Vector4(0.5f, 0, 0, 1);
                break;
            case EnemyType.Sniper:
                eHealth = baseHealth * 0.8f;
                eScale = 1.2f;
                eSpeed = 2.5f;
                wt = new WeaponTier(WeaponType.Sniper, Math.Min(5, 3 + level / 2));
                wt.DamageMultiplier = 2.0f * damageMult;
                eColor = new Vector4(0, 0.8f, 1, 1);
                break;
            default: // Stalker
                eHealth = baseHealth * 1.0f;
                eScale = 1.5f;
                eSpeed = 4.0f;
                wt = new WeaponTier(WeaponType.Standard, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 1.0f * damageMult;
                break;
        }

        // Apply team color tint
        Vector4 teamTint = teamId == 0
            ? new Vector4(1.5f, 0.5f, 0.5f, 1)
            : new Vector4(0.5f, 0.5f, 1.5f, 1);
        eColor = new Vector4(eColor.X * teamTint.X, eColor.Y * teamTint.Y, eColor.Z * teamTint.Z, 1);

        var entity = _world.Create(
            new Transform(spawnPos) { Rotation = randomRot, Scale = Vector3.One * eScale },
            new MeshRenderer(eMesh) { Color = eColor },
            new RigidBody(BodyType.Dynamic, eMass) { InitialAngularVelocity = tumbleSpeed },
            new Collider(eMesh == "sphere" ? ColliderType.Sphere : ColliderType.Box, new Vector3(eScale)),
            new Enemy(eType) { MoveSpeed = eSpeed * speedMult, TeamId = teamId },
            new Faction(FactionType.Enemy),
            new Health(eHealth + (level * 5.0f)),
            wt,
            new AIBehavior(),
            new AIPath(spawnPos),
            new Construction(new Vector3(eScale), 2.0f),
            new Dormant(15.0f,
                (int)(spawnPos.X / MapCreator.TileSize) * 1000 +
                (int)(spawnPos.Z / MapCreator.TileSize))
        );

        string teamName = teamId == 0 ? "RED" : "BLUE";
        Console.WriteLine($"[EnemySpawn] Spawned {teamName} {eType} at {spawnPos} (HP: {eHealth})");
    }
}
