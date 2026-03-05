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
        int depth = GameStateSystem.DungeonDepth;
        int effectiveLevel = Math.Max(currLevel, depth); // Use whichever is higher
        int maxEnemies = 30 + (effectiveLevel * 8); // 38 → 110 over 10 floors
        int enemyCount = _world.CountEntities(_enemyQuery);

        // Deeper floors = faster spawn rate
        float spawnInterval = Math.Max(0.15f, 0.4f - depth * 0.025f);

        if (_spawnTimer >= spawnInterval && enemyCount < maxEnemies)
        {
            SpawnEnemy(effectiveLevel);
            _spawnTimer = 0;
        }
        
        // 👑 BOSS SPAWN — ensure a boss exists on each floor!
        if (enemyCount >= 10)
        {
            bool bossAlive = false;
            var bossCheckQ = new QueryDescription().WithAll<Enemy, Health>();
            _world.Query(in bossCheckQ, (ref Enemy e, ref Health h) => {
                if (e.IsBoss && !h.IsDead) bossAlive = true;
            });
            
            if (!bossAlive)
            {
                // Find a spawn position far from players
                Vector3 bossPos = Vector3.Zero;
                var playerQ = new QueryDescription().WithAll<Player, Transform>();
                _world.Query(in playerQ, (ref Transform pt) => {
                    // Spawn boss 40u away from player
                    float angle = (float)(Random.Shared.NextDouble() * Math.PI * 2);
                    bossPos = pt.Position + new Vector3(MathF.Cos(angle) * 40f, 0, MathF.Sin(angle) * 40f);
                });
                
                if (bossPos != Vector3.Zero)
                {
                    SpawnBoss(bossPos, depth);
                }
            }
        }
        
        // 🎨 Feature #7: BOSS PHASE COLORS — visual phase transitions!
        var bossPhaseQ = new QueryDescription().WithAll<Enemy, Health, MeshRenderer, Transform>();
        _world.Query(in bossPhaseQ, (ref Enemy e, ref Health h, ref MeshRenderer mr, ref Transform t) => {
            if (!e.IsBoss || h.IsDead) return;
            float hpRatio = h.Current / h.Max;
            if (hpRatio > 0.66f) {
                // Phase 1: Red — full power
                mr.Color = new Vector4(0.9f, 0.1f, 0.1f, 1);
            } else if (hpRatio > 0.33f) {
                // Phase 2: Orange/Yellow — damaged, faster
                mr.Color = new Vector4(1.0f, 0.6f, 0.1f, 1);
                e.MoveSpeed = Math.Max(e.MoveSpeed, 4.0f); // Speed up!
            } else {
                // Phase 3: Purple ENRAGED — glowing, max speed
                float pulse = 0.7f + 0.3f * MathF.Sin(_world.CountEntities(bossPhaseQ) * 5f);
                mr.Color = new Vector4(0.8f, 0.1f, pulse, 1);
                e.MoveSpeed = Math.Max(e.MoveSpeed, 6.0f); // MAX speed!
            }
            // 🎆 Feature #21: ELITE AURA — elites glow with pulsing color!
            if (e.IsElite && !e.IsBoss && !h.IsDead) {
                float glow = 0.6f + 0.4f * MathF.Sin(_world.CountEntities(bossPhaseQ) * 3f);
                mr.Color = new Vector4(mr.Color.X * glow + 0.3f, mr.Color.Y * glow, mr.Color.Z * glow + 0.2f, 1);
            }
            
            // 🔥 Feature #32: ENEMY ENRAGE — all enemies speed up at low HP!
            if (!e.IsBoss && !h.IsDead && hpRatio < 0.30f) {
                e.MoveSpeed *= 1.5f; // 50% speed boost when wounded!
                mr.Color = new Vector4(
                    Math.Min(1.0f, mr.Color.X + 0.3f), // Red tint
                    mr.Color.Y * 0.6f,
                    mr.Color.Z * 0.6f, 1);
            }
        });
    }

    public void SpawnEnemy(int? levelOverride = null)
    {
        int currLevel = levelOverride ?? GameEngine.Instance?.CurriculumLevel ?? 0;
        int maxEnemies = 60 + (currLevel * 15); // Floor 0: 60, Floor 5: 135, Floor 10: 210
        int enemyCount = _world.CountEntities(_enemyQuery);
        if (enemyCount >= maxEnemies) return;

        // TEAM SOLDIERS — Alternate between RED and BLUE
        int teamId = enemyCount % 2;
        float mapWidth = MapCreator.Width * MapCreator.TileSize;
        float mapHeight = MapCreator.Height * MapCreator.TileSize;

        Vector3 spawnPos = new Vector3(100, 8, 100);
        bool foundDispersedSpot = false;

        // 🏠 ROOM-BASED SPAWNING: Enemies spawn ONLY on room tiles!
        bool hasRoomGrid = MapCreator.RoomGrid.GetLength(0) > 2;
        if (hasRoomGrid)
        {
            if (enemyCount == 0) Console.WriteLine($"[EnemySpawn] 🏠 Using ROOM TILE GRID spawning");
            int mapW = MapCreator.Width;
            int mapH = MapCreator.Height;
            
            for (int attempt = 0; attempt < 200; attempt++)
            {
                // Pick a random tile on the map
                int rx = Random.Shared.Next(2, mapW - 2);
                int rz = Random.Shared.Next(2, mapH - 2);
                
                // Must be a room tile AND empty floor
                if (!MapCreator.IsRoomTile(rx, rz)) continue;
                if (MapCreator.MapData[rx, rz] != 0) continue;
                
                Vector3 candidate = new Vector3(rx * MapCreator.TileSize, 8, rz * MapCreator.TileSize);
                
                // Check distance from PLAYER SPAWN ZONE (tile 9,9 — min 80 units!)
                Vector3 playerSpawnCenter = new Vector3(9 * MapCreator.TileSize, 0, 9 * MapCreator.TileSize);
                if (Vector3.Distance(new Vector3(candidate.X, 0, candidate.Z), playerSpawnCenter) < 80.0f) continue;
                
                // Check distance from current player positions (min 60 units)
                bool tooCloseToPlayer = false;
                var playerCheckQuery = new QueryDescription().WithAll<Player, Transform>();
                Vector3 candCapture = candidate;
                _world.Query(in playerCheckQuery, (ref Transform pt) =>
                {
                    if (Vector3.Distance(candCapture, pt.Position) < 60.0f) tooCloseToPlayer = true;
                });
                if (tooCloseToPlayer) continue;
                
                // Check distance from other enemies (min 8 units)
                bool tooCloseToEnemy = false;
                _world.Query(in _enemyQuery, (ref Transform et) =>
                {
                    if (Vector3.Distance(candCapture, et.Position) < 8.0f) tooCloseToEnemy = true;
                });
                if (tooCloseToEnemy) continue;
                
                spawnPos = candidate;
                foundDispersedSpot = true;
                break;
            }
        }
        else
        {
            // Fallback for non-dungeon modes: original random spawn logic
            for (int i = 0; i < 100; i++)
            {
                float spawnX = (0.1f + (float)Random.Shared.NextDouble() * 0.8f) * mapWidth;
                float spawnZ = (0.1f + (float)Random.Shared.NextDouble() * 0.8f) * mapHeight;
                var raw = new Vector3(spawnX, 8, spawnZ);
                var safe = MapCreator.GetNearestSafeSpot(raw);
                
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

        // --- DIFFICULTY SCALING — RUTHLESS! 🔥 ---
        float baseHealth = 70.0f + (level * 40.0f);   // Floor 0: 70, Floor 3: 190, Floor 10: 470
        float speedMult = 1.6f + (level * 0.2f);      // Much faster!
        float damageMult = 2.0f + (level * 0.3f);     // BRUTAL hits

        // --- ENEMY EVOLUTION — ALL 12 types with weighted distribution! ---
        EnemyType eType;
        int roll = Random.Shared.Next(0, 120); // Out of 120 for finer granularity

        // Weighted: common types get more weight, special types are rarer but scale with depth
        if (roll < 15) eType = EnemyType.Swarmer;         // 12.5%
        else if (roll < 25) eType = EnemyType.Stalker;    // 8%
        else if (roll < 35 + level) eType = EnemyType.Tank;        // ~8-16%
        else if (roll < 45 + level) eType = EnemyType.Sniper;      // ~8-16%
        else if (roll < 52 + level) eType = EnemyType.ShieldBearer; // ~6-14%
        else if (roll < 58) eType = EnemyType.Bomber;      // 5%
        else if (roll < 68) eType = EnemyType.Healer;      // 8% 💚
        else if (roll < 78) eType = EnemyType.Teleporter;  // 8% ✨
        else if (roll < 86) eType = EnemyType.Splitter;    // 7% 🔀
        else if (roll < 96) eType = EnemyType.Charger;     // 8% 🐂
        else if (roll < 106) eType = EnemyType.Summoner;   // 8% 👹
        else eType = EnemyType.Assassin;                    // ~12% 🗡️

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
                eColor = new Vector4(1, 0.2f, 0.6f, 1);     // Pink
                break;
            case EnemyType.Tank:
                eHealth = baseHealth * 4.0f;
                eScale = 2.5f;
                eSpeed = 1.5f;
                eMass = 5.0f;
                eMesh = "sphere";
                wt = new WeaponTier(WeaponType.Heavy, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 1.5f * damageMult;
                eColor = new Vector4(0.5f, 0, 0, 1);         // Dark red
                break;
            case EnemyType.Sniper:
                eHealth = baseHealth * 0.8f;
                eScale = 1.2f;
                eSpeed = 2.5f;
                wt = new WeaponTier(WeaponType.Sniper, Math.Min(5, 3 + level / 2));
                wt.DamageMultiplier = 2.0f * damageMult;
                eColor = new Vector4(0, 0.8f, 1, 1);         // Cyan
                break;
            case EnemyType.ShieldBearer:
                eHealth = baseHealth * 2.0f;
                eScale = 1.8f;
                eSpeed = 3.0f;
                eMass = 3.0f;
                wt = new WeaponTier(WeaponType.Standard, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 0.8f * damageMult;
                eColor = new Vector4(0.6f, 0.2f, 0.9f, 1);   // Purple 🛡️
                break;
            case EnemyType.Healer:
                eHealth = baseHealth * 1.2f;
                eScale = 1.4f;
                eSpeed = 3.5f;
                wt = new WeaponTier(WeaponType.Standard, 1);
                wt.DamageMultiplier = 0.5f * damageMult;      // Weak attack
                eColor = new Vector4(0.2f, 1, 0.4f, 1);       // Green 💚
                break;
            case EnemyType.Teleporter:
                eHealth = baseHealth * 0.7f;
                eScale = 1.0f;
                eSpeed = 5.0f;
                wt = new WeaponTier(WeaponType.Rapid, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 1.2f * damageMult;
                eColor = new Vector4(0, 1, 1, 1);             // Bright cyan ✨
                eMesh = "sphere";
                break;
            case EnemyType.Splitter:
                eHealth = baseHealth * 2.5f;                   // Beefy — spawns minis on death
                eScale = 2.0f;
                eSpeed = 3.0f;
                eMass = 3.0f;
                wt = new WeaponTier(WeaponType.Standard, 1);
                wt.DamageMultiplier = 0.8f * damageMult;
                eColor = new Vector4(1, 0.8f, 0.2f, 1);       // Orange-Gold 🔀
                break;
            case EnemyType.Charger:
                eHealth = baseHealth * 1.5f;
                eScale = 2.2f;
                eSpeed = 15.0f;                                // FAST charge!
                eMass = 4.0f;
                wt = new WeaponTier(WeaponType.Heavy, 1);
                wt.DamageMultiplier = 2.5f * damageMult;      // Devastating hit
                eColor = new Vector4(1, 1, 0, 1);             // Bright yellow 🐂
                eMesh = "sphere";
                break;
            case EnemyType.Summoner:
                eHealth = baseHealth * 3.0f;                   // Tough — priority target
                eScale = 2.0f;
                eSpeed = 2.0f;
                eMass = 3.0f;
                wt = new WeaponTier(WeaponType.Heavy, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 1.0f * damageMult;
                eColor = new Vector4(0.3f, 0, 0.5f, 1);       // Dark purple 👹
                break;
            case EnemyType.Assassin:
                eHealth = baseHealth * 0.4f;                   // Glass cannon
                eScale = 0.9f;
                eSpeed = 10.0f;                                // Very fast
                wt = new WeaponTier(WeaponType.Rapid, Math.Min(5, 3 + level / 2));
                wt.DamageMultiplier = 3.0f * damageMult;      // DEADLY
                eColor = new Vector4(0.3f, 0, 0, 1);          // Dark blood red 🗡️
                break;
            default: // Stalker
                eHealth = baseHealth * 1.0f;
                eScale = 1.5f;
                eSpeed = 4.0f;
                wt = new WeaponTier(WeaponType.Standard, Math.Min(5, 2 + level / 2));
                wt.DamageMultiplier = 1.0f * damageMult;
                eColor = new Vector4(1, 0.5f, 0, 1);          // Orange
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
            new Construction(new Vector3(eScale), 0.5f) // Slow spawn-in (4 seconds to fully appear!)
            // No Dormant — enemies always visible and active in dungeon!
        );

        // 💀 ELITE AFFIX ROLL — 15% chance for Diablo-style champion!
        if (Random.Shared.NextDouble() < 0.15 && !eType.ToString().Contains("Swarmer"))
        {
            EliteAffix[] affixes = { EliteAffix.Molten, EliteAffix.Frozen, EliteAffix.Berserker, 
                                     EliteAffix.Vampiric, EliteAffix.Shielded, EliteAffix.Arcane };
            var affix = affixes[Random.Shared.Next(affixes.Length)];
            
            ref var enemy = ref _world.Get<Enemy>(entity);
            enemy.Affix = affix;
            
            // Elite gets 2x HP
            ref var hp = ref _world.Get<Health>(entity);
            hp.Max *= 2.0f;
            hp.Current = hp.Max;
            
            // Elite color glow
            Vector4 affixColor = affix switch {
                EliteAffix.Molten    => new Vector4(1.0f, 0.4f, 0.0f, 1),  // Orange
                EliteAffix.Frozen    => new Vector4(0.3f, 0.6f, 1.0f, 1),  // Blue
                EliteAffix.Berserker => new Vector4(1.0f, 0.1f, 0.1f, 1),  // Red
                EliteAffix.Vampiric  => new Vector4(0.2f, 1.0f, 0.3f, 1),  // Green
                EliteAffix.Shielded  => new Vector4(1.0f, 1.0f, 1.0f, 1),  // White
                EliteAffix.Arcane    => new Vector4(0.7f, 0.2f, 1.0f, 1),  // Purple
                _ => eColor
            };
            ref var mesh = ref _world.Get<MeshRenderer>(entity);
            mesh.Color = affixColor;
            
            // Elite scale boost
            ref var t = ref _world.Get<Transform>(entity);
            t.Scale *= 1.3f;
            
            // Elite label
            _world.Create(
                new Transform(spawnPos + Vector3.UnitY * 5.0f),
                new FloatingText($"💀 ELITE {affix}!", spawnPos + Vector3.UnitY * 5.0f, affixColor, 3.0f),
                new Floating(spawnPos.Y + 5.0f, 0.3f, 1.5f, 0.3f)
            );
        }

        string teamName = teamId == 0 ? "RED" : "BLUE";
        int gridX = (int)(spawnPos.X / MapCreator.TileSize);
        int gridZ = (int)(spawnPos.Z / MapCreator.TileSize);
        bool isRoom = MapCreator.IsRoomTile(gridX, gridZ);
        Console.WriteLine($"[EnemySpawn] Spawned {teamName} {eType} at ({gridX},{gridZ}) Room={isRoom}");
    }

    /// <summary>Spawn a BOSS enemy at a specific position. Called once per floor from DungeonMapCreator.</summary>
    public void SpawnBoss(Vector3 position, int floorLevel)
    {
        float bossHealth = 200.0f + floorLevel * 100.0f; // Floor 1: 300, Floor 5: 700, Floor 10: 1200
        float bossScale = 4.0f + floorLevel * 0.3f;     // Growing bigger per floor
        float bossSpeed = 2.0f + floorLevel * 0.2f;
        float bossMass = 10.0f;
        int weaponTier = Math.Min(5, 2 + floorLevel / 2);
        
        string[] bossNames = { "Void Overlord", "Abyssal Titan", "Shadow Monarch", "Nether Colossus", "Phantom Warlord" };
        string bossName = bossNames[floorLevel % bossNames.Length];

        var entity = _world.Create(
            new Transform(position) { Scale = Vector3.One * bossScale },
            new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.1f, 0.1f, 1) }, // Deep crimson
            new RigidBody(BodyType.Dynamic, bossMass),
            new Collider(ColliderType.Sphere, new Vector3(bossScale)),
            new Enemy(EnemyType.Tank) { MoveSpeed = bossSpeed, IsBoss = true, Tier = floorLevel + 1 },
            new Faction(FactionType.Enemy),
            new Health(bossHealth),
            new WeaponTier(WeaponType.Heavy, weaponTier) { DamageMultiplier = 2.0f + floorLevel * 0.5f },
            new AIBehavior(),
            new AIPath(position),
            new VFXComponent(new Vector4(1, 0.3f, 0, 1)), // Fire aura
            new Construction(new Vector3(bossScale), 1.0f)
        );

        Console.WriteLine($"[BOSS] 👑 {bossName} spawned! HP={bossHealth:F0}, Scale={bossScale:F1}, Floor {floorLevel}");
    }
}
