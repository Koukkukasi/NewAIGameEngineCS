using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;
using TankGame;

namespace TankGame.Systems;

/// <summary>
/// Turret rotation, firing, projectile spawning, and hit detection.
/// </summary>
public class TankCombatSystem : ISystem
{
    private readonly World _world;

    public TankCombatSystem(World world) => _world = world;

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        var tankQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();

        _world.Query(in tankQuery, (Entity e, ref TankComponent tank, ref Transform transform, ref Health health, ref Faction faction) =>
        {
            if (health.IsDead || tank.IsDestroyed) return;

            if (tank.ReloadTimer > 0)
                tank.ReloadTimer -= dt;

            if (tank.TargetTank == Entity.Null) return;
            if (!_world.IsAlive(tank.TargetTank)) { tank.TargetTank = Entity.Null; return; }
            if (!_world.Has<Transform>(tank.TargetTank) || !_world.Has<Health>(tank.TargetTank))
            { tank.TargetTank = Entity.Null; return; }

            var targetHealth = _world.Get<Health>(tank.TargetTank);
            if (targetHealth.IsDead) { tank.TargetTank = Entity.Null; return; }

            var targetPos = _world.Get<Transform>(tank.TargetTank).Position;
            Vector3 toTarget = targetPos - transform.Position;
            toTarget.Y = 0;
            float range = toTarget.Length();
            if (range < 1f) return;

            // Turret rotation
            float targetYaw = MathF.Atan2(toTarget.X, toTarget.Z);

            if (tank.Type == TankType.StuGIII || tank.Type == TankType.Flak88 || tank.Type == TankType.QF17Pdr
                || tank.IsScout || tank.IsInfantry)
            {
                // Fixed-mount weapons: snap aim to target (MGs, hull guns)
                tank.TurretYaw = targetYaw;
            }
            else
            {
                float yawDiff = targetYaw - tank.TurretYaw;
                while (yawDiff > MathF.PI) yawDiff -= 2f * MathF.PI;
                while (yawDiff < -MathF.PI) yawDiff += 2f * MathF.PI;
                float maxTurn = tank.TurretTurnRate * dt;
                tank.TurretYaw += MathF.Min(MathF.Abs(yawDiff), maxTurn) * MathF.Sign(yawDiff);
            }

            // Firing
            if (range <= tank.GunRange && tank.ReloadTimer <= 0)
            {
                float aimError = targetYaw - tank.TurretYaw;
                while (aimError > MathF.PI) aimError -= 2f * MathF.PI;
                while (aimError < -MathF.PI) aimError += 2f * MathF.PI;
                if (MathF.Abs(aimError) > 0.26f) return; // ~15° tolerance

                tank.ReloadTimer = tank.ReloadTime;

                Vector3 fireDir = Vector3.Normalize(toTarget);
                Vector3 muzzlePos = transform.Position + fireDir * 5.0f + new Vector3(0, 2.5f, 0);
                Vector3 aimPoint = targetPos + new Vector3(0, 2f, 0);
                
                // Accuracy based on tactical state
                float accuracy = tank.TacState switch
                {
                    TacticalState.Halted   => 1.0f,   // Perfect accuracy
                    TacticalState.Engaging => 0.95f,   // Near-perfect
                    TacticalState.Flanking => 0.5f,    // Poor — firing on the move
                    TacticalState.Advancing => 0.6f,   // Moderate penalty
                    _ => 0.7f
                };
                
                // Apply spread based on accuracy (lower accuracy = more random spread)
                float spread = (1.0f - accuracy) * 15f; // Max 15 units of spread
                var rnd = new Random();
                aimPoint += new Vector3(
                    (float)(rnd.NextDouble() * 2 - 1) * spread,
                    (float)(rnd.NextDouble() * 2 - 1) * spread * 0.3f,
                    (float)(rnd.NextDouble() * 2 - 1) * spread);
                
                Vector3 velocity = Vector3.Normalize(aimPoint - muzzlePos) * 3000f;

                // VFX: signal muzzle flash
                tank.JustFired = true;
                tank.MuzzleWorldPos = muzzlePos;
                tank.FireDirection = fireDir;

                // === SHELL PROJECTILE — bright hot tracer (scaled for overhead camera) ===
                _world.Create(
                    new Transform(muzzlePos) { Scale = new Vector3(8.0f, 8.0f, 20.0f) },
                    new MeshRenderer("cube") { Color = new Vector4(1.0f, 0.85f, 0.3f, 1.0f), ShaderId = "unlit" },
                    new Projectile(0, e.Id, faction.Type, tank.GunDamage, false, velocity, 2.0f),
                    new ProjectileTrail(new Vector4(1.0f, 0.6f, 0.2f, 0.8f), 2.0f),
                    new Lifetime(5.0f)
                );
            }
        });

