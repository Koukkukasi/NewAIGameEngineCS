using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Performance;
using Engine.Services;

namespace Engine.ECS.Systems
{
    public class CombatSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private float _totalTime = 0;
        private List<Action> _deferredAbilityCreates = new();
        private QueryDescription _allDynamicQuery = new QueryDescription().WithAll<Transform, RigidBody>();
        private QueryDescription _constructionQuery = new QueryDescription().WithAll<Construction, Transform>();
        private QueryDescription _playerQuery = new QueryDescription().WithAll<Transform, Player>();

        // SIMD-accelerated spatial hash for O(1) target queries ⚡
        private readonly SimdSpatialHash _targetSpatialHash = new SimdSpatialHash(25f);
        private readonly List<(Entity Ent, Vector3 Pos, FactionType Faction, bool IsDead)> _cachedTargets = new();
        private readonly List<Vector3> _cachedPositions = new();
        private readonly List<int> _neighborResults = new();

        public CombatSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        // --- CINEMATIC VFX HELPERS (Feature Restoration) ---
        private void SpawnExplosion(Vector3 center, Vector4 color)
        {
            // 1. CORE FLASH
            _world.Create(
                new Shared.Components.Transform(center) { Scale = Vector3.One * 0.1f },
                new MeshRenderer("sphere") { Color = new Vector4(1, 1, 1, 1) },
                new Particle(Vector3.Zero, new Vector4(1, 1, 1, 1), 0.15f, 0f),
                new Construction() { Progress = 0, Speed = 15.0f, TargetScale = Vector3.One * 3.0f },
                new Lifetime(0.15f)
            );

            // 2. PLASMA SHOCKWAVE
            _world.Create(
                new Shared.Components.Transform(center) { Scale = Vector3.One * 2.0f },
                new MeshRenderer("sphere") { Color = new Vector4(color.X, color.Y, color.Z, 0.4f) },
                new Particle(Vector3.Zero, new Vector4(color.X, color.Y, color.Z, 0.0f), 0.3f, 0f),
                new Construction() { Progress = 0, Speed = 4.0f, TargetScale = Vector3.One * 5.0f },
                new Lifetime(0.3f)
            );

            // 3. OBSIDIAN SHARDS - REMOVED (User Request) 🛡️❌
            // Code block for shards removed to prevent "White Cube" artifacts.
            var rnd = new Random(); // Restore Random for subsequent effects

            // 4. LINGERING SMOKE — reduced to 3 (was 15)
            for (int i = 0; i < 3; i++)
            {
                var dir = new Vector3((float)rnd.NextDouble()-0.5f, (float)rnd.NextDouble() * 0.5f + 0.5f, (float)rnd.NextDouble()-0.5f) * 8.0f;
                _world.Create(
                    new Shared.Components.Transform(center) { Scale = Vector3.One * 2.5f },
                    new MeshRenderer("sphere") { Color = new Vector4(0.1f, 0.1f, 0.1f, 0.8f) },
                    new Particle(dir, new Vector4(0.2f, 0.2f, 0.2f, 0.0f), 2.0f, -3.0f),
                    new Lifetime(2.0f)
                );
            }

            // 5. SHOCKWAVE IMPULSE
            _world.Query(in _allDynamicQuery, (Entity neighborEnt, ref Shared.Components.Transform nt, ref RigidBody nrb) =>
            {
                if (!nrb.IsCreated) return;
                float dist = Vector3.Distance(center, nt.Position);
                if (dist < 12.0f && dist > 0.01f) {
                    var diff = nt.Position - center;
                    if (diff.LengthSquared() > 0.0001f)
                    {
                        var force = Vector3.Normalize(diff) * (400.0f / (dist * 0.5f + 1));
                        _physics.ApplyImpulse(nrb.Handle, force);
                    }
                }
            });
        }

