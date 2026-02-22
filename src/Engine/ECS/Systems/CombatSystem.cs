using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class CombatSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private float _totalTime = 0;
        private QueryDescription _allDynamicQuery = new QueryDescription().WithAll<Transform, RigidBody>();
        private QueryDescription _constructionQuery = new QueryDescription().WithAll<Construction, Transform>();
        private QueryDescription _playerQuery = new QueryDescription().WithAll<Transform, Player>();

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
                new Construction() { Progress = 0, Speed = 15.0f, TargetScale = Vector3.One * 6.0f },
                new Lifetime(0.15f)
            );

            // 2. PLASMA SHOCKWAVE
            _world.Create(
                new Shared.Components.Transform(center) { Scale = Vector3.One * 2.0f },
                new MeshRenderer("sphere") { Color = new Vector4(color.X, color.Y, color.Z, 0.4f) },
                new Particle(Vector3.Zero, new Vector4(color.X, color.Y, color.Z, 0.0f), 0.3f, 0f),
                new Construction() { Progress = 0, Speed = 4.0f, TargetScale = Vector3.One * 15.0f },
                new Lifetime(0.3f)
            );

            // 3. OBSIDIAN SHARDS - REMOVED (User Request) 🛡️❌
            // Code block for shards removed to prevent "White Cube" artifacts.
            var rnd = new Random(); // Restore Random for subsequent effects

            // 4. LINGERING SMOKE
            for (int i = 0; i < 15; i++)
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
                Console.WriteLine($"[Combat] PROCESSING DEATH for Entity {e.Id}. IsPlayer: {isPlayer}");

                if (isPlayer)
                {
                    // --- 💀 PERMADEATH: FLUSH & RESPAWN ---
                    // We destroy the entity so the GameEngine loop respawns it fresh 
                    // This ensures full state reset and proper position spawn.
                    Console.WriteLine($"[Combat] 💀 PLAYER {e.Id} DIED. Initiating Respawn Protocol.");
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
                // --------------------------------------

                // Simple logic: Find the nearest target that isn't on my team
                Entity targetEntity = Entity.Null;
                Vector3 targetPos = Vector3.Zero;
                float minTargetDist = float.MaxValue;

                var targetQuery = new QueryDescription().WithAll<Faction, Transform, Health>();
                _world.Query(in targetQuery, (Entity other, ref Faction otherFaction, ref Transform otherT, ref Health otherH) =>
                {
                    if (self == other) return;
                    if (otherFaction.Type == myFaction) return;
                    if (otherH.IsDead) return;

                    float distSq = Vector3.DistanceSquared(myPos, otherT.Position); // Use Squared for speed 🏎️⚡
                    if (distSq < minTargetDist)
                    {
                        minTargetDist = distSq;
                        targetPos = otherT.Position;
                        targetEntity = other;
                    }
                });
                
                float actualDist = MathF.Sqrt(minTargetDist); // Final distance for logic

                // --- 💣 BOMBER DETONATION LOGIC ---
                if (_world.Has<Enemy>(self))
                {
                    ref var enemy = ref _world.Get<Enemy>(self);
                    if (enemy.Type == EnemyType.Bomber && targetEntity != Entity.Null && actualDist < 3.5f)
                    {
                        // SUICIDE EXPLOSION!
                        Console.WriteLine($"[Combat] 💣 BOMBER DETONATION at {myPos}!");
                        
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
                                    Console.WriteLine($"[Combat] 💥 Player {p.PlayerId} took {blastDamage * damageFalloff:F1} blast damage!");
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
                
                if (behavior.RoleSwitchCooldown <= 0 && _world.Has<Player>(self))
                {
                    // --- 🎭 DYNAMIC ROLE SELECTION ---
                    // Restored 5-Role System with Stability Hysteresis 🛡️
                    
                    AIRole newRole = behavior.CurrentRole;
                    float healthRatio = h.Current / h.Max;
                    
                    // 1. Gather Context
                    int nearbyEnemies = 0;
                    int nearbyPickups = 0;
                    Vector3 pPos = myPos;
                    
                    // weapon context 🔫
                    var wt = _world.Has<WeaponTier>(self) ? _world.Get<WeaponTier>(self) : new WeaponTier(WeaponType.Standard, 1);

                    // Efficient proximity check
                    var enemyCheck = new QueryDescription().WithAll<Enemy, Transform, Health>();
                    _world.Query(in enemyCheck, (ref Transform et, ref Health eh) => {
                        if (!eh.IsDead && Vector3.Distance(pPos, et.Position) < 25.0f) nearbyEnemies++;
                    });
                    
                    var lootCheck = new QueryDescription().WithAll<Loot, Transform>();
                    _world.Query(in lootCheck, (ref Transform lt) => {
                        if (Vector3.Distance(pPos, lt.Position) < 20.0f) nearbyPickups++;
                    });

                    // 2. Determine Optimal Role based on Priorities 🧠
                    if (healthRatio < 0.30f)
                    {
                        newRole = AIRole.Defender; // CRITICAL: Survival priority (<30%) 🛡️
                    }
                    else if (healthRatio < 0.60f && nearbyPickups > 0)
                    {
                        newRole = AIRole.Scavenger; // DAMAGED: Seek health (<60%) 💊
                    }
                    else if (wt.Type == WeaponType.Shotgun && nearbyEnemies > 0)
                    {
                         newRole = AIRole.Berserker; // SHOTGUN: Close distance! 🩸🔫
                    }
                    else if (nearbyEnemies >= 4)
                    {
                        newRole = AIRole.Defender; // OUTNUMBERED: Play safe 🛡️
                    }
                    else if (healthRatio > 0.85f && nearbyEnemies >= 2)
                    { 
                        newRole = AIRole.Berserker; // HEALTHY & SURROUNDED: Rip and Tear! (Requires 2+ enemies) 🩸
                    }
                    else if (nearbyEnemies > 0)
                    {
                        // Sniper prefers Hunter (Kiting)
                        // Plasma/Standard default to Hunter
                        newRole = AIRole.Hunter; // COMBAT: Standard engagement 🔫
                    }
                    else if (nearbyPickups > 0)
                    {
                        newRole = AIRole.Scavenger; // SAFE & LOOT: Grab items 💎
                    }
                    else
                    {
                        newRole = AIRole.Scout; // IDLE: Explore map 🗺️
                    }

                    // 3. Apply Change if Different
                    if (newRole != behavior.CurrentRole)
                    {
                        behavior.CurrentRole = newRole;
                        behavior.RoleSwitchCooldown = 5.0f; // 5s Lock to prevent flip-flopping ⏳
                        
                        var p = _world.Get<Player>(self);
                        Console.WriteLine($"[Role] Player {p.PlayerId} Adapted: {newRole} (HP: {(int)(healthRatio*100)}%, E: {nearbyEnemies})");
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
                    behavior.CurrentState = AIState.Chasing;
                    behavior.StateTime = 0;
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
                        Console.WriteLine($"[AI] Enemy {self.Id} WOKE UP! 👁️✨");
                    }
                }

                switch (behavior.CurrentState)
                {
                    case AIState.Searching:
                        // No target? Just stay put or move to a random spot
                        if (behavior.StateTime > 5.0f) // Idle briefly then move
                        {
                            path.TargetPosition = new Vector3(new Random().Next(-50, 50), 0, new Random().Next(-50, 50));
                            path.NeedsRecalculation = true;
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
                            // Non-enemy AI (players) - RANDOMIZED EVASIVE MOVEMENT! 🏃💨
                            // Use entity ID + time-based randomization for unpredictable dodging
                            float randomSeed = (self.Id * 17 + (int)(_totalTime * 2)) % 10;
                            float strafeDir = (randomSeed > 5) ? 1.0f : -1.0f;
                            
                            // Add random angle offset for even more unpredictability
                            float randomAngle = ((self.Id * 31 + (int)(_totalTime * 1.5f)) % 100) / 50.0f * MathF.PI;
                            
                            Vector3 toTarget = Vector3.Normalize(targetPos - myPos);
                            Vector3 baseStrafe = new Vector3(-toTarget.Z, 0, toTarget.X);
                            
                            // Rotate strafe direction randomly
                            Vector3 strafe = new Vector3(
                                baseStrafe.X * MathF.Cos(randomAngle) - baseStrafe.Z * MathF.Sin(randomAngle),
                                0,
                                baseStrafe.X * MathF.Sin(randomAngle) + baseStrafe.Z * MathF.Cos(randomAngle)
                            ) * strafeDir;
                            
                            if (actualDist > 15.0f)
                            {
                                // Close in with random strafing
                                path.TargetPosition = targetPos + strafe * 8.0f;
                                path.NeedsRecalculation = true;
                            }
                            else if (actualDist > 6.0f)
                            {
                                // CIRCLE the target at optimal range!
                                path.TargetPosition = myPos + strafe * 15.0f;
                                path.NeedsRecalculation = true;
                            }
                            else
                            {
                                // EVASIVE RETREAT with random direction!
                                Vector3 awayDir = Vector3.Normalize(myPos - targetPos);
                                path.TargetPosition = myPos + (awayDir * 0.7f + strafe * 0.5f) * 12.0f;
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

                        // Fire rate - enemies fire slower! 🛡️
                        float actualFireRate = isAIPlayer ? 0.35f : fireRate; // Use enemy's fire rate 🛡️⚔️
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
                                    Console.WriteLine($"[CombatSystem] Raycast Error: {ex.Message} - Defaulting to TRUE LOS ⚠️");
                                    hasLOS = true; // Fallback to allow shooting if physics fails
                                }
                            }
                            else
                            {
                                // ENEMIES: Use Cheap MapData Grid Check (Performance) 📉
                                float tileSize = Engine.Services.MapCreator.TileSize;
                                var mapData = Engine.Services.MapCreator.MapData;
                                int mapW = Engine.Services.MapCreator.Width;
                                int mapH = Engine.Services.MapCreator.Height;
                                
                                for (float t = 0.2f; t < 0.9f; t += 0.2f)
                                {
                                    Vector3 checkPoint = Vector3.Lerp(selfT.Position, targetPos, t);
                                    int tx = (int)(checkPoint.X / tileSize);
                                    int tz = (int)(checkPoint.Z / tileSize);
                                    if (tx >= 0 && tx < mapW && tz >= 0 && tz < mapH)
                                    {
                                        if (mapData[tx, tz] == 1) // Wall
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
                                GameEngine.Instance?.SpawnProjectile(spawnPos, shootDir, 0, self.Id, myFaction, wt);
                            }
                            
                            SetLastFireTime(self, _totalTime);
                        }
                    }
                }
            });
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