        // Process hits
        ProcessProjectileHits(dt);
    }

    private void ProcessProjectileHits(float dt)
    {
        var projQuery = new QueryDescription().WithAll<Projectile, Transform>();
        var tankQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();

        // ═══ PHASE 1: Build spatial hash of all living tanks ═══
        var tankPositions = new System.Collections.Generic.List<Vector3>();
        var tankEntities = new System.Collections.Generic.List<Entity>();
        float maxHitRadius = 4.5f; // Slightly above the largest hit radius (Tiger = 4.0)

        _world.Query(in tankQuery, (Entity te, ref TankComponent tank, ref Transform tt, ref Health th, ref Faction _) =>
        {
            if (tank.IsDestroyed || th.IsDead) return;
            tankPositions.Add(tt.Position);
            tankEntities.Add(te);
        });

        // Build spatial hash with cell size matching engagement range
        var spatialHash = new Engine.Performance.SimdSpatialHash(maxHitRadius * 2f);
        for (int i = 0; i < tankPositions.Count; i++)
            spatialHash.Insert(i, tankPositions[i]);

        // Collect projectiles
        var projectiles = new System.Collections.Generic.List<(Entity entity, Projectile proj, Vector3 pos)>();
        _world.Query(in projQuery, (Entity e, ref Projectile proj, ref Transform t) =>
        {
            projectiles.Add((e, proj, t.Position));
        });

        // ═══ PHASE 2: Per-projectile spatial query ═══
        var nearbyIndices = new System.Collections.Generic.List<int>();
        var positionsSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(tankPositions);

        foreach (var (projEntity, proj, projPos) in projectiles)
        {
            if (!_world.IsAlive(projEntity)) continue;

            // === GROUND IMPACT — missed shots hit the terrain ===
            float terrainH = TerrainHeightmap.GetHeight(projPos.X, projPos.Z);
            if (projPos.Y < terrainH + 0.3f)
            {
                SpawnGroundImpact(projPos);
                if (_world.IsAlive(projEntity))
                    _world.Destroy(projEntity);
                continue;
            }

            // === OBSTACLE COLLISION — bullets blocked by buildings, ridges, wrecks ===
            if (BattlefieldObstacles.HitsObstacle(projPos))
            {
                SpawnGroundImpact(projPos); // Ricochet/impact VFX
                if (_world.IsAlive(projEntity))
                    _world.Destroy(projEntity);
                continue;
            }

            // Spatial hash query: only check tanks near the projectile
            spatialHash.QueryRadius(projPos, maxHitRadius, nearbyIndices, positionsSpan);

            foreach (int idx in nearbyIndices)
            {
                if (!_world.IsAlive(projEntity)) break;
                Entity te = tankEntities[idx];
                if (!_world.IsAlive(te)) continue;

                ref var tank = ref _world.Get<TankComponent>(te);
                ref var tt = ref _world.Get<Transform>(te);
                ref var th = ref _world.Get<Health>(te);
                ref var tf = ref _world.Get<Faction>(te);

                if (tank.IsDestroyed || th.IsDead) continue;
                if (tf.Type == proj.Faction) continue; // No friendly fire

                // XZ distance only — ignore Y so shells at flight height still hit ground targets
                float dXZ = MathF.Sqrt((projPos.X - tt.Position.X) * (projPos.X - tt.Position.X) +
                                       (projPos.Z - tt.Position.Z) * (projPos.Z - tt.Position.Z));
                float hitRadius = GetHitRadius(tank.Type);
                if (dXZ < hitRadius)
                {
                    // === FLANKING ARMOR ===
                    // Get tank's forward direction from rotation
                    var rot = tt.Rotation;
                    float tankYaw = MathF.Atan2(2f * (rot.W * rot.Y + rot.X * rot.Z),
                                                1f - 2f * (rot.Y * rot.Y + rot.X * rot.X));
                    Vector3 tankForward = new Vector3(MathF.Sin(tankYaw), 0, MathF.Cos(tankYaw));

                    // Projectile incoming direction (from projectile to tank)
                    Vector3 hitDir = Vector3.Normalize(tt.Position - projPos);
                    hitDir.Y = 0;
                    if (hitDir.Length() < 0.01f) hitDir = tankForward;
                    hitDir = Vector3.Normalize(hitDir);

                    // Dot product: 1.0 = head-on (front), -1.0 = from behind (rear)
                    float dot = Vector3.Dot(tankForward, hitDir);
                    
                    float armor;
                    string hitZone;
                    if (dot > 0.7f)       { armor = tank.ArmorFront; hitZone = "FRONT"; }   // Narrow front arc (~45°)
                    else if (dot > -0.3f) { armor = tank.ArmorSide;  hitZone = "SIDE"; }    // Wide side arc
                    else                  { armor = tank.ArmorSide * 0.4f; hitZone = "REAR"; } // Rear = very weak

                    float penChance = MathF.Min(proj.Damage / (armor + 1f), 1.0f);
                    // Minimum 20% damage even on bounces to prevent stalemates
                    penChance = MathF.Max(penChance, 0.2f);
                    float damage = proj.Damage * penChance;
                    th.Current -= damage;

                    // === IMPACT EXPLOSION ===
                    SpawnHitExplosion(projPos, hitDir, tankForward, penChance);

                    // === BATTLE LOG — combat events ===
                    string victimTypeName = GetTankName(tank.Type);
                    if (penChance < 0.35f)
                        BattleLog.Add($"RICOCHET off {victimTypeName} ({hitZone})", BattleLogType.Hit);
                    else if (penChance > 0.7f)
                        BattleLog.Add($"PENETRATION on {victimTypeName} ({hitZone}) -{(int)damage}HP", BattleLogType.Critical);
                    else
                        BattleLog.Add($"HIT on {victimTypeName} ({hitZone}) -{(int)damage}HP", BattleLogType.Hit);

                    // === FLOATING DAMAGE NUMBER ===
                    _world.Create(
                        new FloatingText($"-{(int)damage}", tt.Position + new Vector3(0, 15f, 0),
                            penChance < 0.5f ? new Vector4(0.8f, 0.8f, 0.2f, 1f) : new Vector4(1f, 0.3f, 0.2f, 1f), 1.5f)
                    );

                    if (th.IsDead)
                    {
                        tank.IsDestroyed = true;

                        // Camera shake on kill
                        BattleState.ShakeIntensity = MathF.Max(BattleState.ShakeIntensity, 3f);
                        BattleState.ShakeTimer = MathF.Max(BattleState.ShakeTimer, 0.4f);

                        // Find killer tank type for kill feed
                        string killerName = "UNKNOWN";
                        int shooterId = proj.OwnerEntityId;
                        var shooterQuery = new QueryDescription().WithAll<TankComponent>();
                        _world.Query(in shooterQuery, (Entity se, ref TankComponent sTank) =>
                        {
                            if (se.Id == shooterId)
                            {
                                sTank.KillCount++;
                                killerName = GetTankName(sTank.Type);
                            }
                        });

                        string victimName = GetTankName(tank.Type);
                        string factionIcon = tf.Type == FactionType.Red ? "🔴" : "🔵";

                        // Log to kill feed + battle log
                        BattleState.AddKill($"{killerName} ▸ {victimName}");
                        BattleLog.Add($"{killerName} DESTROYED {victimName}!", BattleLogType.Sunk);
                        Console.WriteLine($"[KILL] 💀 {killerName} destroyed {victimName} ({hitZone} hit)");
                    }

                    if (_world.IsAlive(projEntity))
                        _world.Destroy(projEntity);
                }
            }
        }
    }

    /// <summary>Spawn hit explosion VFX — fireball, sparks, and smoke</summary>
    private void SpawnHitExplosion(Vector3 hitPoint, Vector3 hitDir, Vector3 tankForward, float penChance)
    {
        var rnd = new Random();

        // === FLASH — bright burst (scaled for overhead camera) ===
        _world.Create(
            new Transform(hitPoint) { Scale = new Vector3(12f) },
            new MeshRenderer("sphere") { Color = new Vector4(1f, 0.95f, 0.7f, 1f), ShaderId = "unlit" },
            new Particle(Vector3.Zero, new Vector4(1f, 0.8f, 0.4f, 0.9f), 0.12f, 0f),
            new Lifetime(0.1f)
        );

        // === FIREBALL — orange explosion sphere ===
        _world.Create(
            new Transform(hitPoint + new Vector3(0, 0.5f, 0)) { Scale = new Vector3(8f) },
            new MeshRenderer("sphere") { Color = new Vector4(1f, 0.55f, 0.1f, 0.95f), ShaderId = "unlit" },
            new Particle(new Vector3(0, 2f, 0), new Vector4(0.4f, 0.15f, 0.05f, 0.8f), 0.3f, -1f),
            new Lifetime(0.3f)
        );

        // === SMOKE PUFF — dark smoke rising ===
        _world.Create(
            new Transform(hitPoint + new Vector3(0, 1f, 0)) { Scale = new Vector3(6f) },
            new MeshRenderer("sphere") { Color = new Vector4(0.3f, 0.28f, 0.25f, 0.6f), ShaderId = "unlit" },
            new Particle(new Vector3(0, 4f, 0), new Vector4(0.2f, 0.18f, 0.15f, 0.5f), 0.8f, -1.5f),
            new Lifetime(0.8f)
        );

        // === SPARKS — hot metal fragments ===
        int sparkCount = penChance < 0.5f ? 8 : 5;
        for (int sp = 0; sp < sparkCount; sp++)
        {
            Vector3 sparkDir = penChance < 0.5f
                ? Vector3.Reflect(-hitDir, tankForward)
                : -hitDir;
            Vector3 sparkVel = sparkDir * (8f + (float)rnd.NextDouble() * 18f)
                + new Vector3(
                    (float)(rnd.NextDouble() * 2 - 1) * 8f,
                    4f + (float)rnd.NextDouble() * 10f,
                    (float)(rnd.NextDouble() * 2 - 1) * 8f);
            float brightness = 0.7f + (float)rnd.NextDouble() * 0.3f;
            _world.Create(
                new Transform(hitPoint) { Scale = new Vector3(0.8f + (float)rnd.NextDouble() * 0.7f) },
                new MeshRenderer("cube") { Color = new Vector4(1f, brightness * 0.8f, brightness * 0.3f, 1f), ShaderId = "unlit" },
                new Particle(sparkVel, new Vector4(1f, 0.4f, 0.1f, 0.9f), 0.3f, 15f),
                new Lifetime(0.15f + (float)rnd.NextDouble() * 0.2f)
            );
        }

        // === RICOCHET — bright spark shower when shell bounces off heavy armor ===
        if (penChance < 0.35f)
        {
            // Ricochet flash
            _world.Create(
                new Transform(hitPoint) { Scale = new Vector3(10f) },
                new MeshRenderer("sphere") { Color = new Vector4(1f, 1f, 0.9f, 0.85f), ShaderId = "unlit" },
                new Particle(Vector3.Zero, new Vector4(1f, 1f, 0.9f, 0.0f), 0.08f, 0f),
                new Lifetime(0.08f)
            );

            // Reflected sparks
            Vector3 reflectDir = Vector3.Reflect(-hitDir, tankForward);
            for (int r = 0; r < 8; r++)
            {
                float angle = (float)rnd.NextDouble() * MathF.PI * 2f;
                float spread = 4f + (float)rnd.NextDouble() * 8f;
                Vector3 ricochetVel = reflectDir * (8f + (float)rnd.NextDouble() * 16f)
                    + new Vector3(MathF.Cos(angle) * spread, 2f + (float)rnd.NextDouble() * 6f, MathF.Sin(angle) * spread);

                float w = 0.85f + (float)rnd.NextDouble() * 0.15f;
                _world.Create(
                    new Transform(hitPoint) { Scale = new Vector3(0.5f + (float)rnd.NextDouble() * 0.3f) },
                    new MeshRenderer("cube") { Color = new Vector4(1f, w, w * 0.6f, 1f), ShaderId = "unlit" },
                    new Particle(ricochetVel, new Vector4(1f, 0.8f, 0.4f, 0.0f), 0.2f, 16f),
                    new Lifetime(0.1f + (float)rnd.NextDouble() * 0.12f)
                );
            }
        }

        // === PENETRATION — internal glow + smoke when shell punches through ===
        if (penChance > 0.7f)
        {
            // Internal orange glow
            _world.Create(
                new Transform(hitPoint + hitDir * 0.3f) { Scale = new Vector3(8f) },
                new MeshRenderer("sphere") { Color = new Vector4(1f, 0.4f, 0.05f, 0.8f), ShaderId = "unlit" },
                new Particle(new Vector3(0, 0.8f, 0), new Vector4(0.6f, 0.15f, 0.02f, 0.0f), 0.8f, 0f),
                new Lifetime(0.7f)
            );

            // Dark smoke from internal fire
            for (int s = 0; s < 3; s++)
            {
                Vector3 smokeVel = new Vector3(
                    (float)(rnd.NextDouble() * 2 - 1) * 1f,
                    4f + (float)rnd.NextDouble() * 5f,
                    (float)(rnd.NextDouble() * 2 - 1) * 1f);

                float dark = 0.1f + (float)rnd.NextDouble() * 0.1f;
                _world.Create(
                    new Transform(hitPoint + new Vector3(0, 0.5f, 0)) { Scale = new Vector3(4f + (float)rnd.NextDouble() * 4f) },
                    new MeshRenderer("sphere") { Color = new Vector4(dark, dark * 0.8f, dark * 0.5f, 0.7f), ShaderId = "unlit" },
                    new Particle(smokeVel, new Vector4(0.12f, 0.1f, 0.07f, 0.0f), 2.0f, -0.5f),
                    new Lifetime(1.5f + (float)rnd.NextDouble() * 0.8f)
                );
            }
        }
    }

    /// <summary>Spawn ground impact VFX — dirt splash when shell misses</summary>
    private void SpawnGroundImpact(Vector3 impactPos)
    {
        var rnd = new Random();
        float groundH = TerrainHeightmap.GetHeight(impactPos.X, impactPos.Z);
        Vector3 groundPos = new Vector3(impactPos.X, groundH + 0.2f, impactPos.Z);

        // === DIRT FLASH — brief brown burst (scaled for overhead camera) ===
        _world.Create(
            new Transform(groundPos) { Scale = new Vector3(6f) },
            new MeshRenderer("sphere") { Color = new Vector4(0.6f, 0.45f, 0.2f, 0.9f), ShaderId = "unlit" },
            new Particle(Vector3.Zero, new Vector4(0.5f, 0.35f, 0.15f, 0.8f), 0.15f, 0f),
            new Lifetime(0.12f)
        );

        // === DIRT CHUNKS — flying debris ===
        for (int i = 0; i < 8; i++)
        {
            float angle = (float)rnd.NextDouble() * MathF.PI * 2f;
            float speed = 5f + (float)rnd.NextDouble() * 12f;
            Vector3 debrisVel = new Vector3(
                MathF.Cos(angle) * speed,
                6f + (float)rnd.NextDouble() * 10f,
                MathF.Sin(angle) * speed);
            float brown = 0.3f + (float)rnd.NextDouble() * 0.3f;
            _world.Create(
                new Transform(groundPos) { Scale = new Vector3(1.0f + (float)rnd.NextDouble() * 1.0f) },
                new MeshRenderer("cube") { Color = new Vector4(brown, brown * 0.7f, brown * 0.3f, 1f), ShaderId = "unlit" },
                new Particle(debrisVel, new Vector4(brown * 0.5f, brown * 0.35f, brown * 0.15f, 0.8f), 0.4f, 20f),
                new Lifetime(0.3f + (float)rnd.NextDouble() * 0.2f)
            );
        }

        // === DUST CLOUD — lingering dust ===
        _world.Create(
            new Transform(groundPos + new Vector3(0, 0.5f, 0)) { Scale = new Vector3(8f) },
            new MeshRenderer("sphere") { Color = new Vector4(0.55f, 0.45f, 0.3f, 0.4f), ShaderId = "unlit" },
            new Particle(new Vector3(0, 2f, 0), new Vector4(0.4f, 0.35f, 0.25f, 0.3f), 1.2f, -0.5f),
            new Lifetime(1.0f)
        );
    }

    private static string GetTankName(TankType type) => type switch
    {
        TankType.TigerI    => "TIGER I",
        TankType.Panther   => "PANTHER",
        TankType.PanzerIV  => "PZ IV",
        TankType.PanzerIII => "PZ III",
        TankType.StuGIII   => "STUG III",
        TankType.Flak88    => "88mm",
        TankType.Churchill => "CHURCH",
        TankType.T34_85    => "T-34/85",
        TankType.Sherman   => "SHERMAN",
        TankType.Firefly   => "FIREFLY",
        TankType.Cromwell  => "CROMWELL",
        TankType.QF17Pdr   => "17-PDR",
        _ => "TANK"
    };

    /// <summary>Hit radius — half the tank body diagonal (width×length) to prevent tunneling</summary>
    private static float GetHitRadius(TankType type) => type switch
    {
        TankType.TigerI    => 4.0f,  // Collider 4×8, large heavy tank
        TankType.Panther   => 3.8f,  // Long hull
        TankType.PanzerIV  => 3.5f,  // Medium
        TankType.PanzerIII => 3.2f,  // Smaller medium
        TankType.StuGIII   => 3.5f,  // Low profile but long
        TankType.Churchill => 3.8f,  // Heavy, long hull
        TankType.T34_85    => 3.5f,  // Medium
        TankType.Sherman   => 3.3f,  // Medium
        TankType.Firefly   => 3.3f,  // Sherman variant
        TankType.Cromwell  => 3.5f,  // Fast cruiser
        _                  => 3.3f
    };
}