        public void Update(float dt)
        {
            _totalTime += dt;

            // Rebuild spatial hash once per frame for all targetable entities ⚡
            _targetSpatialHash.Clear();
            _cachedTargets.Clear();
            _cachedPositions.Clear();
            var spatialBuildQuery = new QueryDescription().WithAll<Faction, Transform, Health>();
            _world.Query(in spatialBuildQuery, (Entity e, ref Faction f, ref Transform t, ref Health h) =>
            {
                int idx = _cachedTargets.Count;
                _cachedTargets.Add((e, t.Position, f.Type, h.IsDead));
                _cachedPositions.Add(t.Position);
                if (!h.IsDead)
                    _targetSpatialHash.Insert(idx, t.Position);
            });

            // 0. Update Construction (Scaling Animation) 🏗️✨
            _world.Query(in _constructionQuery, (Entity e, ref Construction cons, ref Transform t) =>
            {
                cons.Progress += dt * cons.Speed;
                if (cons.Progress >= 1.0f)
                {
                    cons.Progress = 1.0f;
                    t.Scale = cons.TargetScale;
                    _world.Remove<Construction>(e); // Done!
                }
                else
                {
                    // Smooth Cubic Scaler
                    float tProgress = cons.Progress;
                    float smoothT = tProgress * tProgress * (3 - 2 * tProgress);
                    t.Scale = Vector3.Lerp(Vector3.Zero, cons.TargetScale, smoothT);
                }
            });

            // 1. Cleanup Dead Entities (Safe Two-Pass Approach) 🛡️
            var deadEntities = new System.Collections.Generic.List<Entity>();
            var deadQuery = new QueryDescription().WithAll<Health>();
            _world.Query(in deadQuery, (Entity e, ref Health h) =>
            {
                if (h.Current <= 0)
                {
                    deadEntities.Add(e);
                }
            });

            // Pass 2: Process Death
            foreach (var e in deadEntities)
            {
                // Double check validity
                if (!_world.IsAlive(e)) continue;

                ref var h = ref _world.Get<Health>(e);
                bool isPlayer = _world.Has<Player>(e);
                
                // DEBUG: Print identity of dying entity
                // Removed: Console death processing log (perf)

                if (isPlayer)
                {
                    // --- 💀 PERMADEATH: FLUSH & RESPAWN ---
                    // We destroy the entity so the GameEngine loop respawns it fresh 
                    // This ensures full state reset and proper position spawn.
                    // Removed: Console player death log (perf)
                    _world.Destroy(e);
                }
                else
                {
                    // --- CINEMATIC DEATH SEQUENCE (Feature Restoration) 🛡️💥 ---
                    var pos = _world.Get<Shared.Components.Transform>(e).Position;
                    var color = new Vector4(1, 0.5f, 0, 1);
                    if (_world.Has<MeshRenderer>(e)) color = _world.Get<MeshRenderer>(e).Color;

                    // 1. Play Sound
                    if (GameEngine.Instance != null && GameEngine.Instance.Audio != null)
                        GameEngine.Instance.Audio.PlaySound("death", volume: 1.0f, position: pos);

                    // 2. Spawn Cinematic VFX
                    SpawnExplosion(pos, color);

                    // 3. Update Score & Loot
                    if (_world.Has<Enemy>(e)) 
                    {
                        GameEngine.Instance?.AddScore(100);
                        
                        // Award XP & Rewards to all players in range
                        _world.Query(in _playerQuery, (Entity pEnt, ref Transform pt, ref Player p) => {
                            if (Vector3.Distance(pt.Position, pos) < 50.0f)
                            {
                                WeaponTier pwt = _world.Has<WeaponTier>(pEnt) ? _world.Get<WeaponTier>(pEnt) : new WeaponTier(WeaponType.Standard, 1);
                                float tierMultiplier = 1.0f + (pwt.Tier * 0.2f); // REDUCED MULTIPLIER (Was 0.5f) 📉
                                
                                float rewardAmt = 10.0f * tierMultiplier; // REDUCED BASE XP (Was 25.0f) 📉
                                p.LastReward += rewardAmt;
                                p.CumulativeReward += rewardAmt;
                                p.DisplayReward += rewardAmt;
                                ProgressionSystem.AwardXP(_world, pEnt, rewardAmt);
                            }
                        });

                        // 🛰️ SPAWN LOOT (5% Chance - RARE!) 📉
                        if (new Random().NextDouble() < 0.05)
                        {
                            var crateType = (LootType)new Random().Next(0, 3);
                            GameEngine.Instance?.LootSystem?.SpawnLootCrate(pos, crateType, 10.0f);
                        }
                    }

                    // 4. Physics Cleanup
                    if (_world.Has<RigidBody>(e))
                    {
                        var rb = _world.Get<RigidBody>(e);
                        if (rb.IsCreated)
                        {
                            if (rb.Type == BodyType.Static) _physics.RemoveStatic(rb.StaticHandle);
                            else _physics.RemoveBody(rb.Handle);
                        }
                    }

                    _world.Destroy(e);
                }
            }

            // 2. Process AI Combatants
            var combatantQuery = new QueryDescription().WithAll<Faction, Transform, RigidBody, AIBehavior, AIPath, Health>().WithAny<Enemy, Player>();
            _world.Query(in combatantQuery, (Entity self, ref Faction selfFaction, ref Transform selfT, ref RigidBody rb, ref AIBehavior behavior, ref AIPath path, ref Health h) =>
            {
                behavior.StateTime += dt;
                var myFaction = selfFaction.Type;
                var myPos = selfT.Position;


                // --- 🛡️ PASSIVE REGENERATION LOGIC ---
                // If not taking damage for 5 seconds, heal 5 HP/sec
                // This prevents AI from staying stuck in "Retreating" forever if no medkits exist.
                float regenDelay = 5.0f;
                float regenRate = 5.0f; 
                
                // Use behavior.StateTime as a proxy for "Time since last state change", 
                // but we really need a dedicated "LastDamageTime".
                // We'll use the existing LastHealth tracking on Player/Enemy to detect damage events.
                
                float currentHealth = h.Current;
                float lastHealth = h.Current; // Default
                float lastDamageTime = 0;     // Default

                if (_world.Has<Player>(self)) {
                    ref var p = ref _world.Get<Player>(self);
                    if (currentHealth < p.LastHealth) {
                        p.LastDamageTime = _totalTime; // RESET TIMER ON DAMAGE 💥
                        // 🧠 BRAIN SIGNAL: Penalty for taking damage (teaches dodging!)
                        float damageTaken = p.LastHealth - currentHealth;
                        p.LastReward -= damageTaken * 0.5f; // Scale penalty by damage amount
                    }
                    p.LastHealth = currentHealth; // Sync for next frame
                    lastDamageTime = p.LastDamageTime;
                }
                else if (_world.Has<Enemy>(self)) {
                    ref var e = ref _world.Get<Enemy>(self);
                     if (currentHealth < e.LastHealth) {
                        e.LastDamageTime = _totalTime; // RESET TIMER ON DAMAGE 💥
                    }
                    e.LastHealth = currentHealth; // Sync for next frame
                    lastDamageTime = e.LastDamageTime;
                }

                if (_totalTime - lastDamageTime > regenDelay && h.Current < h.Max)
                {
                    // Only regen for actual agents (Players/Enemies), not objectives like Void Crystals 🔮
                    if (_world.Has<Player>(self) || _world.Has<Enemy>(self))
                    {
                        h.Current += regenRate * dt;
                        if (h.Current > h.Max) h.Current = h.Max;
                    }
                }
                
                // 🛡️ BORDERLANDS SHIELD RECHARGE — recharges after delay
                if (_world.Has<Player>(self))
                {
                    ref var shieldPlayer = ref _world.Get<Player>(self);
                    if (shieldPlayer.ShieldCurrent < shieldPlayer.ShieldMax && shieldPlayer.ShieldMax > 0)
                    {
                        float delay = shieldPlayer.ShieldBroken ? shieldPlayer.ShieldBrokenDelay : shieldPlayer.ShieldRechargeDelay;
                        float timeSinceHit = _totalTime - shieldPlayer.ShieldLastHitTime;
                        
                        if (timeSinceHit > delay)
                        {
                            shieldPlayer.ShieldBroken = false; // Reset broken status once recharging
                            shieldPlayer.ShieldCurrent += shieldPlayer.ShieldRechargeRate * dt;
                            if (shieldPlayer.ShieldCurrent > shieldPlayer.ShieldMax)
                                shieldPlayer.ShieldCurrent = shieldPlayer.ShieldMax;
                        }
                    }
                }
                // --------------------------------------

                // 🏠 WALL CHECK: Only force home if enemy is stuck IN a wall
                bool enemyForcedHome = false;
                if (_world.Has<Enemy>(self) && _world.Has<AIPath>(self))
                {
                    int tileX = (int)(myPos.X / MapCreator.TileSize);
                    int tileZ = (int)(myPos.Z / MapCreator.TileSize);
                    bool isInWall = tileX >= 0 && tileX < MapCreator.Width && tileZ >= 0 && tileZ < MapCreator.Height
                        && MapCreator.MapData[tileX, tileZ] != 0; // Only walls, not open floor!
                    if (isInWall)
                    {
                        ref var aiPath = ref _world.Get<AIPath>(self);
                        aiPath.TargetPosition = aiPath.SpawnPosition;
                        aiPath.NeedsRecalculation = true;
                        enemyForcedHome = true;
                    }
                }

                // SIMD-accelerated target finding via spatial hash ⚡
                Entity targetEntity = Entity.Null;
                Vector3 targetPos = Vector3.Zero;
                float minTargetDist = float.MaxValue;

                if (!enemyForcedHome) // Only find targets if not being forced home
                {
                // Query spatial hash for nearby targets (O(1) instead of O(N)) 🏎️
                var posSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_cachedPositions);
                _targetSpatialHash.QueryRadius(myPos, 200.0f, _neighborResults, posSpan); // Long range detection!
                    
                foreach (var idx in _neighborResults)
                {
                    if (idx < 0 || idx >= _cachedTargets.Count) continue;
                    var candidate = _cachedTargets[idx];
                    if (candidate.Ent == self) continue;
                    if (candidate.Faction == myFaction) continue;
                    if (candidate.IsDead) continue;
                    
                    float distSq = Vector3.DistanceSquared(myPos, candidate.Pos);
                    
                    // 🏠 ENEMY DETECTION: 60-unit range for enemies, 200 for players
                    bool isEnemy = _world.Has<Enemy>(self);
                    if (isEnemy && distSq > 60.0f * 60.0f) continue; // Enemy detection range
                    
                    // Tether enemies to spawn — don't chase too far from home
                    if (isEnemy && _world.Has<AIPath>(self))
                    {
                        ref var aiPath = ref _world.Get<AIPath>(self);
                        float distFromSpawn = Vector3.Distance(myPos, aiPath.SpawnPosition);
                        if (distFromSpawn > 40.0f) continue; // 40u tether from spawn — stay in room!
                    }
                    
                    // 🧠 SMART TARGET PRIORITY — AI scores targets by threat, not just distance!
                    float targetScore = 1.0f / (distSq + 1.0f) * 10000.0f; // Base: closer = higher score
                    
                    // AI Players use weighted scoring (enemies just pick closest)
                    if (_world.Has<Player>(self) && _world.Has<Enemy>(candidate.Ent))
                    {
                        var candEnemy = _world.Get<Enemy>(candidate.Ent);
                        float playerHP = 1.0f;
                        if (_world.Has<Health>(self)) {
                            var myHP = _world.Get<Health>(self);
                            playerHP = myHP.Current / myHP.Max;
                        }
                        
                        // 🧠 Priority bonuses SCALE WITH HP — only chase dangerous targets when healthy!
                        float aggressionScale = Math.Clamp(playerHP * 1.5f, 0.1f, 1.0f); // Low HP = don't chase elites
                        if (candEnemy.Type == EnemyType.Healer)    targetScore += 1500.0f * aggressionScale;
                        if (candEnemy.Type == EnemyType.Summoner)  targetScore += 1000.0f * aggressionScale;
                        if (candEnemy.IsElite)                     targetScore += 1000.0f * aggressionScale;
                        if (candEnemy.IsBoss)                      targetScore += 500.0f * aggressionScale;
                        
                        // ⚠️ CLUSTER DANGER PENALTY — avoid targets near many enemies!
                        int nearbyFoes = 0;
                        foreach (var otherIdx in _neighborResults)
                        {
                            if (otherIdx < 0 || otherIdx >= _cachedTargets.Count) continue;
                            var other = _cachedTargets[otherIdx];
                            if (other.Ent != candidate.Ent && _world.Has<Enemy>(other.Ent))
                            {
                                float d2 = Vector3.DistanceSquared(candidate.Pos, other.Pos);
                                if (d2 < 10f * 10f) nearbyFoes++;
                            }
                        }
                        if (nearbyFoes >= 3) targetScore -= 2000.0f; // Avoid clusters of 3+!
                        if (nearbyFoes >= 5) targetScore -= 3000.0f; // Death zone!
                        
                        // Low HP enemies — finish them off! (always good)
                        if (_world.Has<Health>(candidate.Ent))
                        {
                            var candHP = _world.Get<Health>(candidate.Ent);
                            if (candHP.Current / candHP.Max < 0.3f) targetScore += 1000.0f;
                        }
                    }
                    
                    if (targetScore > (1.0f / (minTargetDist + 1.0f) * 10000.0f) || targetEntity == Entity.Null)
                    {
                        minTargetDist = distSq;
                        targetPos = candidate.Pos;
                        targetEntity = candidate.Ent;
                    }
                }
                } // end if (!enemyForcedHome)
                
                // 🔫 FALLBACK TARGET FINDER: If enemy has no target from spatial hash, query players directly
                // CRITICAL: Must respect spawn tether — enemies stay near their rooms!
                if (targetEntity == Entity.Null && _world.Has<Enemy>(self) && !enemyForcedHome)
                {
                    // Check spawn tether FIRST — don't acquire new targets if too far from home
                    bool tethered = false;
                    if (_world.Has<AIPath>(self))
                    {
                        ref var aiPath = ref _world.Get<AIPath>(self);
                        float distFromSpawn = Vector3.Distance(myPos, aiPath.SpawnPosition);
                        if (distFromSpawn > 40.0f) tethered = true; // Too far from home — go back!
                    }
                    
                    if (!tethered)
                    {
                        Vector3 enemyPos = myPos;
                        _world.Query(in _playerQuery, (Entity pEnt, ref Transform pt, ref Player p) =>
                        {
                            if (!_world.Has<Health>(pEnt)) return;
                            ref var ph = ref _world.Get<Health>(pEnt);
                            if (ph.IsDead) return;
                            
                            float d = Vector3.DistanceSquared(enemyPos, pt.Position);
                            if (d < minTargetDist && d < 40.0f * 40.0f) // 40 unit range — room-scale
                            {
                                minTargetDist = d;
                                targetPos = pt.Position;
                                targetEntity = pEnt;
                            }
                        });
                    }
                }
                
                float actualDist = MathF.Sqrt(minTargetDist); // Final distance for logic

                // 🧠 BRAIN SIGNAL: Reward for moving while enemies are nearby (teaches strafing!)
                if (_world.Has<Player>(self) && targetEntity != Entity.Null && actualDist < 30.0f && rb.IsCreated)
                {
                    var vel = _physics.GetLinearVelocity(rb.Handle);
                    float speed = new Vector2(vel.X, vel.Z).Length();
                    if (speed > 3.0f)
                    {
                        ref var p = ref _world.Get<Player>(self);
                        p.LastReward += 0.5f * dt; // Small continuous reward for mobile combat
                    }
                }

                // --- 💣 BOMBER DETONATION LOGIC ---
                if (_world.Has<Enemy>(self))
                {
                    ref var enemy = ref _world.Get<Enemy>(self);
                    if (enemy.Type == EnemyType.Bomber && targetEntity != Entity.Null && actualDist < 3.5f)
                    {
                        // SUICIDE EXPLOSION!
                        // Removed: Console bomber detonation log (perf)
                        
                        // 1. Spawn VFX
                        SpawnExplosion(myPos, new Vector4(1.0f, 0.5f, 0.0f, 1.0f)); // Orange blast
                        
                        // 2. Damage all players in radius
                        float blastRadius = 8.0f;
                        float blastDamage = 35.0f;
                        _world.Query(in _playerQuery, (Entity pEnt, ref Transform pt, ref Player p) =>
                        {
                            if (!_world.IsAlive(pEnt)) return;
                            float dist = Vector3.Distance(myPos, pt.Position);
                            if (dist < blastRadius)
                            {
                                if (_world.Has<Health>(pEnt))
                                {
                                    ref var pH = ref _world.Get<Health>(pEnt);
                                    float damageFalloff = 1.0f - (dist / blastRadius); // More damage when closer
                                    pH.Current -= blastDamage * damageFalloff;
                                    // Removed: Console blast damage log (perf)
                                }
                            }
                        });
                        
                        // 3. Self-destruct the Bomber
                        h.Current = 0; // Mark as dead, will be cleaned up next frame
                        return; // Skip further processing for this entity
                    }
                }

                // --- 🎭 DYNAMIC ROLE SWITCHING ---
                behavior.RoleTimer += dt;
                behavior.RoleSwitchCooldown -= dt;
                
                AIRole newRole = behavior.CurrentRole; // Move OUT for scope stability 🛡️
                
                if (behavior.RoleSwitchCooldown <= 0 && _world.Has<Player>(self))
                {
                    float healthRatio = h.Current / h.Max;
                    
                    // 🧠 Feature #33: AI ENGAGEMENT TRACKING — record HP when entering combat!
                    if (behavior.CurrentState == AIState.Chasing && behavior.HealthAtEngageStart == 0)
                        behavior.HealthAtEngageStart = h.Current;
                    if (behavior.CurrentState == AIState.Searching && behavior.HealthAtEngageStart > 0)
                    {
                        // Evaluate last engagement: did we lose too much HP?
                        float hpLost = behavior.HealthAtEngageStart - h.Current;
                        if (hpLost > h.Max * 0.30f) {
                            // BAD engagement — increase distance + reduce aggression
                            behavior.PreferredEngageDistance = Math.Clamp(behavior.PreferredEngageDistance + 1.0f, 8, 25);
                            behavior.BraveryScore = Math.Clamp(behavior.BraveryScore - 0.05f, 0.1f, 1);
                        } else if (hpLost < h.Max * 0.10f && behavior.KillsThisLife > 0) {
                            // GOOD engagement — reinforce current strategy
                            behavior.AccuracyConfidence = Math.Clamp(behavior.AccuracyConfidence + 0.05f, 0, 1);
                        }
                        behavior.HealthAtEngageStart = 0; // Reset
                    }
                    
                    // 1. Gather Context
                    int nearbyEnemies = 0;
                    int nearbyPickups = 0;
                    int nearbyWeaponDrops = 0; // 🧠 BRAIN #5: Track weapon drops specifically!
                    Vector3 pPos = myPos;
                    
                    // weapon context 🔫
                    var wt = _world.Has<WeaponTier>(self) ? _world.Get<WeaponTier>(self) : new WeaponTier(WeaponType.Standard, 1);

                    // Efficient proximity check
                    var enemyCheck = new QueryDescription().WithAll<Enemy, Transform, Health>();
                    _world.Query(in enemyCheck, (ref Transform et, ref Health eh) => {
                        if (!eh.IsDead && Vector3.Distance(pPos, et.Position) < 25.0f) nearbyEnemies++;
                    });
                    
                    var lootCheck = new QueryDescription().WithAll<Loot, Transform>();
                    Vector3 nearestPickupPos = Vector3.Zero;
                    float nearestPickupDist = float.MaxValue;
                    _world.Query(in lootCheck, (ref Loot lt, ref Transform ltT) => {
                        float d = Vector3.Distance(pPos, ltT.Position);
                        if (d < 20.0f) 
                        {
                            nearbyPickups++;
                            if (lt.Type == LootType.WeaponUpgrade) nearbyWeaponDrops++;
                            if (d < nearestPickupDist) { nearestPickupDist = d; nearestPickupPos = ltT.Position; }
                        }
                    });

                    // 2. Determine Optimal Role based on Priorities 🧠
                    
                    // --- 🏁 EXIT SEEKING OVERRIDE ---
                    // If an active exit exists, and we aren't in critical danger, prioritize the exit!
                    bool seekingExit = false;
                    Vector3 exitPos = Vector3.Zero;
                    _world.Query(new QueryDescription().WithAll<ExitPoint, Transform>(), (ref ExitPoint ep, ref Transform et) => {
                        if (ep.IsActive) {
                            exitPos = et.Position;
                            seekingExit = true;
                        }
                    });

                    if (seekingExit && healthRatio > 0.4f && nearbyEnemies < 2) 
                    {
                        newRole = AIRole.Scout; // Use Scout as "Movement" role
                        path.TargetPosition = exitPos;
                        path.NeedsRecalculation = true;
                    }
                    else
                    {
                        seekingExit = false; // Reset if we decided not to seek (combat/health)
                    }

                    if (!seekingExit)
                    {
                        // 🧠📚 ADAPTIVE: Retreat threshold based on BraveryScore!
                        float retreatThreshold = 0.60f - behavior.BraveryScore * 0.25f;
                        
                        // 🧠 Brain #19: ADAPTIVE AGGRESSION — K/D ratio adjusts threshold!
                        float kdRatio = (behavior.DeathsTotal > 0) 
                            ? (float)behavior.KillsThisLife / behavior.DeathsTotal 
                            : behavior.KillsThisLife + 1.0f;
                        if (kdRatio > 3.0f) retreatThreshold -= 0.05f; // Doing well → retreat later
                        if (kdRatio < 0.5f) retreatThreshold += 0.10f; // Dying a lot → retreat sooner
                        retreatThreshold = Math.Clamp(retreatThreshold, 0.25f, 0.70f);
                        
                        if (healthRatio < retreatThreshold)
                        {
                            newRole = AIRole.Defender; // SURVIVAL: Retreat & kite 🛡️
                            behavior.Aggressiveness = 0.3f; // 🧠 Brain #15: Low aggression when retreating
                        }
                        // 🧠 Brain #11: HEALTH PACK SEEKING — head toward health drops!
                        else if (healthRatio < 0.60f && nearbyPickups > 0)
                        {
                            newRole = AIRole.Scavenger; // SEEK HEALTH 💊
                            behavior.Aggressiveness = 0.5f;
                        }
                        else if (healthRatio < 0.75f && nearbyPickups > 0)
                        {
                            newRole = AIRole.Scavenger; // DAMAGED: Seek any pickup 💊
                        }
                        else if (wt.Type == WeaponType.Shotgun && nearbyEnemies > 0)
                        {
                             newRole = AIRole.Berserker; // SHOTGUN: Close distance! 🩸🔫
                        }
                        else if (nearbyEnemies >= 3)
                        {
                            newRole = AIRole.Defender; // OUTNUMBERED: Play safe (3+!) 🛡️
                        }
                        // 🧠 Brain #12: BOSS PHASE AWARENESS — avoid enraged bosses!
                        else if (nearbyEnemies > 0 && targetEntity != Entity.Null && _world.Has<Enemy>(targetEntity))
                        {
                            var tgtEnemy = _world.Get<Enemy>(targetEntity);
                            bool targetIsBoss = tgtEnemy.IsBoss;
                            bool targetIsElite = tgtEnemy.IsElite;
                            float tgtHP = 1.0f;
                            if (_world.Has<Health>(targetEntity)) {
                                var th = _world.Get<Health>(targetEntity);
                                tgtHP = th.Current / th.Max;
                            }
                            
                            // 🧠 Brain #12: Boss in phase 3 (enraged) — kite MORE! 
                            if (targetIsBoss && tgtHP < 0.33f && healthRatio < 0.70f) {
                                newRole = AIRole.Defender; // BOSS ENRAGED — fall back!
                            }
                            // 🧠 Brain #17: ELITE KITING — wider orbit for dangerous enemies!
                            else if (targetIsElite && healthRatio < 0.80f) {
                                newRole = AIRole.Hunter; // KITE elite at range
                                behavior.PreferredEngageDistance = Math.Clamp(behavior.PreferredEngageDistance + 0.5f, 8, 22);
                            }
                            // 🧠 Brain #18: COMBO CHAINING — target low-HP for kill streaks!
                            else if (tgtHP < 0.20f) {
                                newRole = AIRole.Berserker; // FINISH HIM! 
                                behavior.Aggressiveness = 1.0f;
                            }
                            else if (healthRatio > 0.90f && nearbyEnemies >= 2) {
                                newRole = AIRole.Berserker; // FULL HP burst 🩸
                            }
                            else {
                                // 🧠 Brain #7 + #16 + #20: CO-OP, FLANKING, HEALING
                                var playerComp = _world.Get<Player>(self);
                                bool isAggressor = (playerComp.PlayerId % 2 == 1);
                                
                                if (isAggressor)
                                {
                                    // 🧠 Brain #16: FLANKING — approach from the side!
                                    if (healthRatio > 0.80f && nearbyEnemies == 1)
                                        newRole = AIRole.Berserker; // Push single target
                                    else
                                        newRole = AIRole.Hunter; // Kite and flank
                                    behavior.Aggressiveness = Math.Clamp(behavior.BraveryScore * 1.5f, 0.5f, 1.0f);
                                }
                                else
                                {
                                    // 🧠 Brain #20: COOPERATIVE HEALING — support stays near injured ally
                                    bool allyInjured = false;
                                    var allyQ2 = new QueryDescription().WithAll<Player, Health>();
                                    _world.Query(in allyQ2, (Entity ae, ref Player ap, ref Health ah) => {
                                        if (ae != self && ah.Current / ah.Max < 0.50f) allyInjured = true;
                                    });
                                    
                                    if (allyInjured && nearbyEnemies >= 2)
                                        newRole = AIRole.Defender; // Protect injured ally!
                                    else if (nearbyEnemies >= 3)
                                        newRole = AIRole.Defender;
                                    else
                                        newRole = AIRole.Hunter;
                                    behavior.Aggressiveness = Math.Clamp(behavior.BraveryScore, 0.3f, 0.8f);
                                }
                            }
                        }
                        else if (nearbyPickups > 0)
                        {
                            // 🧠 BRAIN #5: Weapon upgrades get priority over general loot!
                            if (nearbyWeaponDrops > 0 && nearbyEnemies < 2)
                                newRole = AIRole.Berserker; // Rush to weapon! 🔫💨
                            else
                                newRole = AIRole.Scavenger; // SAFE & LOOT: Grab items 💎
                        }
                        else
                        {
                            newRole = AIRole.Scout; // IDLE: Explore map 🗺️
                        }
                    }

                    // 🧠 SCAVENGER MOVEMENT — pathfind to nearest pickup!
                    if (behavior.CurrentRole == AIRole.Scavenger && nearestPickupDist < float.MaxValue)
                    {
                        path.TargetPosition = nearestPickupPos;
                        path.NeedsRecalculation = true;
                    }

                    // 3. Apply Change if Different
                    if (newRole != behavior.CurrentRole)
                    {
                        behavior.CurrentRole = newRole;
                        behavior.RoleSwitchCooldown = 5.0f; // 5s Lock to prevent flip-flopping ⏳
                        
                        var p = _world.Get<Player>(self);
                        // Removed: Console role adaptation log (perf)
                    }
                }
                
                // --- 🏁 UNCONDITIONAL EXIT OVERRIDE (runs EVERY frame for players!) ---
                // When exit portal is active, ALL players must head there immediately!
                if (_world.Has<Player>(self))
                {
                    bool exitActive = false;
                    Vector3 exitTarget = Vector3.Zero;
                    _world.Query(new QueryDescription().WithAll<ExitPoint, Transform>(), (ref ExitPoint ep, ref Transform et) => {
                        if (ep.IsActive) {
                            exitTarget = et.Position;
                            exitActive = true;
                        }
                    });
                    
                    if (exitActive)
                    {
                        // Only recalculate if target changed significantly (avoids flooding nav queue)
                        float targetDiff = Vector3.Distance(path.TargetPosition, exitTarget);
                        if (targetDiff > 5.0f || path.Nodes == null || path.Nodes.Count == 0)
                        {
                            path.TargetPosition = exitTarget;
                            path.NeedsRecalculation = true;
                        }
                        behavior.CurrentRole = AIRole.Scout;
                        behavior.CurrentState = AIState.Searching; // Don't chase enemies, just GO!
                    }
                }

                // --- Update State based on situation ---
                if (h.Current < h.Max * 0.3f && behavior.CurrentState != AIState.Retreating)
                {
                    behavior.CurrentState = AIState.Retreating;
                    behavior.StateTime = 0;
                }
                // EXIT RETREAT if healthy enough 🌿🛡️
                else if (behavior.CurrentState == AIState.Retreating && h.Current > h.Max * 0.5f)
                {
                    behavior.CurrentState = AIState.Searching; // Re-engage!
                }
                // Transition to Chasing when target found!
                else if (targetEntity != Entity.Null && behavior.CurrentState == AIState.Searching)
                {
                    // DON'T chase enemies if exit is active and we're a Scout heading there
                    if (!(behavior.CurrentRole == AIRole.Scout && _world.Has<Player>(self)))
                    {
                        behavior.CurrentState = AIState.Chasing;
                        behavior.StateTime = 0;
                    }
                }
                // Execute State Logic
                if (_world.Has<Dormant>(self))
                {
                    ref var dormant = ref _world.Get<Dormant>(self);
                    if (!dormant.IsAwake) 
                    {
                        // Check if a player is close enough to wake them up manually 
                        // (Backdrop for room-based triggers)
                        bool playerNear = false;
                        float wakeRange = dormant.WakeRange; // Capture for lambda
                        _world.Query(in _playerQuery, (ref Transform pt) => {
                            if (Vector3.Distance(pt.Position, myPos) < wakeRange) playerNear = true;
                        });

                        if (!playerNear) return; // STAY DORMANT 💤
                        dormant.IsAwake = true;
                        // Removed: Console AI wakeup log (perf)
                    }
                }

                switch (behavior.CurrentState)
                {
                    case AIState.Searching:
                        // No target? Patrol near spawn point (stay in room!)
                        if (behavior.StateTime > 5.0f)
                        {
                            if (_world.Has<Enemy>(self))
                            {
                                // 🏠 ROOM PATROL: Enemies wander within 15 units of spawn
                                Vector3 spawnBase = path.SpawnPosition;
                                float distFromHome = Vector3.Distance(myPos, spawnBase);
                                if (distFromHome > 30.0f)
                                {
                                    // Too far — return to spawn room
                                    path.TargetPosition = spawnBase;
                                }
                                else
                                {
                                    // Patrol within room (small random offset from spawn)
                                    path.TargetPosition = spawnBase + new Vector3(
                                        (float)(new Random().NextDouble() - 0.5) * 30.0f, 0,
                                        (float)(new Random().NextDouble() - 0.5) * 30.0f);
                                }
                                path.NeedsRecalculation = true;
                            }
                            else if (newRole != AIRole.Scout) // 🚩 GUARD: Don't overwrite Exit/Manual targets!
                            {
                                // 🎁 LOOT BRAIN: Check for nearby items first
                                Vector3 lootTarget = Vector3.Zero;
                                bool foundLoot = false;
                                _world.Query(new QueryDescription().WithAll<Transform>().WithAny<Diamond, HealthPack, Loot>(), (ref Transform lt) => {
                                    if (!foundLoot && Vector3.Distance(myPos, lt.Position) < 60.0f) {
                                        lootTarget = lt.Position;
                                        foundLoot = true;
                                    }
                                });

                                if (foundLoot) {
                                    path.TargetPosition = lootTarget;
                                } else {
                                    // Players can wander freely if no items nearby
                                    path.TargetPosition = myPos + new Vector3(new Random().Next(-40, 40), 0, new Random().Next(-40, 40));
                                }
                                path.NeedsRecalculation = true;
                            }
                            behavior.StateTime = 0;
                        }
                        break;

                    case AIState.Chasing:
                        // --- 🛸 TYPE-SPECIFIC ENEMY BEHAVIORS ---
                        if (_world.Has<Enemy>(self))
                        {
                            ref var enemy = ref _world.Get<Enemy>(self);
                            float optimalRange = enemy.AttackRange * 0.7f;
                            
                            switch (enemy.Type)
                            {
                                case EnemyType.Sniper:
                                    // Snipers stay far and kite 🎯
                                    if (actualDist < optimalRange * 1.5f)
                                    {
                                        Vector3 awayDir = Vector3.Normalize(myPos - targetPos);
                                        path.TargetPosition = myPos + awayDir * 15.0f;
                                        path.NeedsRecalculation = true;
                                    }
                                    break;
                                    
                                case EnemyType.Tank:
                                    // Tanks slowly advance, no stopping 🛡️
                                    if (actualDist > 8.0f)
                                    {
                                        path.TargetPosition = targetPos;
                                        path.NeedsRecalculation = true;
                                    }
                                    break;
                                    
                                case EnemyType.Swarmer:
                                    // Swarmers rush in but circle at close range 🏎️
                                    if (actualDist > 5.0f)
                                    {
                                        path.TargetPosition = targetPos;
                                        path.NeedsRecalculation = true;
                                    }
                                    else
                                    {
                                        // Circle strafe at close range
                                        enemy.StrafingTimer += dt;
                                        if (enemy.StrafingTimer > 1.5f)
                                        {
                                            enemy.StrafingDirection *= -1;
                                            enemy.StrafingTimer = 0;
                                        }
                                        Vector3 toTarget = Vector3.Normalize(targetPos - myPos);
                                        Vector3 strafe = new Vector3(-toTarget.Z, 0, toTarget.X) * enemy.StrafingDirection;
                                        path.TargetPosition = myPos + strafe * 8.0f;
                                        path.NeedsRecalculation = true;
                                    }
                                    break;
                                    
                                default: // Stalker - balanced strafe/advance
                                    if (actualDist > 18.0f)
                                    {
                                        // Close in but zig-zag
                                        enemy.StrafingTimer += dt;
                                        Vector3 toTarget = Vector3.Normalize(targetPos - myPos);
                                        Vector3 strafe = new Vector3(-toTarget.Z, 0, toTarget.X) * enemy.StrafingDirection * 0.5f;
                                        path.TargetPosition = myPos + (toTarget + strafe) * 10.0f;
                                        path.NeedsRecalculation = true;
                                        
                                        if (enemy.StrafingTimer > 2.0f)
                                        {
                                            enemy.StrafingDirection *= -1;
                                            enemy.StrafingTimer = 0;
                                        }
                                    }
                                    else if (actualDist < 10.0f)
                                    {
                                        // Back off and strafe
                                        Vector3 awayDir = Vector3.Normalize(myPos - targetPos);
                                        Vector3 strafe = new Vector3(-awayDir.Z, 0, awayDir.X) * enemy.StrafingDirection;
                                        path.TargetPosition = myPos + (awayDir + strafe) * 8.0f;
                                        path.NeedsRecalculation = true;
                                    }
                                    break;
                            }
                        }
                        else
                        {
                            // 🧠 BRAIN #2: HAZARD AVOIDANCE — dodge Molten/Frozen/Arcane elites!
                            Vector3 hazardRepulsion = Vector3.Zero;
                            Vector3 playerMovePos = myPos;
                            _world.Query(new QueryDescription().WithAll<Enemy, Transform, Health>(), 
                                (ref Enemy hzEnemy, ref Transform hzT, ref Health hzH) => {
                                if (hzH.IsDead || !hzEnemy.IsElite) return;
                                float hazDist = Vector3.Distance(playerMovePos, hzT.Position);
                                if (hazDist > 20.0f || hazDist < 0.1f) return;
                                
                                // Repulsion strength based on affix danger
                                float repelForce = hzEnemy.Affix switch {
                                    EliteAffix.Molten  => 12.0f, // Fire trails — stay away!
                                    EliteAffix.Frozen  => 15.0f, // Freeze pulse — big danger zone
                                    EliteAffix.Arcane  => 18.0f, // Rotating beam — very dangerous
                                    EliteAffix.Berserker => 10.0f, // Fast when enraged
                                    _ => 5.0f
                                };
                                
                                Vector3 awayFromHaz = Vector3.Normalize(playerMovePos - hzT.Position);
                                hazardRepulsion += awayFromHaz * (repelForce / (hazDist + 1.0f));
                            });
                            
                            // 🧠 AI BRAIN: LEARNED STRAFE + DODGE REACTION! 🏃💨
                            // Use learned strafe direction (75% bias) + some randomness
                            float randomSeed = (self.Id * 17 + (int)(_totalTime * 2)) % 10;
                            float strafeDir;
                            if (behavior.SuccessfulStrafeDir != 0 && Random.Shared.NextDouble() < 0.75)
                                strafeDir = behavior.SuccessfulStrafeDir > 0 ? 1.0f : -1.0f; // Use LEARNED direction!
                            else
                                strafeDir = (randomSeed > 5) ? 1.0f : -1.0f;
                            
                            // 🧠 Dodge cooldown — switch direction periodically
                            behavior.DodgeCooldown -= dt;
                            if (behavior.DodgeCooldown <= 0) {
                                strafeDir *= -1;
                                behavior.DodgeCooldown = 1.5f + (float)Random.Shared.NextDouble() * 2.0f;
                                behavior.DodgeDirection = (int)strafeDir;
                            }
                            
                            // Add random angle offset for unpredictability
                            float randomAngle = ((self.Id * 31 + (int)(_totalTime * 1.5f)) % 100) / 50.0f * MathF.PI;
                            
                            // 🧠 Feature #36: AI PROJECTILE DODGE — evade incoming bullets!
                            Vector3 dodgeImpulse = Vector3.Zero;
                            Vector3 dodgePos = myPos;
                            _world.Query(new QueryDescription().WithAll<Projectile, Transform>(), (ref Projectile dp, ref Transform dpt) => {
                                if (dp.OwnerId >= 0) return; // Skip player projectiles (owner >= 0 means player)
                                float projDist = Vector3.Distance(dodgePos, dpt.Position);
                                if (projDist < 12.0f && projDist > 1.0f)
                                {
                                    // Dodge perpendicular to projectile direction
                                    Vector3 projDir = Vector3.Normalize(dp.Velocity);
                                    Vector3 lateral = new Vector3(-projDir.Z, 0, projDir.X);
                                    dodgeImpulse += lateral * (12.0f - projDist) * 0.5f;
                                }
                            });
                            hazardRepulsion += dodgeImpulse;
                            
                            Vector3 toTarget = Vector3.Normalize(targetPos - myPos);
                            Vector3 baseStrafe = new Vector3(-toTarget.Z, 0, toTarget.X);
                            
                            // Rotate strafe direction randomly
                            Vector3 strafe = new Vector3(
                                baseStrafe.X * MathF.Cos(randomAngle) - baseStrafe.Z * MathF.Sin(randomAngle),
                                0,
                                baseStrafe.X * MathF.Sin(randomAngle) + baseStrafe.Z * MathF.Cos(randomAngle)
                            ) * strafeDir;
                            
                            // 🧠📚 ADAPTIVE: Use learned engagement distance!
                            float engageDist = behavior.PreferredEngageDistance; // 8-25u, learned from kills/deaths
                            float approachDist = engageDist + 6.0f;
                            
                            if (actualDist > approachDist)
                            {
                                // 🧠 FLANKING APPROACH — come in at angle, not head-on!
                                Vector3 flankDir = targetPos + strafe * 8.0f + hazardRepulsion;
                                path.TargetPosition = flankDir;
                                path.NeedsRecalculation = true;
                            }
                            else if (actualDist > engageDist * 0.5f)
                            {
                                // OPTIMAL RANGE — circle and shoot at learned distance! 🎯
                                path.TargetPosition = myPos + strafe * 12.0f + hazardRepulsion;
                                path.NeedsRecalculation = true;
                            }
                            else
                            {
                                // TOO CLOSE — back off to learned distance
                                Vector3 awayDir = Vector3.Normalize(myPos - targetPos);
                                path.TargetPosition = myPos + (awayDir * 0.6f + strafe * 0.5f) * 10.0f + hazardRepulsion;
                                path.NeedsRecalculation = true;
                            }
                        }
                        break;

                    case AIState.Flanking:
                        // Move to a side position relative to the target
                        Vector3 flankToTarget = Vector3.Normalize(targetPos - myPos);
                        Vector3 flankSide = new Vector3(-flankToTarget.Z, 0, flankToTarget.X); // Perpendicular
                        path.TargetPosition = targetPos + flankSide * 10.0f;
                        path.NeedsRecalculation = true;
                        break;

                    case AIState.Retreating:
                        // Run away from target
                        // THROTTLE RECALCULATION to prevent "Stuttering/Stuck" behavior 🛡️📉
                        // Only update path every 0.5 seconds
                        bool shouldRecalc = (behavior.StateTime < 0.1f) || ((int)(behavior.StateTime * 2.0f) > (int)((behavior.StateTime - 0.016f) * 2.0f));
                        
                        if (shouldRecalc)
                        {
                            Vector3 retreatTarget;
                            if (targetEntity != Entity.Null)
                            {
                                Vector3 fromTarget = Vector3.Normalize(myPos - targetPos);
                                retreatTarget = myPos + fromTarget * 20.0f;
                            }
                            else
                            {
                                // No target? Retreat to center or safe spot
                                float centerX = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize * 0.5f;
                                float centerZ = Engine.Services.MapCreator.Height * Engine.Services.MapCreator.TileSize * 0.5f;
                                retreatTarget = new Vector3(centerX, 0, centerZ); // Fallback to Map Center
                            }

                            // Ensure retreat target is actually a walkable spot! 🛡️
                            path.TargetPosition = Engine.Services.MapCreator.GetNearestSafeSpot(retreatTarget);

                            // TRAPPED CHECK ⚠️ (If Safe Spot is current spot, FLANK!)
                            if (Vector3.Distance(path.TargetPosition, myPos) < 3.0f) // Increased radius 3.0f
                            {
                                 Vector3 fromTarget = (targetEntity != Entity.Null) ? Vector3.Normalize(myPos - targetPos) : Vector3.UnitZ;
                                 Vector3 sideDir = Vector3.Normalize(Vector3.Cross(fromTarget, Vector3.UnitY));
                                 if (new Random().Next(2) == 0) sideDir = -sideDir;
                                 
                                 // Force a jump to the side
                                 path.TargetPosition = Engine.Services.MapCreator.GetNearestSafeSpot(myPos + sideDir * 15.0f);
                            }

                            path.NeedsRecalculation = true;
                        }
                        break;
                }

                // Shooting Logic (Automatic for AI agents) 🔫⚡
                // 💚 HEALER ABILITY — heals nearest wounded ally every 3s
                if (_world.Has<Enemy>(self))
                {
                    ref var healerEnemy = ref _world.Get<Enemy>(self);
                    if (healerEnemy.Type == EnemyType.Healer)
                    {
                        healerEnemy.AbilityTimer += dt;
                        if (healerEnemy.AbilityTimer >= healerEnemy.AbilityCooldown)
                        {
                            healerEnemy.AbilityTimer = 0;
                            float bestDist = 25.0f * 25.0f;
                            Entity bestAlly = Entity.Null;
                            Vector3 healerPos = myPos;
                            
                            _world.Query(new QueryDescription().WithAll<Enemy, Health, Transform>(), 
                                (Entity ally, ref Enemy ae, ref Health ah, ref Transform at) =>
                            {
                                if (ally.Id == self.Id) return;
                                if (ah.IsDead || ah.Current >= ah.Max) return;
                                float d = Vector3.DistanceSquared(healerPos, at.Position);
                                if (d < bestDist) { bestDist = d; bestAlly = ally; }
                            });
                            
                            if (bestAlly != Entity.Null && _world.IsAlive(bestAlly))
                            {
                                ref var allyHP = ref _world.Get<Health>(bestAlly);
                                ref var allyT = ref _world.Get<Transform>(bestAlly);
                                float healAmt = 20.0f;
                                allyHP.Current = Math.Min(allyHP.Current + healAmt, allyHP.Max);
                                _world.Create(
                                    new Transform(allyT.Position + Vector3.UnitY * 3.0f),
                                    new FloatingText($"+{(int)healAmt} HP", allyT.Position + Vector3.UnitY * 3.0f, new Vector4(0.2f, 1, 0.4f, 1), 1.0f),
                                    new Floating(allyT.Position.Y + 3.0f, 0.3f, 1.0f, 0.3f)
                                );
                            }
                        }
                    }
                }

                // 💀 ELITE AFFIX BEHAVIORS — Diablo-style champion mechanics!
                if (_world.Has<Enemy>(self) && _world.Has<Health>(self))
                {
                    ref var eliteEnemy = ref _world.Get<Enemy>(self);
                    if (eliteEnemy.IsElite)
                    {
                        ref var eliteHP = ref _world.Get<Health>(self);
                        float eliteHpPct = eliteHP.Current / eliteHP.Max;
                        
                        switch (eliteEnemy.Affix)
                        {
                            case EliteAffix.Molten:
                                // 🟠 Fire trail every 0.5s
                                eliteEnemy.AbilityTimer += dt;
                                if (eliteEnemy.AbilityTimer >= 0.5f)
                                {
                                    eliteEnemy.AbilityTimer = 0;
                                    Vector3 trailPos = myPos;
                                    _deferredAbilityCreates.Add(() => {
                                        _world.Create(
                                            new Transform(trailPos) { Scale = new Vector3(1.5f) },
                                            new MeshRenderer("sphere") { Color = new Vector4(1, 0.3f, 0, 0.7f) },
                                            new Particle(Vector3.UnitY * 2f, new Vector4(1, 0.1f, 0, 0), 0.8f, 0),
                                            new Lifetime(0.8f));
                                    });
                                }
                                break;
                                
                            case EliteAffix.Frozen:
                                // 🔵 Freeze pulse every 4s — slows nearby players
                                eliteEnemy.AbilityTimer += dt;
                                if (eliteEnemy.AbilityTimer >= 4.0f)
                                {
                                    eliteEnemy.AbilityTimer = 0;
                                    Vector3 freezePos = myPos;
                                    // Slow nearby players
                                    _world.Query(in _playerQuery, (ref Player p, ref Transform pt) => {
                                        if (Vector3.Distance(pt.Position, freezePos) < 20.0f)
                                        {
                                            p.Speed *= 0.5f; // 50% slow!
                                        }
                                    });
                                    _deferredAbilityCreates.Add(() => {
                                        // Freeze ring VFX
                                        for (int fi = 0; fi < 6; fi++)
                                        {
                                            float fAngle = fi * (MathF.PI * 2f / 6f);
                                            Vector3 fDir = new Vector3(MathF.Cos(fAngle), 0, MathF.Sin(fAngle));
                                            _world.Create(
                                                new Transform(freezePos + fDir * 5f) { Scale = new Vector3(1.5f) },
                                                new MeshRenderer("sphere") { Color = new Vector4(0.3f, 0.6f, 1, 0.8f) },
                                                new Particle(fDir * 8f + Vector3.UnitY * 2f, new Vector4(0.3f, 0.6f, 1, 0), 0.5f, 0),
                                                new Lifetime(0.5f));
                                        }
                                        _world.Create(new Transform(freezePos + Vector3.UnitY * 3f),
                                            new FloatingText("❄️ FROZEN!", freezePos + Vector3.UnitY * 3f, new Vector4(0.3f, 0.6f, 1, 1), 1.5f),
                                            new Floating(freezePos.Y + 3f, 0.3f, 1f, 0.3f));
                                    });
                                }
                                break;
                                
                            case EliteAffix.Berserker:
                                // 🔴 Below 30% HP: 2x speed + 2x damage (permanent once triggered)
                                if (eliteHpPct <= 0.3f && eliteEnemy.Tier < 100)
                                {
                                    eliteEnemy.Tier += 100; // Mark triggered
                                    eliteEnemy.MoveSpeed *= 2.0f;
                                    
                                    Vector3 ragePos = myPos;
                                    _deferredAbilityCreates.Add(() => {
                                        _world.Create(new Transform(ragePos + Vector3.UnitY * 4f),
                                            new FloatingText("🔴 BERSERKER RAGE!", ragePos + Vector3.UnitY * 4f, new Vector4(1, 0.1f, 0, 1), 2.5f),
                                            new Floating(ragePos.Y + 4f, 0.5f, 1.5f, 0.5f));
                                    });
                                    
                                    // Boost weapon damage
                                    if (_world.Has<WeaponTier>(self))
                                    {
                                        ref var wt = ref _world.Get<WeaponTier>(self);
                                        wt.DamageMultiplier *= 2.0f;
                                    }
                                }
                                break;
                                
                            case EliteAffix.Vampiric:
                                // 🟢 Heal 20% of damage dealt (per tick, flat regen)
                                if (eliteHP.Current < eliteHP.Max)
                                {
                                    float vampHeal = eliteHP.Max * 0.01f * dt; // 1% HP/sec passive regen
                                    eliteHP.Current = MathF.Min(eliteHP.Current + vampHeal, eliteHP.Max);
                                }
                                break;
                                
                            case EliteAffix.Shielded:
                                // ⬜ Immune every 8s for 2s
                                eliteEnemy.AbilityTimer += dt;
                                if (eliteEnemy.AbilityTimer >= 8.0f && eliteEnemy.AbilityTimer < 10.0f)
                                {
                                    // During immunity window, heal damage taken
                                    eliteHP.Current = eliteHP.Max;
                                    if (eliteEnemy.AbilityTimer >= 8.0f && eliteEnemy.AbilityTimer < 8.0f + dt)
                                    {
                                        Vector3 shieldPos = myPos;
                                        _deferredAbilityCreates.Add(() => {
                                            _world.Create(new Transform(shieldPos + Vector3.UnitY * 3f),
                                                new FloatingText("⬜ SHIELD!", shieldPos + Vector3.UnitY * 3f, new Vector4(1, 1, 1, 1), 2.0f),
                                                new Floating(shieldPos.Y + 3f, 0.3f, 1f, 0.3f));
                                        });
                                    }
                                }
                                if (eliteEnemy.AbilityTimer >= 10.0f)
                                    eliteEnemy.AbilityTimer = 0;
                                break;
                                
                            case EliteAffix.Arcane:
                                // 🟣 Spawn rotating beam particles every 2s
                                eliteEnemy.AbilityTimer += dt;
                                if (eliteEnemy.AbilityTimer >= 2.0f)
                                {
                                    eliteEnemy.AbilityTimer = 0;
                                    Vector3 arcPos = myPos;
                                    float arcAngle = _totalTime * 2.0f; // Rotating
                                    _deferredAbilityCreates.Add(() => {
                                        for (int ai = 0; ai < 4; ai++)
                                        {
                                            float a = arcAngle + ai * (MathF.PI / 2f);
                                            Vector3 beamDir = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                                            _world.Create(
                                                new Transform(arcPos + beamDir * 4f) { Scale = new Vector3(0.8f) },
                                                new MeshRenderer("sphere") { Color = new Vector4(0.7f, 0.2f, 1, 0.9f) },
                                                new Particle(beamDir * 12f, new Vector4(0.7f, 0.2f, 1, 0), 0.5f, 0),
                                                new Lifetime(0.5f));
                                        }
                                    });
                                }
                                break;
                        }
                    }
                }

                // ✨ TELEPORTER BLINK — random reposition every 4s
                if (_world.Has<Enemy>(self))
                {
                    ref var teleEnemy = ref _world.Get<Enemy>(self);
                    if (teleEnemy.Type == EnemyType.Teleporter)
                    {
                        teleEnemy.AbilityTimer += dt;
                        if (teleEnemy.AbilityTimer >= teleEnemy.AbilityCooldown)
                        {
                            teleEnemy.AbilityTimer = 0;
                            Vector3 oldPos = myPos;
                            
                            // Random offset within 20u
                            float angle = (float)(new Random().NextDouble() * Math.PI * 2);
                            float dist = 10.0f + (float)(new Random().NextDouble() * 10.0f);
                            Vector3 newPos = myPos + new Vector3(MathF.Cos(angle) * dist, 0, MathF.Sin(angle) * dist);
                            newPos = Engine.Services.MapCreator.GetNearestSafeSpot(newPos);
                            
                            // Apply teleport
                            selfT.Position = newPos;
                            if (_world.Has<AIPath>(self))
                            {
                                ref var tp = ref _world.Get<AIPath>(self);
                                tp.TargetPosition = newPos;
                                tp.NeedsRecalculation = true;
                            }
                            
                            // VFX: cyan flash at old and new position
                            _world.Create(
                                new Transform(oldPos) { Scale = new Vector3(3.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(0, 1, 1, 0.8f) },
                                new Particle(Vector3.UnitY * 3f, new Vector4(0, 1, 1, 0), 0.4f, 0),
                                new Lifetime(0.4f)
                            );
                            _world.Create(
                                new Transform(newPos) { Scale = new Vector3(3.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(0, 1, 1, 0.8f) },
                                new Particle(Vector3.UnitY * 3f, new Vector4(0, 1, 1, 0), 0.4f, 0),
                                new Lifetime(0.4f)
                            );
                        }
                    }
                }

                // 🐂 CHARGER RUSH — sprint toward target at 2x speed every 6s
                if (_world.Has<Enemy>(self) && targetEntity != Entity.Null)
                {
                    ref var chargeEnemy = ref _world.Get<Enemy>(self);
                    if (chargeEnemy.Type == EnemyType.Charger)
                    {
                        chargeEnemy.AbilityTimer += dt;
                        float chargeDist = Vector3.Distance(myPos, targetPos);
                        if (chargeEnemy.AbilityTimer >= chargeEnemy.AbilityCooldown && chargeDist < 50.0f)
                        {
                            chargeEnemy.AbilityTimer = 0;
                            Vector3 chargeDir = Vector3.Normalize(targetPos - myPos);
                            float rushDist = Math.Min(chargeDist, 30.0f);
                            Vector3 rushTarget = myPos + chargeDir * rushDist;
                            rushTarget = Engine.Services.MapCreator.GetNearestSafeSpot(rushTarget);
                            selfT.Position = Vector3.Lerp(myPos, rushTarget, 0.7f);
                            if (_world.Has<AIPath>(self))
                            {
                                ref var cp = ref _world.Get<AIPath>(self);
                                cp.TargetPosition = rushTarget;
                                cp.NeedsRecalculation = true;
                            }
                            Vector3 chargeVfxPos = myPos;
                            _deferredAbilityCreates.Add(() => {
                                _world.Create(new Transform(chargeVfxPos) { Scale = new Vector3(2.0f) },
                                    new MeshRenderer("sphere") { Color = new Vector4(1, 0.2f, 0, 0.7f) },
                                    new Particle(chargeDir * 5f, new Vector4(1, 0.2f, 0, 0), 0.3f, 0), new Lifetime(0.3f));
                                _world.Create(new Transform(chargeVfxPos + Vector3.UnitY * 3.0f),
                                    new FloatingText("🐂 CHARGE!", chargeVfxPos + Vector3.UnitY * 3.0f, new Vector4(1, 0.3f, 0, 1), 1.2f),
                                    new Floating(chargeVfxPos.Y + 3.0f, 0.4f, 1.0f, 0.4f));
                            });
                        }
                    }
                }
                
                // 👹 SUMMONER — spawn 1 swarmer minion every 8s
                if (_world.Has<Enemy>(self))
                {
                    ref var sumEnemy = ref _world.Get<Enemy>(self);
                    if (sumEnemy.Type == EnemyType.Summoner)
                    {
                        sumEnemy.AbilityTimer += dt;
                        if (sumEnemy.AbilityTimer >= sumEnemy.AbilityCooldown)
                        {
                            sumEnemy.AbilityTimer = 0;
                            var sumFaction = _world.Has<Faction>(self) ? _world.Get<Faction>(self) : new Faction(FactionType.Enemy);
                            int sumTeamId = sumEnemy.TeamId;
                            Vector3 sumPos = myPos;
                            float sAngle = (float)(Random.Shared.NextDouble() * Math.PI * 2);
                            Vector3 minionPos = Engine.Services.MapCreator.GetNearestSafeSpot(
                                sumPos + new Vector3(MathF.Cos(sAngle) * 5f, 0, MathF.Sin(sAngle) * 5f));
                            
                            _deferredAbilityCreates.Add(() => {
                                var minionEnemy = new Enemy(EnemyType.Swarmer);
                                minionEnemy.TeamId = sumTeamId;
                                _world.Create(new Transform(minionPos) { Scale = new Vector3(0.7f) },
                                    new Health(30.0f), minionEnemy, sumFaction,
                                    new MeshRenderer("cube") { Color = new Vector4(0.6f, 0.2f, 0.8f, 1) },
                                    new WeaponTier(WeaponType.Rapid, 1), new AIBehavior());
                                _world.Create(new Transform(sumPos + Vector3.UnitY * 3.0f),
                                    new FloatingText("👹 SUMMON!", sumPos + Vector3.UnitY * 3.0f, new Vector4(0.6f, 0.2f, 0.8f, 1), 1.5f),
                                    new Floating(sumPos.Y + 3.0f, 0.4f, 1.2f, 0.4f));
                            });
                        }
                    }
                }

                // 👑 BOSS PHASE TRANSITIONS — Hades-style escalation!
                if (_world.Has<Enemy>(self) && _world.Has<Health>(self))
                {
                    ref var bossEnemy = ref _world.Get<Enemy>(self);
                    if (bossEnemy.IsBoss)
                    {
                        ref var bossHP = ref _world.Get<Health>(self);
                        float hpPercent = bossHP.Current / bossHP.Max;
                        
                        // Phase 2 trigger: 66% HP — summon minions, move faster
                        if (hpPercent <= 0.66f && bossEnemy.Tier < 10) // Tier < 10 = hasn't triggered Phase 2 yet
                        {
                            bossEnemy.Tier += 10; // Mark Phase 2 triggered
                            bossEnemy.MoveSpeed *= 1.5f; // 50% faster!
                            
                            var bossFaction = _world.Has<Faction>(self) ? _world.Get<Faction>(self) : new Faction(FactionType.Enemy);
                            int bossTeam = bossEnemy.TeamId;
                            Vector3 bossPos = myPos;
                            
                            _deferredAbilityCreates.Add(() => {
                                // Spawn 2 minions
                                for (int i = 0; i < 2; i++)
                                {
                                    float a = (float)(Random.Shared.NextDouble() * Math.PI * 2);
                                    Vector3 mPos = Engine.Services.MapCreator.GetNearestSafeSpot(
                                        bossPos + new Vector3(MathF.Cos(a) * 8f, 0, MathF.Sin(a) * 8f));
                                    var minion = new Enemy(EnemyType.Stalker);
                                    minion.TeamId = bossTeam;
                                    _world.Create(new Transform(mPos) { Scale = new Vector3(0.8f) },
                                        new Health(60.0f), minion, bossFaction,
                                        new MeshRenderer("cube") { Color = new Vector4(1, 0.5f, 0, 1) },
                                        new WeaponTier(WeaponType.Rapid, 2), new AIBehavior());
                                }
                                _world.Create(new Transform(bossPos + Vector3.UnitY * 5.0f),
                                    new FloatingText("⚠️ PHASE 2 — MINIONS!", bossPos + Vector3.UnitY * 5.0f, new Vector4(1, 0.5f, 0, 1), 2.5f),
                                    new Floating(bossPos.Y + 5.0f, 0.5f, 1.5f, 0.5f));
                            });
                        }
                        
                        // Phase 3 trigger: 33% HP — AOE fire ring + enraged
                        if (hpPercent <= 0.33f && bossEnemy.Tier < 20) // Tier < 20 = hasn't triggered Phase 3
                        {
                            bossEnemy.Tier += 10; // Mark Phase 3 triggered
                            bossEnemy.MoveSpeed *= 1.3f; // Even faster!
                            
                            Vector3 bossPos3 = myPos;
                            _deferredAbilityCreates.Add(() => {
                                _world.Create(new Transform(bossPos3 + Vector3.UnitY * 6.0f),
                                    new FloatingText("🔥🔥 PHASE 3 — ENRAGED! 🔥🔥", bossPos3 + Vector3.UnitY * 6.0f, new Vector4(1, 0.1f, 0, 1), 3.0f),
                                    new Floating(bossPos3.Y + 6.0f, 0.5f, 1.5f, 0.5f));
                            });
                        }
                        
                        // Phase 3 active: AOE fire ring every 5s
                        if (bossEnemy.Tier >= 20)
                        {
                            bossEnemy.AbilityTimer += dt;
                            if (bossEnemy.AbilityTimer >= 5.0f)
                            {
                                bossEnemy.AbilityTimer = 0;
                                Vector3 firePos = myPos;
                                _deferredAbilityCreates.Add(() => {
                                    // Spawn 8 fire particles in a ring
                                    for (int fi = 0; fi < 8; fi++)
                                    {
                                        float fAngle = fi * (MathF.PI * 2f / 8f);
                                        Vector3 fDir = new Vector3(MathF.Cos(fAngle), 0, MathF.Sin(fAngle));
                                        _world.Create(
                                            new Transform(firePos + fDir * 3.0f) { Scale = new Vector3(2.0f) },
                                            new MeshRenderer("sphere") { Color = new Vector4(1, 0.3f, 0, 0.9f) },
                                            new Particle(fDir * 15.0f, new Vector4(1, 0.1f, 0, 0), 0.6f, 0),
                                            new Lifetime(0.6f));
                                    }
                                });
                            }
                        }
                    }
                }

                // Shooting Logic continues 🔫⚡
                if (targetEntity != Entity.Null)
                {
                    bool isEnemy = _world.Has<Enemy>(self);
                    bool isAIPlayer = _world.Has<Player>(self);
                    
                    if (isEnemy || isAIPlayer)
                    {
                        float attackRange = 25.0f; // Default range for players
                        float fireRate = 0.5f;     // Standard cooldown

                        if (isEnemy)
                        {
                            ref var enemy = ref _world.Get<Enemy>(self);
                            attackRange = enemy.AttackRange;
                            fireRate = enemy.FireRate;
                        }
                        if (isEnemy)
                        {
                            ref var enemy = ref _world.Get<Enemy>(self);
                            attackRange = enemy.AttackRange;
                            fireRate = enemy.FireRate;
                        }
                        
                        // PLAYERS: Allow auto-shooting as a FALLBACK if Brain isn't firing! 🧠🔫
                        // This prevents "pacifist" bug when brain connection is laggy or training is early.
                        WeaponTier wt = _world.Has<WeaponTier>(self) ? _world.Get<WeaponTier>(self) : new WeaponTier(WeaponType.Standard, 1);
                        
                        // Super Ammo handled in GameLogicSystem for Players. 
                        // Enemies don't get Super Ammo yet.

                        // Fire rate - AI players get SearingRounds passive bonus! 🔥
                        float actualFireRate = isAIPlayer ? 0.35f : fireRate;
                        // 🎲 Feature #4: SearingRounds passive → faster fire rate!
                        if (isAIPlayer && _world.Has<Player>(self)) {
                            var frp = _world.Get<Player>(self);
                            actualFireRate *= frp.FireRateBonus; // 0.5-1.0x (lower = faster)
                        }
                        float lastFire = GetLastFireTime(self);
                        float timeSinceLastFire = _totalTime - lastFire;
                        
                        // SAFEGUARD: If timing is corrupt (negative or very large), reset it
                        if (timeSinceLastFire < 0 || timeSinceLastFire > 100.0f || !float.IsFinite(timeSinceLastFire))
                        {
                            timeSinceLastFire = actualFireRate + 1.0f; // Force allow shooting
                            SetLastFireTime(self, _totalTime - 1.0f); // Fix the corrupt timer
                        }

                        if (actualDist <= attackRange && actualDist > 0.5f && timeSinceLastFire >= actualFireRate)
                        {
                            // Aim at target (flat)
                            Vector3 diff = targetPos - selfT.Position;
                            diff.Y = 0;
                            if (diff.LengthSquared() < 0.1f) return;
                            
                            var shootDir = Vector3.Normalize(diff);
                            if (!float.IsFinite(shootDir.X)) return;
                            
                            // LINE OF SIGHT CHECK 🛰️
                            bool hasLOS = true;

                            if (isAIPlayer)
                            {
                                try 
                                {
                                    // PLAYERS: Use Precise Physics Raycast (Fixes corner blocking) 🎯
                                    // Cast from slight offset to avoid self-collision issues
                                    float rayDist = Math.Min(actualDist, 60.0f);
                                    var (hitT, hitEnt, hitN) = _physics.RaycastEntity(selfT.Position + Vector3.UnitY * 0.5f, shootDir, rayDist, self);
                                    
                                    if (hitEnt != Entity.Null && hitEnt != targetEntity)
                                    {
                                        // CRITICAL: Ensure entity handles are valid before accessing 🛡️
                                        if (_world.IsAlive(hitEnt) && _world.Has<RigidBody>(hitEnt))
                                        {
                                            var rbType = _world.Get<RigidBody>(hitEnt).Type;
                                            if (rbType == BodyType.Static)
                                            {
                                                hasLOS = false; // Blocked by Wall!
                                            }
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    // Removed: Console raycast error log (perf)
                                    hasLOS = true; // Fallback to allow shooting if physics fails
                                }
                            }
                            else
                            {
                                // ENEMIES: Thorough tile-stepping LOS — checks EVERY tile along path! 🧱
                                float tileSize = Engine.Services.MapCreator.TileSize;
                                var mapData = Engine.Services.MapCreator.MapData;
                                int mapW = Engine.Services.MapCreator.Width;
                                int mapH = Engine.Services.MapCreator.Height;
                                
                                // Step through every tile along the ray
                                float stepSize = tileSize * 0.5f; // Half-tile steps for accuracy
                                float totalDist = Vector3.Distance(selfT.Position, targetPos);
                                int steps = Math.Max(2, (int)(totalDist / stepSize));
                                
                                for (int s = 1; s < steps; s++)
                                {
                                    float t = (float)s / steps;
                                    Vector3 checkPoint = Vector3.Lerp(selfT.Position, targetPos, t);
                                    int tx = (int)(checkPoint.X / tileSize);
                                    int tz = (int)(checkPoint.Z / tileSize);
                                    if (tx >= 0 && tx < mapW && tz >= 0 && tz < mapH)
                                    {
                                        if (mapData[tx, tz] == 1) // Wall!
                                        {
                                            hasLOS = false;
                                            break;
                                        }
                                    }
                                }
                            }
                            
                            if (!hasLOS) return; // LOS Blocked 🧱
                            
                            
                            // DEFAULT SPAWN POS (Center of entity)
                            Vector3 spawnPos = selfT.Position;

                            // --- 🚢 NAVAL COMBAT LOGIC ---
                            if (_world.Has<ShipComponent>(self))
                            {
                                ref var ship = ref _world.Get<ShipComponent>(self);
                                Vector3 forward = Vector3.Transform(Vector3.UnitZ, selfT.Rotation);
                                Vector3 right = Vector3.Transform(Vector3.UnitX, selfT.Rotation);
                                
                                // Broadside Check: Is target to the left or right?
                                float dotSide = Vector3.Dot(shootDir, right);
                                float dotForward = Vector3.Dot(shootDir, forward);
                                
                                // Broadsides fire when target is between 60° and 120° relative to forward
                                bool isInBroadsideArc = Math.Abs(dotForward) < 0.5f; 
                                
                                if (ship.Type == ShipType.Battleship || ship.Type == ShipType.Destroyer)
                                {
                                    if (!isInBroadsideArc) return; // Wait until ship is parallel to target
                                    
                                    // Fire from the side nearest to the target
                                    Vector3 fireSide = (dotSide > 0) ? right : -right;
                                    spawnPos = selfT.Position + fireSide * 5.0f;
                                    shootDir = fireSide; // Fire straight out from the side
                                }
                                else if (ship.Type == ShipType.TorpedoBoat || ship.Type == ShipType.Submarine)
                                {
                                    // Torpedoes fire forward but have long cooldowns
                                    actualFireRate *= 3.0f; 
                                }
                            }

                            // Spawn projectile
                            spawnPos.Y = selfT.Position.Y; // Keep at player height
                            
                            if (isAIPlayer)
                            {
                                ref var p = ref _world.Get<Player>(self);
                                GameEngine.Instance?.SpawnProjectile(spawnPos, shootDir, p.PlayerId, self.Id, myFaction, wt);
                            }
                            else
                            {
                                // 🔫 ENTER THE GUNGEON — Enemy shot patterns per type!
                                if (isEnemy && _world.Has<Enemy>(self))
                                {
                                    var shotEnemy = _world.Get<Enemy>(self);
                                    switch (shotEnemy.Type)
                                    {
                                        case EnemyType.Tank:
                                            // TRIPLE SPREAD — 3 projectiles in 15° arc
                                            for (int si = -1; si <= 1; si++)
                                            {
                                                float spreadAngle = si * 0.26f; // ~15°
                                                Vector3 spreadDir = Vector3.Transform(shootDir, 
                                                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, spreadAngle));
                                                GameEngine.Instance?.SpawnProjectile(spawnPos, spreadDir, 0, self.Id, myFaction, wt);
                                            }
                                            break;
                                            
                                        case EnemyType.Charger:
                                            // SHOTGUN BURST — 5 pellets in tight cone
                                            for (int ci = 0; ci < 5; ci++)
                                            {
                                                float cAngle = (ci - 2) * 0.12f; // ~7° per pellet
                                                Vector3 cDir = Vector3.Transform(shootDir,
                                                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, cAngle));
                                                GameEngine.Instance?.SpawnProjectile(spawnPos, cDir, 0, self.Id, myFaction, wt);
                                            }
                                            break;
                                            
                                        case EnemyType.Assassin:
                                            // DUAL RAPID — 2 shots offset
                                            Vector3 rightOffset = Vector3.Cross(shootDir, Vector3.UnitY) * 1.5f;
                                            GameEngine.Instance?.SpawnProjectile(spawnPos + rightOffset, shootDir, 0, self.Id, myFaction, wt);
                                            GameEngine.Instance?.SpawnProjectile(spawnPos - rightOffset, shootDir, 0, self.Id, myFaction, wt);
                                            break;
                                            
                                        default:
                                            // Single shot (Swarmer, Stalker, Healer, Sniper, etc.)
                                            GameEngine.Instance?.SpawnProjectile(spawnPos, shootDir, 0, self.Id, myFaction, wt);
                                            break;
                                    }
                                }
                                else
                                {
                                    GameEngine.Instance?.SpawnProjectile(spawnPos, shootDir, 0, self.Id, myFaction, wt);
                                }
                            }
                            
                            SetLastFireTime(self, _totalTime);
                        }
                    }
                }
            });
            
            // 🔥 Flush deferred enemy ability creates (SAFE — outside all queries)
            foreach (var action in _deferredAbilityCreates) action();
            _deferredAbilityCreates.Clear();
        }

        private float GetLastFireTime(Entity e)
        {
            if (_world.Has<Enemy>(e)) return _world.Get<Enemy>(e).LastFireTime;
            if (_world.Has<Player>(e)) return _world.Get<Player>(e).LastShootTime;
            return 0;
        }

        private void SetLastFireTime(Entity e, float time)
        {
            if (_world.Has<Enemy>(e)) _world.Get<Enemy>(e).LastFireTime = time;
            if (_world.Has<Player>(e)) _world.Get<Player>(e).LastShootTime = time;
        }

        private int GetPlayerId(Entity e)
        {
            if (_world.Has<Player>(e)) return _world.Get<Player>(e).PlayerId;
            return 0;
        }
    }
}
