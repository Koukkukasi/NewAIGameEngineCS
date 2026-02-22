using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace TankGame.Systems;

/// <summary>
/// Tank AI: fire-and-maneuver, flanking, bounding overwatch.
/// Scout vehicles (Kübelwagen / Willys Jeep) race ahead to spot enemies.
/// Tanks only acquire targets that have been spotted by their faction's scouts.
/// Each tank has its own decision rhythm based on personality.
/// </summary>
public class TankAISystem : ISystem
{
    private readonly World _world;
    private readonly Random _rnd = new();
    private readonly Engine.AI.MLInference _ml;
    private bool _modelLoaded;
    private const string TankModelName = "tank_tactics";
    private float _reconRefreshTimer = 0f;
    private float _diagTimer = 0f;

    public TankAISystem(World world)
    {
        _world = world;
        _ml = Engine.AI.MLInference.Instance;
        
        // Try to load a trained ONNX model for tactical decisions
        string modelPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "models", "tank_tactics.onnx");
        _modelLoaded = _ml.LoadModel(TankModelName, modelPath);
    }

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        // ═══ PHASE 0: RECON REFRESH — scouts re-scan every 0.5s ═══
        _reconRefreshTimer += dt;
        if (_reconRefreshTimer >= 0.5f)
        {
            _reconRefreshTimer = 0f;
            BattleState.ClearSpottedOnly();
            RunScoutRecon();
        }

        // ═══ PHASE 1: TANK AI DECISIONS ═══
        var tankQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction, AIBehavior>();

        // ═══ DIAGNOSTIC: every 5 seconds log tank positions ═══
        _diagTimer += dt;
        if (_diagTimer >= 5f)
        {
            _diagTimer = 0f;
            int axisCount = 0, alliedCount = 0;
            float axisAvgZ = 0, alliedAvgZ = 0;
            string axisStates = "", alliedStates = "";
            _world.Query(in tankQuery, (Entity e, ref TankComponent tc, ref Transform t,
                ref Health h, ref Faction f, ref AIBehavior ai) =>
            {
                if (h.IsDead || tc.IsDestroyed || tc.IsScout) return;
                if (f.Type == FactionType.Red) { axisCount++; axisAvgZ += t.Position.Z; axisStates += $"{tc.TacState}/{ai.HasFormationTarget} "; }
                else { alliedCount++; alliedAvgZ += t.Position.Z; alliedStates += $"{tc.TacState}/{ai.HasFormationTarget} "; }
            });
            if (axisCount > 0) axisAvgZ /= axisCount;
            if (alliedCount > 0) alliedAvgZ /= alliedCount;
            Console.WriteLine($"[DIAG] Axis({axisCount}) avgZ={axisAvgZ:F0} | Allied({alliedCount}) avgZ={alliedAvgZ:F0} | Gap={MathF.Abs(axisAvgZ - alliedAvgZ):F0}");
            Console.WriteLine($"[DIAG] AxisStates: {axisStates}");
            Console.WriteLine($"[DIAG] AlliedStates: {alliedStates}");
            Console.WriteLine($"[DIAG] AxisHasRecon={BattleState.AxisHasRecon} AlliedHasRecon={BattleState.AlliedHasRecon}");
        }

        _world.Query(in tankQuery, (Entity e, ref TankComponent tank, ref Transform transform,
            ref Health health, ref Faction faction, ref AIBehavior ai) =>
        {
            if (health.IsDead || tank.IsDestroyed) return;

            // Scouts are handled by RunScoutRecon, skip AI combat logic for them
            if (tank.IsScout)
            {
                UpdateScoutBehavior(ref tank, ref transform, ref ai, ref faction, ref health);
                return;
            }

            // Infantry is stationary — always engage, never move
            if (tank.IsInfantry)
            {
                UpdateInfantryBehavior(e, ref tank, ref transform, ref ai, ref faction, ref health, dt);
                return;
            }

            // ═══ PER-TANK TICK: each tank thinks at its own rhythm ═══
            float tickInterval = tank.Commander switch
            {
                CommanderPersonality.Blitzkrieg  => 0.3f,
                CommanderPersonality.BoldCharge  => 0.35f,
                CommanderPersonality.DesertFox   => 0.4f,
                CommanderPersonality.DeepBattle  => 0.5f,
                CommanderPersonality.Methodical  => 0.6f,
                _ => 0.45f
            };

            tank.EngageTimer += dt;
            if (tank.EngageTimer < tickInterval) return;
            float elapsed = tank.EngageTimer;
            tank.EngageTimer = 0f;

            var myPos = transform.Position;
            var myFactionType = faction.Type;

            // ═══ 1. TARGET ACQUISITION — only spotted enemies ═══
            float bestDist = float.MaxValue;
            Entity bestTarget = Entity.Null;
            Vector3 bestTargetPos = Vector3.Zero;
            float spotRange = tank.GunRange * 4.0f; // Wide search on 12km map
            float spotRangeSq = spotRange * spotRange;

            var enemyPositions = new System.Collections.Generic.List<Vector3>();
            var enemyEntities = new System.Collections.Generic.List<Entity>();
            float myGunRangeSq = tank.GunRange * tank.GunRange; // Capture before lambda
            var enemyQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();
            _world.Query(in enemyQuery, (Entity te, ref TankComponent eTank, ref Transform ePos, ref Health eHealth, ref Faction eFaction) =>
            {
                if (eFaction.Type == myFactionType) return;
                if (eHealth.IsDead || eTank.IsDestroyed) return;
                
                // Direct visual contact: tanks can see enemies within gun range
                // Scout spotting only required for targets beyond gun range
                float dxE = ePos.Position.X - myPos.X;
                float dzE = ePos.Position.Z - myPos.Z;
                float distSqToEnemy = dxE * dxE + dzE * dzE;
                bool inGunRange = distSqToEnemy <= myGunRangeSq;
                
                if (!inGunRange && !BattleState.IsEnemySpotted(myFactionType, te.Id))
                    return;
                enemyPositions.Add(ePos.Position);
                enemyEntities.Add(te);
            });

            if (enemyPositions.Count > 0)
            {
                var positions = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(enemyPositions);
                Span<float> distances = enemyPositions.Count <= 128
                    ? stackalloc float[enemyPositions.Count]
                    : new float[enemyPositions.Count];

                Engine.Performance.SimdMath.BatchDistanceSquared(myPos, positions, distances);
                int nearestIdx = Engine.Performance.SimdMath.FindMinIndex(distances);
                if (nearestIdx >= 0 && distances[nearestIdx] < spotRangeSq)
                {
                    bestDist = MathF.Sqrt(distances[nearestIdx]);
                    bestTarget = enemyEntities[nearestIdx];
                    bestTargetPos = enemyPositions[nearestIdx];
                }
            }

            tank.TargetTank = bestTarget;

            // ═══ 2. FRIENDLY COUNT ═══
            int friendlyAlive = 0;
            var countQuery = new QueryDescription().WithAll<TankComponent, Health, Faction>();
            _world.Query(in countQuery, (ref TankComponent ct, ref Health ch, ref Faction cf) =>
            {
                if (!ch.IsDead && !ct.IsDestroyed && cf.Type == myFactionType) friendlyAlive++;
            });

            // ═══ 3. TACTICAL PARAMETERS — scaled for 12km battlefield ═══
            Vector3 advanceDir = tank.IsAxis ? Vector3.UnitZ : -Vector3.UnitZ;
            float hpPercent = health.Current / health.Max;

            float advanceSpeed = tank.Commander switch
            {
                CommanderPersonality.Blitzkrieg  => 800f,
                CommanderPersonality.BoldCharge  => 700f,
                CommanderPersonality.DeepBattle  => 600f,
                CommanderPersonality.DesertFox   => 550f,
                CommanderPersonality.Methodical  => 450f,
                _ => 600f
            };

            float haltDuration = tank.Commander switch
            {
                CommanderPersonality.Blitzkrieg  => 0.5f,
                CommanderPersonality.BoldCharge  => 0.6f,
                CommanderPersonality.DeepBattle  => 0.8f,
                CommanderPersonality.DesertFox   => 0.6f,
                CommanderPersonality.Methodical  => 1.2f,
                _ => 0.7f
            };
            haltDuration += (float)(_rnd.NextDouble() * 0.4 - 0.1);

            float retreatThreshold = tank.Commander switch
            {
                CommanderPersonality.Blitzkrieg  => 0.15f,
                CommanderPersonality.BoldCharge  => 0.20f,
                CommanderPersonality.DeepBattle  => 0.10f,
                CommanderPersonality.DesertFox   => 0.30f,
                CommanderPersonality.Methodical  => 0.35f,
                _ => 0.25f
            };

            bool shouldFlank = tank.Type switch
            {
                TankType.Cromwell  => true,
                TankType.T34_85    => true,
                TankType.PanzerIII => true,
                TankType.Panther   => _rnd.NextDouble() < 0.6,
                TankType.PanzerIV  => _rnd.NextDouble() < 0.4,
                TankType.Sherman   => _rnd.NextDouble() < 0.4,
                TankType.Firefly   => _rnd.NextDouble() < 0.3,
                TankType.StuGIII   => false,
                TankType.TigerI    => false,
                TankType.Churchill => false,
                _ => _rnd.NextDouble() < 0.3
            };

            if (tank.Commander == CommanderPersonality.DesertFox) shouldFlank = true;

            bool canRetreat = friendlyAlive > 3 && hpPercent <= retreatThreshold;

            // ═══ SMOKE SCREEN ═══
            bool canSmoke = !tank.SmokeScreenUsed && hpPercent < 0.25f &&
                (tank.Commander == CommanderPersonality.Blitzkrieg ||
                 tank.Commander == CommanderPersonality.DesertFox);
            if (canSmoke)
            {
                tank.SmokeScreenUsed = true;
                for (int s = 0; s < 20; s++)
                {
                    float angle = s * MathF.PI * 2f / 20f;
                    Vector3 smokePos = myPos + new Vector3(MathF.Cos(angle) * 8f, 1f, MathF.Sin(angle) * 8f);
                    Vector3 smokeVel = new Vector3(
                        MathF.Cos(angle) * 2f, 4f + (float)_rnd.NextDouble() * 3f, MathF.Sin(angle) * 2f);
                    _world.Create(
                        new Transform(smokePos) { Scale = new Vector3(4f + (float)_rnd.NextDouble() * 3f) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.6f, 0.6f, 0.55f, 0.6f), ShaderId = "unlit" },
                        new Particle(smokeVel, new Vector4(0.5f, 0.5f, 0.5f, 0.0f), 5f, -0.3f),
                        new Lifetime(4f + (float)_rnd.NextDouble() * 2f)
                    );
                }
                Console.WriteLine($"[AI] 🌫️ {tank.CommanderName}'s {tank.Type} pops SMOKE SCREEN!");
            }

            // ═══ 4. TACTICAL STATE MACHINE (ML-assisted when model loaded) ═══
            bool mlOverride = false;
            if (_modelLoaded)
            {
                float[] stateVec = new float[]
                {
                    myPos.X / 6000f, myPos.Z / 6000f,
                    hpPercent,
                    bestTarget != Entity.Null ? 1f : 0f,
                    bestDist / (spotRange + 1f),
                    bestTargetPos.X / 6000f, bestTargetPos.Z / 6000f,
                    friendlyAlive / 20f,
                    (float)tank.TacState / 4f,
                    tank.IsAxis ? 1f : 0f,
                    tank.GunRange / 1500f,
                    tank.ReloadTimer / (tank.ReloadTime + 0.01f),
                    // Per-tank-type features
                    (float)tank.Type / 14f,        // tank_type_code (normalized)
                    tank.ArmorFront / 152f,         // armor_front_norm
                    tank.MaxSpeed / 70f,            // max_speed_norm
                    (tank.Type == TankType.TigerI || tank.Type == TankType.Churchill || tank.Type == TankType.Panther) ? 1f : 0f,
                };
                
                var action = _ml.GetBestAction(TankModelName, new Engine.AI.AIState
                {
                    Position = myPos,
                    Health = hpPercent * 100f,
                    HasTarget = bestTarget != Entity.Null,
                    TargetPosition = bestTargetPos,
                    TargetDistance = bestDist,
                    NearbyAllies = friendlyAlive,
                });
                
                switch (action)
                {
                    case Engine.AI.AIAction.Attack:
                    case Engine.AI.AIAction.AttackCrystal:
                        if (bestTarget != Entity.Null)
                        {
                            tank.TacState = TacticalState.Advancing;
                            Vector3 toE = Vector3.Normalize(new Vector3(
                                bestTargetPos.X - myPos.X, 0, bestTargetPos.Z - myPos.Z));
                            ai.FormationTarget = myPos + toE * advanceSpeed;
                            mlOverride = true;
                        }
                        break;
                    case Engine.AI.AIAction.Retreat:
                        tank.TacState = TacticalState.Advancing;
                        ai.FormationTarget = myPos - advanceDir * 300f;
                        mlOverride = true;
                        break;
                    case Engine.AI.AIAction.TakeCover:
                        tank.TacState = TacticalState.Halted;
                        tank.HaltTimer = haltDuration * 1.5f;
                        ai.FormationTarget = myPos;
                        mlOverride = true;
                        break;
                    case Engine.AI.AIAction.DefendCrystal:
                        tank.TacState = TacticalState.Engaging;
                        ai.FormationTarget = myPos;
                        mlOverride = true;
                        break;
                }
            }
            
            if (!mlOverride && canRetreat)
            {
                tank.TacState = TacticalState.Advancing;
                ai.FormationTarget = myPos - advanceDir * 300f;
            }
            else if (!mlOverride && bestTarget != Entity.Null && bestDist <= tank.GunRange)
            {
                // ══ ENEMY IN RANGE ══
                Vector3 toEnemy = Vector3.Normalize(new Vector3(
                    bestTargetPos.X - myPos.X, 0, bestTargetPos.Z - myPos.Z));

                switch (tank.TacState)
                {
                    case TacticalState.Advancing:
                        if (shouldFlank && bestDist < tank.GunRange * 0.7f)
                        {
                            tank.TacState = TacticalState.Flanking;
                            tank.HaltTimer = 3f + (float)(_rnd.NextDouble() * 2.0);

                            float side = _rnd.NextDouble() < 0.5 ? 1f : -1f;
                            Vector3 flankDir = new Vector3(toEnemy.Z * side, 0, -toEnemy.X * side);
                            float flankDist = 300f + (float)(_rnd.NextDouble() * 300f);
                            ai.FormationTarget = myPos + flankDir * flankDist + toEnemy * 200f;
                            Console.WriteLine($"[AI] ⚔️ {tank.CommanderName}'s {tank.Type} FLANKING {(side > 0 ? "RIGHT" : "LEFT")}!");
                        }
                        else
                        {
                            // Fire-on-the-move: keep advancing toward enemy, don't halt
                            tank.TacState = TacticalState.Engaging;
                            tank.HaltTimer = haltDuration;
                            float closeDist = 200f + (float)(_rnd.NextDouble() * 200f);
                            ai.FormationTarget = myPos + toEnemy * closeDist;
                        }
                        break;

                    case TacticalState.Halted:
                    case TacticalState.Engaging:
                        tank.TacState = TacticalState.Engaging;
                        tank.HaltTimer -= elapsed;
                        // Keep advancing toward enemy while firing — no stopping!
                        float engageDist = 150f + (float)(_rnd.NextDouble() * 150f);
                        ai.FormationTarget = myPos + toEnemy * engageDist;

                        if (tank.HaltTimer <= 0f)
                        {
                            // Resume aggressive advance — no cooldown
                            tank.TacState = TacticalState.Advancing;
                            float closeDist = 300f + (float)(_rnd.NextDouble() * 300f);
                            ai.FormationTarget = myPos + toEnemy * closeDist;
                        }
                        break;

                    case TacticalState.Flanking:
                        tank.HaltTimer -= elapsed;
                        if (tank.HaltTimer <= 0f)
                        {
                            tank.TacState = TacticalState.Advancing;
                            float pushDist = 250f + (float)(_rnd.NextDouble() * 250f);
                            ai.FormationTarget = myPos + toEnemy * pushDist;
                        }
                        break;
                }
            }
            else if (!mlOverride && bestTarget != Entity.Null)
            {
                // Enemy spotted but out of gun range — slow cautious advance
                tank.TacState = TacticalState.Advancing;
                Vector3 toEnemy = Vector3.Normalize(new Vector3(
                    bestTargetPos.X - myPos.X, 0, bestTargetPos.Z - myPos.Z));
                ai.FormationTarget = myPos + toEnemy * advanceSpeed;
            }
            else if (!mlOverride)
            {
                // No enemies spotted — full speed advance to close the gap
                tank.TacState = TacticalState.Advancing;
                Vector3 scoutTarget = myPos + advanceDir * (advanceSpeed * 1.0f); // Full speed closing on 12km map
                // Add slight lateral drift for spread
                scoutTarget.X += (float)(_rnd.NextDouble() * 800 - 400);
                ai.FormationTarget = scoutTarget;
            }

            // ═══ ZONE LEASH — Z-axis only, prevents center convergence ═══
            // Only clamp Z (forward/backward), leave X (lateral) free for flanking
            if (tank.MaxAdvanceRadius > 0f)
            {
                float spawnZ = tank.SpawnPosition.Z;
                float targetZ = ai.FormationTarget.Z;
                float advanceFromSpawn = tank.IsAxis
                    ? (targetZ - spawnZ)   // Axis advances +Z
                    : (spawnZ - targetZ);  // Allies advance -Z
                if (advanceFromSpawn > tank.MaxAdvanceRadius)
                {
                    float clampedZ = tank.IsAxis
                        ? spawnZ + tank.MaxAdvanceRadius
                        : spawnZ - tank.MaxAdvanceRadius;
                    ai.FormationTarget = new Vector3(ai.FormationTarget.X, ai.FormationTarget.Y, clampedZ);
                }
            }

            ai.HasFormationTarget = true;
        });
    }

    /// <summary>
    /// Scout recon: Kübelwagen and Willys Jeep scan for enemies and mark them as spotted.
    /// This runs before the main AI loop so tanks know which enemies are visible.
    /// </summary>
    private void RunScoutRecon()
    {
        // Collect all living units for range checks
        var allUnits = new System.Collections.Generic.List<(Entity entity, Vector3 pos, FactionType faction, bool isScout)>();
        var unitQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();
        _world.Query(in unitQuery, (Entity e, ref TankComponent tank, ref Transform t, ref Health h, ref Faction f) =>
        {
            if (!h.IsDead && !tank.IsDestroyed)
            {
                allUnits.Add((e, t.Position, f.Type, tank.IsScout));
                if (tank.IsScout)
                {
                    if (tank.IsAxis) BattleState.AxisHasRecon = true;
                    else BattleState.AlliedHasRecon = true;
                }
            }
        });

        // Each scout scans for enemies in range
        foreach (var (scoutEntity, scoutPos, scoutFaction, isScout) in allUnits)
        {
            if (!isScout) continue;

            float scanRangeSq = 5000f * 5000f; // 5000m scan range for 12km map — covers half the battlefield

            foreach (var (targetEntity, targetPos, targetFaction, _) in allUnits)
            {
                if (targetFaction == scoutFaction) continue; // Skip friendlies
                
                float distSq = Vector3.DistanceSquared(scoutPos, targetPos);
                if (distSq < scanRangeSq)
                {
                    BattleState.SpotEnemy(scoutFaction, targetEntity.Id);
                }
            }
        }
    }

    /// <summary>
    /// Scout vehicle behavior: race forward along platoon lane to spot enemies.
    /// Scouts now also engage enemy scouts and infantry with their MGs.
    /// </summary>
    private void UpdateScoutBehavior(ref TankComponent tank, ref Transform transform, ref AIBehavior ai, ref Faction faction, ref Health health)
    {
        if (health.IsDead) return;
        tank.TacState = TacticalState.Scouting;
        
        Vector3 myPos = transform.Position;
        Vector3 advanceDir = tank.IsAxis ? Vector3.UnitZ : -Vector3.UnitZ;
        var myFactionType = faction.Type;
        float scoutGunRange = tank.GunRange; // Copy for lambda capture
        
        // Scout combat — engage enemy scouts and infantry with MGs
        float bestScoutDist = float.MaxValue;
        Entity bestScoutTarget = Entity.Null;
        Vector3 bestScoutTargetPos = Vector3.Zero;
        
        var scoutEnemyQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();
        _world.Query(in scoutEnemyQuery, (Entity te, ref TankComponent eTank, ref Transform ePos, ref Health eHealth, ref Faction eFaction) =>
        {
            if (eFaction.Type == myFactionType) return;
            if (eHealth.IsDead || eTank.IsDestroyed) return;
            // Scouts can only effectively attack other scouts and infantry
            if (!eTank.IsScout && !eTank.IsInfantry) return;
            float d = Vector3.Distance(myPos, ePos.Position);
            if (d < scoutGunRange && d < bestScoutDist)
            {
                bestScoutDist = d;
                bestScoutTarget = te;
                bestScoutTargetPos = ePos.Position;
            }
        });
        
        if (bestScoutTarget != Entity.Null)
        {
            // Engage enemy scout/infantry
            tank.TargetTank = bestScoutTarget;
            tank.TacState = TacticalState.Engaging;
        }
        
        // Scout lane — spread across battlefield
        float laneX = ((tank.PlatoonId % 5) - 2) * 1200f; // -2400 to +2400 (spread across 12km map)
        laneX += (float)(Math.Sin(myPos.Z * 0.003) * 600); // Zigzag pattern
        
        // Race forward — scouts push deep
        Vector3 target = myPos + advanceDir * 300f; // Push deeper per tick on 12km map
        target.X = laneX;
        
        // Clamp to battlefield bounds (12km map = ±6000)
        if (MathF.Abs(target.Z) > 5900f)
        {
            // At map edge — reverse and patrol laterally
            target = myPos - advanceDir * 150f;
            target.X = laneX + (float)(_rnd.NextDouble() * 900 - 450);
        }
        
        ai.FormationTarget = target;
        ai.HasFormationTarget = true;
        tank.TrackRollSpeed = tank.MaxSpeed; // Full speed always
    }

    /// <summary>
    /// Infantry behavior: stationary defense — acquire targets and fire, never move.
    /// </summary>
    private void UpdateInfantryBehavior(Entity e, ref TankComponent tank, ref Transform transform,
        ref AIBehavior ai, ref Faction faction, ref Health health, float dt)
    {
        if (health.IsDead) return;
        
        Vector3 myPos = transform.Position;
        var myFactionType = faction.Type;
        tank.TacState = TacticalState.Halted;
        ai.FormationTarget = myPos; // Never move
        ai.HasFormationTarget = true;
        
        // Find nearest enemy in range (no fog-of-war restriction for infantry — they can see locally)
        float infGunRange = tank.GunRange; // Copy for lambda capture
        float bestDist = float.MaxValue;
        Entity bestTarget = Entity.Null;
        
        var enemyQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();
        _world.Query(in enemyQuery, (Entity te, ref TankComponent eTank, ref Transform ePos, ref Health eHealth, ref Faction eFaction) =>
        {
            if (eFaction.Type == myFactionType) return;
            if (eHealth.IsDead || eTank.IsDestroyed) return;
            float d = Vector3.Distance(myPos, ePos.Position);
            if (d < infGunRange && d < bestDist)
            {
                bestDist = d;
                bestTarget = te;
            }
        });
        
        tank.TargetTank = bestTarget;
        if (bestTarget != Entity.Null)
        {
            tank.TacState = TacticalState.Engaging;
        }
    }
}
