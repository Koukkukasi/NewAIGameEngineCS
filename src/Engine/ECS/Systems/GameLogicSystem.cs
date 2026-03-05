using System;
using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using BepuPhysics;
using System.Numerics;
using Engine.Networking;
using Shared;
using Engine.Services;
using System.Linq;

namespace Engine.ECS.Systems;

// Local Component for Visual Effects 🎇
public struct VisualParticle 
{ 
    public Vector3 Velocity;
    public float Gravity;
    public Vector4 StartColor;
    public Vector4 EndColor;
}

public class GameLogicSystem : ISystem
{
    private World _world;
    private IInputContext _input;
    private PhysicsSystem _physics;
    private AudioService _audio;
    private int _score;
    
    // State
    private float _accumulatedTime;
    private Random _rnd = new Random(); // Fixed for Blue AI Wander 🤖✨
    // 🏆 Round management state moved to GameStateSystem

    // Queries
    private QueryDescription _playerQuery = new QueryDescription().WithAll<Player, Transform, RigidBody>();
    private QueryDescription _enemyQuery = new QueryDescription().WithAll<Enemy, Transform, RigidBody>();
    private QueryDescription _projectileQuery = new QueryDescription().WithAll<Projectile, Transform>();
    private QueryDescription _lifetimeQuery = new QueryDescription().WithAll<Lifetime>();
    private QueryDescription _particleQuery = new QueryDescription().WithAll<VisualParticle, Transform, MeshRenderer, Lifetime>(); // Fixed Query 🌟
    private QueryDescription _allDynamicQuery = new QueryDescription().WithAll<Transform, RigidBody>();
    private QueryDescription _constructionQuery = new QueryDescription().WithAll<Construction, Transform>();
    private QueryDescription _aiAgentQuery = new QueryDescription().WithAll<Player, AIBehavior, Transform, RigidBody>();
    private QueryDescription _combatantQuery = new QueryDescription().WithAll<Transform, RigidBody, Health, Faction>();
    private QueryDescription _diamondQuery = new QueryDescription().WithAll<Transform, Diamond>();
    private QueryDescription _exitQuery = new QueryDescription().WithAll<Transform, ExitPoint, MeshRenderer>();
    private QueryDescription _sideGoalQuery = new QueryDescription().WithAll<Transform, SideGoal>();
    private QueryDescription _voidCrystalQuery = new QueryDescription().WithAll<Transform, VoidCrystal, Health>(); // 🔮
    private static Action? _resetHandler; // Static to survive re-instantiation 🛡️

    private Dictionary<int, AICommand> _aiInputs = new();

    public GameLogicSystem(World world, IInputContext input, PhysicsSystem physics, AudioService audio)
    {
        _world = world;
        _input = input;
        _physics = physics;
        _audio = audio;
        

        // --- ROUND RESET HOOK via EventBus 🛡️🔄 ---
        Engine.Core.EventBus.Subscribe<Engine.Core.RoundResetEvent>(OnRoundReset);
    }

    private void OnRoundReset(Engine.Core.RoundResetEvent evt)
    {
        Console.WriteLine($"[GameLogic] State Reset for Round {evt.NewRoundNumber} 🚀");
    }

    private EngineState BuildEngineState(int playerId)
    {
        EngineState state = new EngineState();
        if (GameEngine.Instance != null)
        {
            state.FrameCount = GameEngine.Instance.FrameCount;
            state.DeltaTime = (float)GameEngine.Instance.Window.Time; // Abstract time
            state.MyPlayerId = playerId;
            state.Round.RoundCount = GameEngine.Instance.RoundCount;
        }

        // 1. Find My Agent
        _world.Query(in _playerQuery, (Entity e, ref Player p, ref Transform t, ref RigidBody rb) => {
            if (p.PlayerId == playerId)
            {
                state.Player = new AgentState 
                { 
                    Id = playerId, 
                    Position = t.Position, 
                    Rotation = t.Rotation.ToString(), // Simplify
                    Velocity = _physics.GetLinearVelocity(rb.Handle),
                    Health = _world.Has<Health>(e) ? _world.Get<Health>(e).Current : 0,
                    IsAlive = !_world.Has<Health>(e) || !_world.Get<Health>(e).IsDead,
                    IsCollidingWithWall = false // Too expensive to check every frame?
                };
                
                // RPG Stats Integration 🛡️✨
                if (_world.Has<Experience>(e))
                {
                    ref var exp = ref _world.Get<Experience>(e);
                    state.Player.Level = exp.Level;
                    state.Player.CurrentXP = exp.CurrentXP;
                    state.Player.MaxXP = exp.RequiredXP;
                }

                state.LastReward = p.LastReward;
                state.CumulativeReward = p.CumulativeReward;
                
                // Clear instant reward after sending 🧠
                p.LastReward = 0;
            }
        });

        // 2. Find Enemies
        _world.Query(in _playerQuery, (Entity e, ref Player p, ref Transform t, ref RigidBody rb) => {
            if (p.PlayerId != playerId) // It's an enemy (Player 2)
            {
                state.Enemies.Add(new AgentState 
                { 
                    Id = p.PlayerId, 
                    Position = t.Position, 
                    Health = _world.Has<Health>(e) ? _world.Get<Health>(e).Current : 0,
                    IsAlive = !_world.Has<Health>(e) || !_world.Get<Health>(e).IsDead
                });
            }
        });
        
        // 3. Find Projectiles
        _world.Query(in _projectileQuery, (Entity e, ref Projectile p, ref Transform t) => {
            state.Projectiles.Add(new ProjectileState { Id = e.Id, Position = t.Position });
        });
        
        // 4. Find Pickups (Gated for Maritime)
        if (GameEngine.Instance == null || !GameEngine.Instance.DisableAutoRespawn)
        {
            _world.Query(new QueryDescription().WithAll<HealthPack, Transform>(), (ref Transform t, ref HealthPack hp) => { 
                state.HealthPacks.Add(new PickupState { Position = t.Position, IsAvailable = hp.IsAvailable }); 
            });
        }
        
        // 5. Find Void Crystals (Objectives) 🔮 (Gated for Maritime)
        if (GameEngine.Instance == null || !GameEngine.Instance.DisableAutoRespawn)
        {
            _world.Query(in _voidCrystalQuery, (ref Transform t, ref VoidCrystal vc, ref Health h) => {
                if (h.Current > 0)
                    state.Objectives.Add(new ObjectiveState { Position = t.Position, Health = h.Current, MaxHealth = h.Max });
            });
        }

        return state;
    }

    public void Update(float dt)
    {
        _accumulatedTime += dt;
        var keyboard = _input.Keyboards[0];
        // 🏆 Round timer & win detection now handled by GameStateSystem
        
        // --- 0. TIMERS & COOLDOWNS ⏳ ---
        _world.Query(in _playerQuery, (ref Player p) => {
             if (p.ShootCooldown > 0) p.ShootCooldown -= dt;
             // Handle Power-up Timers ⏳ - WITH EXPIRATION MESSAGES!
             if (p.SpeedBoostTimer > 0) 
             {
                 float oldTimer = p.SpeedBoostTimer;
                 p.SpeedBoostTimer -= dt;
                 if (p.SpeedBoostTimer <= 0 && oldTimer > 0)
                     Console.WriteLine($"[Buff] ❌ Player {p.PlayerId} SPEED BOOST EXPIRED! ⚡");
             }
             if (p.DamageBoostTimer > 0) 
             {
                 float oldTimer = p.DamageBoostTimer;
                 p.DamageBoostTimer -= dt;
                 if (p.DamageBoostTimer <= 0 && oldTimer > 0)
                     Console.WriteLine($"[Buff] ❌ Player {p.PlayerId} DAMAGE BOOST EXPIRED! ⚔️");
             }
              if (p.InvulnerabilityTimer > 0) 
             {
                 float oldTimer = p.InvulnerabilityTimer;
                 p.InvulnerabilityTimer -= dt;
                 if (p.InvulnerabilityTimer <= 0 && oldTimer > 0)
                     Console.WriteLine($"[Buff] ❌ Player {p.PlayerId} INVULNERABILITY EXPIRED! 🛡️");
             }
             
             // 🛡️ Feature #24: SHIELD REGEN — slowly recharges out of combat!
             if (p.ShieldMax > 0 && p.ShieldCurrent < p.ShieldMax)
             {
                 p.ShieldCurrent = Math.Min(p.ShieldMax, p.ShieldCurrent + 2.0f * dt); // 2 HP/sec
             }
             
             if (p.DashTimer > 0) p.DashTimer -= dt;
             
             // 🔥 SKILL COOLDOWNS
             if (p.SkillFlameBurstCD > 0) p.SkillFlameBurstCD -= dt;
             if (p.SkillHealPulseCD > 0) p.SkillHealPulseCD -= dt;
             if (p.SkillChainLightCD > 0) p.SkillChainLightCD -= dt;
             
             // 🔥 KILL COMBO TIMER
             if (p.ComboTimer > 0)
             {
                 p.ComboTimer -= dt;
                 if (p.ComboTimer <= 0)
                 {
                     p.ComboKills = 0;
                     p.ComboMultiplier = 1.0f;
                 }
             }
        });
        
        // ⚡ ACTIVE SKILLS — Deferred pattern (collect actions, apply after query)
        var deferredCreates = new List<Action>();
        var deferredDamage = new List<(Entity target, float damage)>();
        var deferredHeals = new List<(Entity target, float amount)>();
        
        _world.Query(new QueryDescription().WithAll<Player, Transform, Health>(), (Entity pEnt, ref Player p, ref Transform t, ref Health h) =>
        {
            if (h.IsDead) return;
            Vector3 pPos = t.Position;
            
            // 🔥 FLAME BURST — AoE explosion when 3+ enemies nearby (8s CD)
            if (p.SkillFlameBurstCD <= 0)
            {
                int nearbyEnemies = 0;
                _world.Query(new QueryDescription().WithAll<Enemy, Transform, Health>(), 
                    (ref Enemy e, ref Transform et, ref Health eh) =>
                {
                    if (!eh.IsDead && Vector3.DistanceSquared(pPos, et.Position) < 25.0f * 25.0f)
                        nearbyEnemies++;
                });
                
                if (nearbyEnemies >= 3)
                {
                    p.SkillFlameBurstCD = 8.0f;
                    // Collect damage (applied after query)
                    _world.Query(new QueryDescription().WithAll<Enemy, Transform, Health>(), 
                        (Entity eEnt, ref Enemy e, ref Transform et, ref Health eh) =>
                    {
                        if (eh.IsDead) return;
                        float dist = Vector3.Distance(pPos, et.Position);
                        if (dist < 25.0f)
                        {
                            float dmg = 80.0f * (1.0f - dist / 25.0f);
                            eh.Current -= dmg; // Direct damage is safe (no structural change)
                            Vector3 ePos = et.Position;
                            deferredCreates.Add(() => _world.Create(
                                new Transform(ePos + Vector3.UnitY * 2.5f),
                                new FloatingText($"🔥-{(int)dmg}", ePos + Vector3.UnitY * 2.5f, new Vector4(1, 0.5f, 0, 1), 1.3f),
                                new Floating(ePos.Y + 2.5f, 0.4f, 1.0f, 0.4f)
                            ));
                        }
                    });
                    Vector3 burstPos = pPos;
                    deferredCreates.Add(() => {
                        _world.Create(new Transform(burstPos) { Scale = new Vector3(8.0f) },
                            new MeshRenderer("sphere") { Color = new Vector4(1, 0.4f, 0, 0.6f) },
                            new Particle(Vector3.UnitY * 2f, new Vector4(1, 0.4f, 0, 0), 0.5f, 0), new Lifetime(0.5f));
                        _world.Create(new Transform(burstPos + Vector3.UnitY * 4.0f),
                            new FloatingText("🔥 FLAME BURST!", burstPos + Vector3.UnitY * 4.0f, new Vector4(1, 0.6f, 0, 1), 2.0f),
                            new Floating(burstPos.Y + 4.0f, 0.5f, 1.5f, 0.5f));
                    });
                }
            }
            
            // 💚 HEAL PULSE — self + nearby ally heal when HP < 60% (12s CD)
            if (p.SkillHealPulseCD <= 0 && h.Current < h.Max * 0.6f)
            {
                p.SkillHealPulseCD = 12.0f;
                float healAmt = 40.0f;
                h.Current = Math.Min(h.Current + healAmt, h.Max);
                
                _world.Query(new QueryDescription().WithAll<Player, Transform, Health>(), 
                    (Entity ally, ref Player ap, ref Transform at, ref Health ah) =>
                {
                    if (ally.Id == pEnt.Id || ah.IsDead) return;
                    if (Vector3.DistanceSquared(pPos, at.Position) < 20.0f * 20.0f)
                    {
                        ah.Current = Math.Min(ah.Current + healAmt * 0.5f, ah.Max);
                        Vector3 aPos = at.Position;
                        deferredCreates.Add(() => _world.Create(
                            new Transform(aPos + Vector3.UnitY * 3.0f),
                            new FloatingText($"💚+{(int)(healAmt * 0.5f)}", aPos + Vector3.UnitY * 3.0f, new Vector4(0.3f, 1, 0.5f, 1), 1.2f),
                            new Floating(aPos.Y + 3.0f, 0.3f, 1.0f, 0.3f)
                        ));
                    }
                });
                Vector3 healPos = t.Position;
                deferredCreates.Add(() => {
                    _world.Create(new Transform(healPos + Vector3.UnitY * 4.0f),
                        new FloatingText($"💚 HEAL +{(int)healAmt}", healPos + Vector3.UnitY * 4.0f, new Vector4(0.3f, 1, 0.5f, 1), 2.0f),
                        new Floating(healPos.Y + 4.0f, 0.5f, 1.5f, 0.5f));
                    _world.Create(new Transform(healPos) { Scale = new Vector3(5.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.2f, 1, 0.4f, 0.5f) },
                        new Particle(Vector3.UnitY * 1f, new Vector4(0.2f, 1, 0.4f, 0), 0.4f, 0), new Lifetime(0.4f));
                });
            }
            
            // ⚡ CHAIN LIGHTNING — bounces to 3 enemies (10s CD)
            if (p.SkillChainLightCD <= 0)
            {
                Entity firstTarget = Entity.Null;
                float bestDist = 30.0f * 30.0f;
                _world.Query(new QueryDescription().WithAll<Enemy, Transform, Health>(), 
                    (Entity eEnt, ref Enemy e, ref Transform et, ref Health eh) =>
                {
                    if (eh.IsDead) return;
                    float d = Vector3.DistanceSquared(pPos, et.Position);
                    // 🧠 BRAIN: Elites get 3x priority for chain lightning!
                    if (e.IsElite) d *= 0.33f; // Effectively shortens distance = higher priority
                    if (d < bestDist) { bestDist = d; firstTarget = eEnt; }
                });
                
                if (firstTarget != Entity.Null && _world.IsAlive(firstTarget))
                {
                    p.SkillChainLightCD = 10.0f;
                    float lightDmg = 60.0f;
                    ref var th = ref _world.Get<Health>(firstTarget);
                    ref var tt2 = ref _world.Get<Transform>(firstTarget);
                    th.Current -= lightDmg;
                    Vector3 t1Pos = tt2.Position;
                    deferredCreates.Add(() => _world.Create(
                        new Transform(t1Pos + Vector3.UnitY * 2.5f),
                        new FloatingText($"⚡-{(int)lightDmg}", t1Pos + Vector3.UnitY * 2.5f, new Vector4(0.5f, 0.8f, 1, 1), 1.5f),
                        new Floating(t1Pos.Y + 2.5f, 0.4f, 1.0f, 0.4f)
                    ));
                    
                    Vector3 lastPos = tt2.Position;
                    var usedIds = new HashSet<int> { firstTarget.Id };
                    for (int bounce = 0; bounce < 2; bounce++)
                    {
                        Entity nextTarget = Entity.Null;
                        float nextBest = 20.0f * 20.0f;
                        Vector3 searchPos = lastPos;
                        _world.Query(new QueryDescription().WithAll<Enemy, Transform, Health>(), 
                            (Entity eEnt, ref Enemy e, ref Transform et, ref Health eh) =>
                        {
                            if (eh.IsDead || usedIds.Contains(eEnt.Id)) return;
                            float d = Vector3.DistanceSquared(searchPos, et.Position);
                            if (d < nextBest) { nextBest = d; nextTarget = eEnt; }
                        });
                        if (nextTarget != Entity.Null && _world.IsAlive(nextTarget))
                        {
                            usedIds.Add(nextTarget.Id);
                            float bounceDmg = lightDmg * (0.6f - bounce * 0.1f);
                            ref var bh = ref _world.Get<Health>(nextTarget);
                            ref var bt = ref _world.Get<Transform>(nextTarget);
                            bh.Current -= bounceDmg;
                            lastPos = bt.Position;
                            Vector3 bPos = bt.Position;
                            int dmgVal = (int)bounceDmg;
                            deferredCreates.Add(() => _world.Create(
                                new Transform(bPos + Vector3.UnitY * 2.5f),
                                new FloatingText($"⚡-{dmgVal}", bPos + Vector3.UnitY * 2.5f, new Vector4(0.5f, 0.8f, 1, 1), 1.2f),
                                new Floating(bPos.Y + 2.5f, 0.4f, 1.0f, 0.4f)
                            ));
                        }
                    }
                    Vector3 lightPos = pPos;
                    deferredCreates.Add(() => _world.Create(
                        new Transform(lightPos + Vector3.UnitY * 4.0f),
                        new FloatingText("⚡ CHAIN LIGHTNING!", lightPos + Vector3.UnitY * 4.0f, new Vector4(0.5f, 0.8f, 1, 1), 2.0f),
                        new Floating(lightPos.Y + 4.0f, 0.5f, 1.5f, 0.5f)
                    ));
                }
            }
        });
        
        // Apply all deferred entity creations AFTER queries complete ✅
        foreach (var action in deferredCreates) action();


        // 🎁🎁🎁 BUFF PARTICLE AURA - Spawn particles around buffed players! 🎁🎁🎁
        _world.Query(new QueryDescription().WithAll<Player, Transform>(), (Entity pEnt, ref Player p, ref Transform t) =>
        {
            bool hasBuff = p.SpeedBoostTimer > 0 || p.DamageBoostTimer > 0 || p.InvulnerabilityTimer > 0;
            if (!hasBuff) return;
            
            // Spawn particles every few frames (not every frame to avoid particle spam)
            if (Random.Shared.Next(0, 4) != 0) return;
            
            // Determine particle color based on buff type
            Vector4 particleColor;
            if (p.InvulnerabilityTimer > 0)
                particleColor = new Vector4(0.3f, 0.8f, 1.0f, 1.0f); // Cyan for shield
            else if (p.DamageBoostTimer > 0)
                particleColor = new Vector4(1.0f, 0.3f, 0.0f, 1.0f); // Red-orange for damage
            else
                particleColor = new Vector4(1.0f, 1.0f, 0.0f, 1.0f); // Yellow for speed
            
            // Spawn particle in a circle around player
            float angle = (float)Random.Shared.NextDouble() * MathF.PI * 2;
            float radius = 1.5f + (float)Random.Shared.NextDouble() * 0.5f;
            Vector3 offset = new Vector3(MathF.Cos(angle) * radius, 0.5f + (float)Random.Shared.NextDouble() * 2.0f, MathF.Sin(angle) * radius);
            Vector3 particlePos = t.Position + offset;
            
            // Create particle entity
            _world.Create(
                new Transform(particlePos) { Scale = new Vector3(0.3f) },
                new MeshRenderer("cube") { Color = particleColor },
                new RigidBody { InitialVelocity = new Vector3(0, 2.0f + (float)Random.Shared.NextDouble() * 2.0f, 0) },
                new Lifetime(0.5f + (float)Random.Shared.NextDouble() * 0.5f)
            );
        });



        // --- EMBER PARTICLES (Lava Visuals) 🌋✨ ---
        if (MapCreator.Width > 2 && MapCreator.Height > 2)
        {
        for (int i = 0; i < 5; i++) // Try 5 times per frame
        {
            int rx = _rnd.Next(1, MapCreator.Width - 1);
            int rz = _rnd.Next(1, MapCreator.Height - 1);
            if (MapCreator.GetMapValue(rx, rz) == 4) // Lava
            {
                // Spawn Ember
                float ox = (float)_rnd.NextDouble() * MapCreator.TileSize;
                float oz = (float)_rnd.NextDouble() * MapCreator.TileSize;
                Vector3 pos = new Vector3(rx * MapCreator.TileSize + ox, 0.5f, rz * MapCreator.TileSize + oz);
                
                _world.Create(
                    new Transform(pos) { Scale = Vector3.One * 0.3f },
                    new MeshRenderer("cube") { Color = new Vector4(1, 0.5f, 0, 1) }, // Orange
                    new Particle { 
                        Velocity = new Vector3(0, _rnd.Next(2, 5), 0), 
                        Gravity = -1.0f, // Float up
                        StartColor = new Vector4(1, 1, 0, 1), // Yellow
                        EndColor = new Vector4(1, 0, 0, 0),   // Red Fade
                        MaxLifetime = 2.0f
                    },
                    new Lifetime(2.0f)
                );
            }
        }
        }



        // --- LAVA ZONE LOGIC 🔥 ---
        var burnQuery = new QueryDescription().WithAll<Health, Transform>();
        _world.Query(in burnQuery, (Entity e, ref Health h, ref Transform t) => {
            if (h.IsDead) return;
            
            // Check Map Tile
            int tx = (int)(t.Position.X / Engine.Services.MapCreator.TileSize);
            int tz = (int)(t.Position.Z / Engine.Services.MapCreator.TileSize);
            
            int tile = Engine.Services.MapCreator.GetMapValue(tx, tz);
            if (tile == 4) // 4 = Lava (Fixed from 2)
            {
                // Check for Invulnerability (if Player)
                bool isProtected = false;
                if (_world.Has<Player>(e))
                {
                    ref var p = ref _world.Get<Player>(e);
                    if (p.InvulnerabilityTimer > 0) isProtected = true;
                }
                
                if (!isProtected)
                {
                    h.Current -= 15.0f * dt; // 15 DPS Burn 🔥
                    h.LastHitTime = _accumulatedTime; // Mark as hit
                }
            }
        });
        
        // --- AI TRAINING BROADCAST 🧠📡 ---
        // NetworkManager handles broadcasting in its own way, but we ensure state is sent
        var redState = BuildEngineState(1); 
        NetworkManager.SendStateToClient(0, redState); // Send to Red AI
        
        var blueState = BuildEngineState(2);
        NetworkManager.SendStateToClient(1, blueState); // Send to Blue AI

        // Drain Network Commands into cache
        while (NetworkManager.GetNextCommand() is { } netCmd)
        {
            _aiInputs[netCmd.ClientId] = netCmd.Command;
        }

        // --- 1. STATE CAPTURE & RESCUE (RPG only — Maritime has its own waterline/position logic) ---
        var players = new List<Vector3>();
        if (GameEngine.Instance == null || !GameEngine.Instance.IsMaritimeMode)
        {
        _world.Query(in _playerQuery, (ref Transform tp) => { players.Add(tp.Position); });

        _world.Query(in _allDynamicQuery, (Entity e, ref Transform gt, ref RigidBody grb) =>
        {
            if (grb.IsCreated && grb.Type == BodyType.Dynamic)
            {
                // NaN Protection
                if (!float.IsFinite(gt.Position.X) || !float.IsFinite(gt.Position.Y) || !float.IsFinite(gt.Position.Z))
                {
                    Console.WriteLine($"[Game] CRITICAL NAN DETECTED on entity. Rescuing to safe spot.");
                    Vector3 safe = Engine.Services.MapCreator.GetNearestSafeSpot(Vector3.Zero);
                    gt.Position = new Vector3(safe.X, 2.0f, safe.Z); 
                    gt.Rotation = Quaternion.Identity; // Reset rotation 🛡️
                    _physics.SetPose(grb.Handle, gt.Position, gt.Rotation);
                    _physics.SetLinearVelocity(grb.Handle, Vector3.Zero);
                    _physics.SetAngularVelocity(grb.Handle, Vector3.Zero);
                    return;
                }

                // Boundary Rescue (Void & Extreme OOB) 🌌
                // Skip OOB check if dungeon map isn't initialized (e.g. Tank game mode)
                float worldWidth = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize;
                float worldHeight = Engine.Services.MapCreator.Height * Engine.Services.MapCreator.TileSize;
                float oobMargin = 200.0f; // Allow some movement outside strict bounds
                
                bool isOOB = (worldWidth > 0 && worldHeight > 0) && (
                             gt.Position.X < -oobMargin || gt.Position.X > worldWidth + oobMargin || 
                             gt.Position.Z < -oobMargin || gt.Position.Z > worldHeight + oobMargin);

                if (gt.Position.Y < -15.0f || isOOB) 
                {
                    string cause = gt.Position.Y < -15.0f ? "Void Fall" : "OOB Escape";
                    Console.WriteLine($"[Game] 🛰️ RESCUE TRIGGERED ({cause}) at {gt.Position} for Entity {e.Id}. Stat reset: NO.");
                    
                    // 🏠 Enemies go back to spawn, players go to safe spot
                    Vector3 rescueTarget;
                    if (_world.Has<Enemy>(e) && _world.Has<AIPath>(e))
                        rescueTarget = _world.Get<AIPath>(e).SpawnPosition;
                    else
                        rescueTarget = Engine.Services.MapCreator.GetNearestSafeSpot(gt.Position);
                    
                    gt.Position = new Vector3(rescueTarget.X, 2.0f, rescueTarget.Z);
                    gt.Rotation = Quaternion.Identity;
                    _physics.SetPose(grb.Handle, gt.Position, gt.Rotation);
                    _physics.SetLinearVelocity(grb.Handle, Vector3.Zero); 
                    _physics.SetAngularVelocity(grb.Handle, Vector3.Zero);
                }

                // Soft Boundary Repulsion (Keep for subtle bounce) — only when dungeon map exists
                float mapLimit = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize;
                if (mapLimit > 0)
                {
                    float repulsionMargin = 15.0f;
                    Vector3 repulsion = Vector3.Zero;
                    if (gt.Position.X < repulsionMargin) repulsion.X = 1;
                    else if (gt.Position.X > (mapLimit - repulsionMargin)) repulsion.X = -1;
                    if (gt.Position.Z < repulsionMargin) repulsion.Z = 1;
                    else if (gt.Position.Z > (mapLimit - repulsionMargin)) repulsion.Z = -1;

                    if (repulsion.LengthSquared() > 0)
                    {
                        _physics.ApplyImpulse(grb.Handle, repulsion * 10.0f);
                        var vel = _physics.GetLinearVelocity(grb.Handle);
                        if (repulsion.X > 0 && vel.X < 0) vel.X = 5.0f;
                        else if (repulsion.X < 0 && vel.X > 0) vel.X = -5.0f;
                        if (repulsion.Z > 0 && vel.Z < 0) vel.Z = 5.0f;
                        else if (repulsion.Z < 0 && vel.Z > 0) vel.Z = -5.0f;
                        _physics.SetLinearVelocity(grb.Handle, vel);
                    }
                }
            }
        });
        } // end !IsMaritimeMode

        // Manual Rescue
        if (keyboard.IsKeyPressed(Key.R))
        {
            _world.Query(in _playerQuery, (ref Transform pt, ref RigidBody rb) =>
            {
                pt.Position = Engine.Services.MapCreator.GetNearestSafeSpot(pt.Position);
                if (rb.IsCreated) 
                { 
                    _physics.SetPose(rb.Handle, pt.Position, pt.Rotation); 
                    _physics.SetLinearVelocity(rb.Handle, Vector3.Zero); 
                    _physics.SetAngularVelocity(rb.Handle, Vector3.Zero);
                }
            });
        }
        
        // 📦 INVENTORY TOGGLE (I key)
        if (keyboard.IsKeyPressed(Key.I))
        {
            _world.Query(new QueryDescription().WithAll<Player>(), (ref Player p) => {
                p.ShowInventory = !p.ShowInventory;
            });
        }

        // --- 2. AI PLANNING & BEHAVIOR ---
        var agents = new List<(Entity Ent, Vector3 Pos, BodyHandle Handle, int PlayerId, AIRole Role, AIBehavior Ai, string Team)>();
        _world.Query(in _aiAgentQuery, (Entity e, ref Transform t, ref RigidBody rb, ref Player p, ref AIBehavior ai) => 
        {
            if (rb.IsCreated) agents.Add((e, t.Position, rb.Handle, p.PlayerId, ai.CurrentRole, ai, p.Name));
        });

        var genericEnemies = new List<(Entity Ent, Vector3 Pos, BodyHandle Handle)>();
        _world.Query(in _enemyQuery, (Entity e, ref Transform t, ref RigidBody rb) => 
        {
            if (rb.IsCreated) genericEnemies.Add((e, t.Position, rb.Handle));
        });

        // UNIFIED TARGET LIST (Enemies + Crystals) 🎯🔮
        var validTargets = new List<(Entity Ent, Vector3 Pos)>();
        foreach(var e in genericEnemies) validTargets.Add((e.Ent, e.Pos));
        _world.Query(in _voidCrystalQuery, (Entity e, ref Transform t, ref Health h) => {
            if (!h.IsDead) validTargets.Add((e, t.Position)); // Only alive crystals 🛡️
        });

        var pickups = new List<Vector3>();
        _world.Query(new QueryDescription().WithAll<HealthPack, Transform>(), (ref Transform t, ref HealthPack hp) => { if (hp.IsAvailable) pickups.Add(t.Position); });
        _world.Query(new QueryDescription().WithAll<AmmoPack, Transform>(), (ref Transform t, ref AmmoPack ap) => { if (ap.IsAvailable) pickups.Add(t.Position); });

        var diamonds = new List<Vector3>();
        _world.Query(in _diamondQuery, (ref Transform t) => diamonds.Add(t.Position));

        var loot = new List<Vector3>();
        _world.Query(new QueryDescription().WithAll<Loot, Transform>(), (ref Transform t) => loot.Add(t.Position));
        
        // Cache Super Ammo (Yellow) once 🛡️
        var superAmmos = new List<Vector3>();
        _world.Query(new QueryDescription().WithAll<Transform, AmmoPack>(), (ref Transform t, ref AmmoPack a) => { 
            if (a.IsAvailable) superAmmos.Add(t.Position); 
        });

        // Movement Loop
        HashSet<int> aimingEntities = new(); // Track entities aiming (for cross-loop rotation override) 🔫
        foreach (var agent in agents)
        {
            if (!_world.IsAlive(agent.Ent)) continue;
            
            ref var aiComp = ref _world.Get<AIBehavior>(agent.Ent);
            ref var pathComp = ref _world.Get<AIPath>(agent.Ent);

            Vector3 targetPos = pathComp.TargetPosition; // Default to current intended target
            bool hasTarget = (targetPos != Vector3.Zero);
            Entity currentTargetEntity = Entity.Null; // Track intentional target for Shooting Logic 🎯

            // 🐺 PACK HUNTING: Use formation target if assigned
            if (aiComp.HasFormationTarget && aiComp.IsInFormation)
            {
                // Formation system assigned a coordinated position around the crystal
                targetPos = aiComp.FormationTarget;
                hasTarget = true;
                if (Random.Shared.Next(500) < 1) 
                    Console.WriteLine($"[AI] {agent.Role} using formation position for pack attack 🐺");
            }


            // --- ⏱️ DECISION HYSTERESIS ---
            // If we recently made a decision, stick to it for a moment to prevent jitter.
            aiComp.DecisionTimer -= dt;
            bool needsNewDecision = (aiComp.DecisionTimer <= 0) || !hasTarget;

            if (needsNewDecision)
            {
                // Reset hasTarget so we can find a fresh one
                hasTarget = false;

                // AI PERSONALITY (Red=Hunter, Blue=Scavenger) 🎯
            // AI PERSONALITY SWITCH 🎭
            switch (agent.Role)
            {
                case AIRole.Hunter:
                case AIRole.Berserker: // Share aggressive DNA, but Berserker is crazier
                {
                    // --- 🧠 AI BRAIN OVERRIDE (For Training) ---
                    if (_aiInputs.TryGetValue(agent.PlayerId - 1, out var cmd)) 
                    {
                         // ... (Keep existing Network Override Logic)
                         if (!_world.IsAlive(agent.Ent) || !_physics.BodyExists(agent.Handle)) continue;
                         ref var pCompOverride = ref _world.Get<Player>(agent.Ent);
                         /* 
                         // DISABLED MOVEMENT OVERRIDE TO RESTORE C# ROLE BEHAVIOR 🛡️🏃
                         if (cmd.MoveInput != Vector2.Zero) {
                            var vel = _physics.GetLinearVelocity(agent.Handle);
                            Vector3 desired = new Vector3(cmd.MoveInput.X, 0, cmd.MoveInput.Y) * pCompOverride.Speed;
                            _physics.SetLinearVelocity(agent.Handle, Vector3.Lerp(vel, desired, dt * 10f));
                            _physics.WakeUp(agent.Handle);
                         }
                         */
                          if (cmd.LookDirection != Vector3.Zero) {
                              ref var trans = ref _world.Get<Transform>(agent.Ent);
                              var lookRot = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(cmd.LookDirection), Vector3.UnitY));
                              trans.Rotation = lookRot;
                              
                              // ONLY update rotation in physics, don't override position 🛡️
                              _physics.SetPose(agent.Handle, _physics.GetPosition(agent.Handle), lookRot);
                          }

                         if (cmd.Shoot && pCompOverride.ShootCooldown <= 0) {
                             // Correctly fetch WeaponTier or default
                             var wt = _world.Has<WeaponTier>(agent.Ent) ? _world.Get<WeaponTier>(agent.Ent) : new WeaponTier(WeaponType.Standard, 1);
                             
                             // Super Ammo Check ⚡
                             if (pCompOverride.SpeedBoostTimer > 0) {
                                 float moveSpeed = pCompOverride.Speed; // Assuming moveSpeed is defined or can be initialized here
                                 moveSpeed *= 1.6f; // ⚡ SPEED BOOST!
                                 wt.Tier = 5;
                                 wt.FireRateMultiplier = 0.15f; 
                                 wt.Type = WeaponType.Plasma;
                             }

                             pCompOverride.ShootCooldown = 0.5f * wt.FireRateMultiplier; // Use Multiplier! 🏎️
                             
                             var tRef = _world.Get<Transform>(agent.Ent);
                             var fireDir = Vector3.Transform(Vector3.UnitZ, tRef.Rotation);
                             
                             // Spawn Projectile 🚀
                             GameEngine.Instance?.SpawnProjectile(tRef.Position + fireDir * 1.5f, fireDir, pCompOverride.PlayerId, agent.Ent.Id, FactionType.Player, wt);
                         }

                         // 🏃 DASH ABILITY
                         if (cmd.Dash && pCompOverride.DashTimer <= 0)
                         {
                             // Teleport 10 units forward
                             ref var dashT = ref _world.Get<Transform>(agent.Ent);
                             Vector3 dashDir = Vector3.Transform(Vector3.UnitZ, dashT.Rotation);
                             Vector3 dashTarget = dashT.Position + dashDir * 10.0f;
                             
                             // Clamp to arena bounds
                             float dashArenaSize = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize;
                             dashTarget = Vector3.Clamp(dashTarget, new Vector3(5, 2, 5), new Vector3(dashArenaSize - 5, 2, dashArenaSize - 5));
                             
                             // Apply teleport
                             dashT.Position = dashTarget;
                             _physics.SetPose(agent.Handle, dashT.Position, dashT.Rotation);
                             
                             // Set cooldown and invulnerability
                             pCompOverride.DashTimer = 5.0f; // 5 second cooldown
                             pCompOverride.InvulnerabilityTimer = 0.2f; // 0.2s invulnerability
                             
                             // VFX: Spawn trail particles
                             _world.Create(
                                 new Transform(agent.Pos) { Scale = new Vector3(2.0f) },
                                 new MeshRenderer("sphere") { Color = new Vector4(0.5f, 0.5f, 1.0f, 0.8f) },
                                 new Particle(dashDir * 5f, new Vector4(0.5f, 0.5f, 1.0f, 0), 0.3f, 0),
                                 new Lifetime(0.3f)
                             );
                             
                             Console.WriteLine($"[Ability] 🏃 Player {pCompOverride.PlayerId} DASHED to {dashTarget}!");
                         }

                         // continue; // <--- DISABLED to allow C# Role Logic to run below! ⬇️ 
                    }

                    // --- 🎯 COMBAT LOGIC ---
                    Entity opponent = Entity.Null;
                    Vector3 opponentPos = Vector3.Zero;
                    
                    // Find opposing player from 'agents' list
                    foreach(var other in agents) {
                        if (other.PlayerId != agent.PlayerId) { 
                            opponent = other.Ent;
                            opponentPos = other.Pos;
                            break;
                        }
                    }

                    float engageDist = (agent.Role == AIRole.Berserker) ? 5.0f : 20.0f; // Berserker wants HUGS 🫂
                    
                    // PvP PRIORITY: If Opponent is close, ignore grunts! ⚔️
                    if (opponentPos != Vector3.Zero && Vector3.Distance(agent.Pos, opponentPos) < 15.0f && (agent.Role == AIRole.Hunter || agent.Role == AIRole.Berserker))
                    {
                         targetPos = opponentPos;
                         hasTarget = true;
                         if (Random.Shared.NextDouble() < 0.05) Console.WriteLine($"[AI] PvP! Attacking Rival! ⚔️");
                    }
                    else if (validTargets.Count > 0)
                    {
                        // 🧠 SMART TARGETING: ALWAYS prioritize Objectives (Crystals) unless enemy is point-blank
                        int myTeamId = agent.PlayerId - 1; // 0=Red, 1=Blue
                        var crystals = validTargets
                            .Where(t => _world.Has<VoidCrystal>(t.Ent))
                            .Where(t => _world.Get<VoidCrystal>(t.Ent).TeamId != myTeamId) // 🛡️ NO FRIENDLY FIRE
                            .ToList();
                        var enemies = validTargets.Where(t => !_world.Has<VoidCrystal>(t.Ent)).ToList();

                        (Entity Ent, Vector3 Pos) nearest = default;
                        
                        var nearestEnemy = enemies.Count > 0 ? enemies.OrderBy(e => Vector3.Distance(agent.Pos, e.Pos)).First() : default;
                        var nearestCrystal = crystals.Count > 0 ? crystals.OrderBy(c => Vector3.Distance(agent.Pos, c.Pos)).First() : default;

                        // Identify Threat Distance
                        float enemyDist = nearestEnemy.Ent != Entity.Null ? Vector3.Distance(agent.Pos, nearestEnemy.Pos) : float.MaxValue;
                        
                        // Rule: ALWAYS attack Crystal if exists, UNLESS enemy is point-blank (< 3m)
                        if (nearestCrystal.Ent != Entity.Null && enemyDist > 3.0f)
                        {
                            nearest = nearestCrystal;
                            // if (Random.Shared.Next(100) < 5) Console.WriteLine($"[AI] Hunter PRIORITIZING Crystal! (enemy at {enemyDist:F1}m) 🔮🎯");
                        }
                        else if (nearestEnemy.Ent != Entity.Null)
                        {
                            nearest = nearestEnemy;
                        }

                        if (nearest.Ent != Entity.Null)
                        {
                            currentTargetEntity = nearest.Ent; // 🎯 TRACK TARGET
                            float d = Vector3.Distance(agent.Pos, nearest.Pos);
                        
                        // SPECIAL VOID CRYSTAL LOGIC 🔮
                        if (_world.Has<VoidCrystal>(nearest.Ent))
                        {
                            // Stop at range to shoot!
                            if (d > 8.0f) targetPos = nearest.Pos;
                            else targetPos = agent.Pos; // Hold position
                        }
                        else
                        {
                            if (d > engageDist) 
                            {
                                targetPos = nearest.Pos; // Chase
                            }
                            else if (agent.Role == AIRole.Hunter && d < 10.0f) 
                            {
                                Vector3 kiteDir = -Vector3.Normalize(nearest.Pos - agent.Pos);
                                Vector3 kitePos = agent.Pos + kiteDir * 10.0f;
                                targetPos = Engine.Services.MapCreator.GetNearestSafeSpot(kitePos);

                                // TRAPPED CHECK ⚠️ Hunter Cornered!
                                if (Vector3.Distance(targetPos, agent.Pos) < 2.0f)
                                {
                                     Vector3 sideDir = Vector3.Normalize(Vector3.Cross(kiteDir, Vector3.UnitY));
                                     if (Random.Shared.Next(2) == 0) sideDir = -sideDir;
                                     targetPos = Engine.Services.MapCreator.GetNearestSafeSpot(agent.Pos + sideDir * 15.0f);
                                     Console.WriteLine($"[AI] Hunter Cornered! Flanking to {targetPos} 🏹↪️");
                                }
                            }
                            else
                                targetPos = agent.Pos; // Stand ground (Berserker / Hunter in range)
                        }

                        hasTarget = true;
                        }
                    }
                    // Secondary: Pickups if no enemies
                    else if (pickups.Count > 0)
                    {
                        targetPos = pickups.OrderBy(p => Vector3.Distance(agent.Pos, p)).First();
                        hasTarget = true;
                    }
                    break;
                }

                case AIRole.Scavenger:
                case AIRole.Scout:
                {
                    // --- 💎 RESOURCE LOGIC ---
                    if (agent.Role == AIRole.Scout && _accumulatedTime % 10 < 0.1f)
                    {
                        targetPos = new Vector3((float)(_rnd.NextDouble() * 100), 0, (float)(_rnd.NextDouble() * 100));
                        targetPos = Engine.Services.MapCreator.GetNearestSafeSpot(targetPos); // Ensure safe spot! 🛡️
                        hasTarget = true;
                    }
                    // PRIORITY 1: Attack Void Crystals if any exist (mission objective!)
                    else if (validTargets.Any(t => _world.Has<VoidCrystal>(t.Ent)))
                    {
                         int myTeamId = agent.PlayerId - 1;
                         var crystals = validTargets
                            .Where(t => _world.Has<VoidCrystal>(t.Ent))
                            .Where(t => _world.Get<VoidCrystal>(t.Ent).TeamId != myTeamId) // 🛡️ NO FRIENDLY FIRE
                            .ToList();
                            
                         if (crystals.Count > 0)
                         {
                             var nearestC = crystals.OrderBy(c => Vector3.Distance(agent.Pos, c.Pos)).First();
                             targetPos = nearestC.Pos;
                             currentTargetEntity = nearestC.Ent; // 🎯 TRACK
                             hasTarget = true;
                             if (Random.Shared.Next(100) < 2) Console.WriteLine($"[AI] Scout PRIORITIZING Crystal objective! 🔮🎯");
                         }
                         else
                         {
                             // Debug why we skipped
                             if (Random.Shared.Next(100) < 20) // INCREASED TO 20%
                                Console.WriteLine($"[AI-DEBUG-SCOUT] P{agent.PlayerId} (Team {myTeamId}) Ignoring Friendly Crystals.");
                         }
                    }
                    // PRIORITY 2: Collect diamonds for bonus
                    else if (diamonds.Count > 0)
                    {
                        targetPos = diamonds.OrderBy(d => Vector3.Distance(agent.Pos, d)).First();
                        hasTarget = true;
                    }
                    // PRIORITY 3: Collect pickups
                    else if (pickups.Count > 0)
                    {
                        targetPos = pickups.OrderBy(p => Vector3.Distance(agent.Pos, p)).First();
                        hasTarget = true;
                    }
                    
                    // FLEE behavior (From Enemies OR Rival Player!)
                    bool threat = genericEnemies.Any(e => Vector3.Distance(agent.Pos, e.Pos) < 15.0f);
                    // Check local player threat too? (Optional)
                    
                    if (threat)
                    {
                         var nearest = genericEnemies.OrderBy(e => Vector3.Distance(agent.Pos, e.Pos)).First();
                         Vector3 runDir = Vector3.Normalize(agent.Pos - nearest.Pos);
                         Vector3 potentialRetreat = agent.Pos + runDir * 20.0f;
                         
                         // CRITICAL FIX: Ensure we don't run into a wall! 🧱🛡️
                         targetPos = Engine.Services.MapCreator.GetNearestSafeSpot(potentialRetreat);

                         // TRAPPED CHECK: If safe spot is where we are standing, we are cornered! ⚠️
                         if (Vector3.Distance(targetPos, agent.Pos) < 2.0f)
                         {
                             // Try strafing Left/Right to escape corner
                             Vector3 sideDir = Vector3.Normalize(Vector3.Cross(runDir, Vector3.UnitY));
                             if (Random.Shared.Next(2) == 0) sideDir = -sideDir; // Randomize escape side
                             
                             potentialRetreat = agent.Pos + sideDir * 15.0f;
                             targetPos = Engine.Services.MapCreator.GetNearestSafeSpot(potentialRetreat);
                             
                             Console.WriteLine($"[AI] Blue TRAPPED! Flanking to {targetPos} ↪️");
                         }
                         
                         if (Random.Shared.NextDouble() < 0.05) 
                                Console.WriteLine($"[AI] Blue (Scout) FLEEING to Safe Spot {targetPos}! 🏃💨");
                         hasTarget = true;
                    }
                    break;
                }

                case AIRole.Defender:
                {
                    // --- 🛡️ DEFENDER LOGIC ---
                    // Stay near center or protect pickup
                    Vector3 defendPoint = new Vector3(50, 0, 50); // Center of arena
                    if (Vector3.Distance(agent.Pos, defendPoint) > 10.0f)
                    {
                        targetPos = defendPoint; // Return to base
                        hasTarget = true;
                    }
                    
                    // Attack anyone in range without moving
                    if (genericEnemies.Count > 0)
                    {
                        // Just look at them (Simulated by hasTarget = true but pos is same)
                         var nearest = genericEnemies.OrderBy(e => Vector3.Distance(agent.Pos, e.Pos)).First();
                         if (Vector3.Distance(agent.Pos, nearest.Pos) < 30.0f)
                         {
                             // We don't move, but we will aim at them in the Aiming block below
                             // Logic handled by default rotation to target
                         }
                    }
                    break;
                }
            }
            // --- 🧊 BOUNDARY GUARD 🛡️ ---
            float arenaSize = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize;
            targetPos = Vector3.Clamp(targetPos, new Vector3(5, 2, 5), new Vector3(arenaSize - 5, 2, arenaSize - 5));

            if (!float.IsFinite(targetPos.X) || !float.IsFinite(targetPos.Z)) targetPos = agent.Pos;

            // --- 🤖 SEARCH RESCUE: If no clear target, Wander! ---
            if (!hasTarget)
            {
                if (_world.Has<AIBehavior>(agent.Ent))
                {
                    ref var b = ref _world.Get<AIBehavior>(agent.Ent);
                    b.CurrentState = AIState.Searching; 
                    
                    // Pick a random spot in the arena to wander towards 🗺️🏃‍♂️
                    float limit = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize;
                    targetPos = new Vector3((float)_rnd.NextDouble() * limit, 2, (float)_rnd.NextDouble() * limit);
                    hasTarget = true;
                }
            }

            // --- 🧠 🔘 AI PUZZLE SOLVING (Interactive Triggers) ---
            if (_world.Has<AIBehavior>(agent.Ent) && _world.Has<AIPath>(agent.Ent))
            {

                ref var b = ref _world.Get<AIBehavior>(agent.Ent);

                // 1. Detect if we are blocked by a locked door 🚪🔒
                int blockedTriggerId = -1;
                _world.Query(new QueryDescription().WithAll<Transform, Door>(), (ref Transform dt, ref Door door) => 
                {
                    if (!door.IsOpen && door.RequiredTriggerId > 0)
                    {
                        if (Vector3.Distance(agent.Pos, dt.Position) < 10.0f) // Near a locked door (Increased check range)
                        {
                            blockedTriggerId = door.RequiredTriggerId;
                        }
                    }
                });

                if (blockedTriggerId > 0)
                {
                    // 2. Find the matching pressure plate 🔘
                    Vector3 platePos = Vector3.Zero;
                    bool foundPlate = false;
                    _world.Query(new QueryDescription().WithAll<Transform, PressurePlate>(), (ref Transform pt, ref PressurePlate plate) => 
                    {
                        if (plate.TriggerId == blockedTriggerId)
                        {
                            platePos = pt.Position;
                            foundPlate = true;
                        }
                    });

                    if (foundPlate)
                    {
                        // 3. Diversion: Go to plate first!
                        targetPos = platePos;
                        hasTarget = true;
                        if (b.CurrentState != AIState.SolvingPuzzle)
                        {
                            b.CurrentState = AIState.SolvingPuzzle;
                            Console.WriteLine($"[Behavior] Entity {agent.Ent.Id} (P{agent.PlayerId}) Switching to PUZZLE SOLVING (Trigger {blockedTriggerId}) 🔘🧠");
                        }
                    }
                }
                else if (b.CurrentState == AIState.SolvingPuzzle)
                {
                    // Door must be open now, resume normal behavior
                    b.CurrentState = AIState.Searching; 
                }
            }

            // --- 🔋 LOCK IN DECISION ---
            // --- 🔋 LOCK IN DECISION ---
            if (hasTarget)
            {
                // CRITICAL FIX: Actually update the pathing target! 🤦‍♂️📍
                // Threshold lowered to 0.1f (10cm) for responsive chasing 🏃‍♂️💨
                if (Vector3.DistanceSquared(targetPos, pathComp.TargetPosition) > 0.1f)
                {
                    pathComp.TargetPosition = targetPos; 
                    aiComp.DecisionTimer = 0.3f; // 300ms reaction time (Human-like) 🧠
                }
                else
                {
                    // Target hasn't changed much, retain old target but reset timer
                    aiComp.DecisionTimer = 0.3f; // Stable updates
                }
            }
        } // END if(needsNewDecision) 🛑

            // --- 🔫 FALLBACK AUTO-SHOOT FOR HEADLESS AGENTS (C# LOGIC) ---
            // Auto-Shoot runs for all AI. Cooldown prevents double-fire. Brain Shoot commands are handled separately.
            if (validTargets.Count > 0)
            {
                // 🎯 THREAT ASSESSMENT MATRIX: Evaluate all targets with scoring
                (Entity Ent, Vector3 Pos) bestTarget = default;
                float bestThreatScore = float.MinValue;
                
                if (currentTargetEntity != Entity.Null && validTargets.Any(t => t.Ent == currentTargetEntity))
                {
                    // VALIDATE INTENTIONAL TARGET (No Friendly Fire!) 🛡️
                    bool isValid = true;
                    if (_world.Has<VoidCrystal>(currentTargetEntity))
                    {
                        var vc = _world.Get<VoidCrystal>(currentTargetEntity);
                        if (vc.TeamId == (agent.PlayerId - 1)) isValid = false; // Abort if targeting own crystal
                    }

                    if (isValid)
                    {
                        // Stick with intentional target if still valid
                        bestTarget = validTargets.First(t => t.Ent == currentTargetEntity);
                    }
                }
                else
                {
                    // THREAT SCORING: Consider multiple factors
                    foreach (var target in validTargets)
                    {
                        float score = 0;
                        float dist = Vector3.Distance(agent.Pos, target.Pos);
                        
                        // LINE-OF-SIGHT CHECK 👁️ - Heavy penalty for targets behind walls
                        Vector3 dir = Vector3.Normalize(target.Pos - agent.Pos);
                        var (hitT, hitEnt, hitN) = _physics.RaycastEntity(agent.Pos + Vector3.UnitY * 0.5f, dir, dist, agent.Ent);
                        if (hitT < dist * 0.9f && hitEnt != target.Ent)
                        {
                            // Wall or other obstacle blocking line of sight
                            score -= 200; // Heavy penalty - don't shoot through walls!
                        }
                        
                        // Distance factor (closer = higher threat, max 50 points)
                        score += Math.Max(0, 50 - dist * 2);
                        
                        // Health factor (low health = easy kill = higher priority)
                        if (_world.Has<Health>(target.Ent))
                        {
                            float hp = _world.Get<Health>(target.Ent).Current;
                            score += (100 - hp) * 0.3f; // Low HP = +30 points max
                        }
                        
                        // Target type factor (Void Crystals are PRIMARY objective)
                        if (_world.Has<VoidCrystal>(target.Ent))
                        {
                            var crystal = _world.Get<VoidCrystal>(target.Ent);
                            // TEAM FILTER: Only attack ENEMY crystals!
                            // RED player (Name="RED") should attack BLUE crystals (TeamId=1)
                            // BLUE player (Name="BLUE") should attack RED crystals (TeamId=0)
                            int myTeamId = agent.PlayerId - 1; // 0=Red, 1=Blue (Robust ID Check)
                            
                            // HARD BLOCK: NEVER target own crystals - skip entirely! 🛡️
                            if (crystal.TeamId == myTeamId)
                            {
                                continue; // Skip this target completely - it's OUR crystal!
                            }
                            
                            if (crystal.IsVulnerable)
                            {
                                // Only prioritize VULNERABLE enemy crystals
                                score += 150; // ENEMY crystals get MAXIMUM priority!
                            }
                            else
                            {
                                // Invulnerable main crystal - IGNORE (attack outer crystals first)
                                score -= 500;
                            }
                        }
                        else if (_world.Has<Enemy>(target.Ent))
                            score += 20;  // Enemies are secondary
                        else if (_world.Has<Player>(target.Ent))
                            score += 40;  // Players are high value
                        
                        // Personality influence (learned preferences)
                        if (_world.Has<AIBehavior>(agent.Ent))
                        {
                            var ai = _world.Get<AIBehavior>(agent.Ent);
                            // Brave AI prefer close targets
                            if (dist < 10 && ai.BraveryScore > 0.6f)
                                score += 15;
                            // Accurate AI prefer stationary targets (like crystals)
                            if (_world.Has<VoidCrystal>(target.Ent) && ai.AccuracyConfidence > 0.5f)
                                score += 10;
                        }
                        
                        // Only accept targets with reasonable scores (reject own crystals, etc.)
                        if (score > bestThreatScore && score > -100)
                        {
                            bestThreatScore = score;
                            bestTarget = target;
                        }
                    }
                    
                    if (Random.Shared.Next(300) < 1)
                        Console.WriteLine($"[ThreatMatrix] Selected target with score {bestThreatScore:F1} 🎯");
                }
                
                var nearest = bestTarget;

                    float shootDist = Vector3.Distance(agent.Pos, nearest.Pos);
                    ref var pComp = ref _world.Get<Player>(agent.Ent);
                    

                    // Shoot if looking at enemy and in range
                    if (shootDist < 25.0f)
                    {
                        // Look at checks passed implicitly by Movement/Look logic generally facing target
                        // But let's force a check:
                        Vector3 toEnemy = Vector3.Normalize(nearest.Pos - agent.Pos);
                        ref var t = ref _world.Get<Transform>(agent.Ent);

                        // AIM ASSIST 🎯
                        // Force turn to face target if we aren't moving (or even if we are!)
                        Vector3 lookDir = toEnemy;
                        lookDir.Y = 0; // Flatten look direction
                        if (lookDir != Vector3.Zero)
                        {
                            aimingEntities.Add(agent.Ent.Id); // 🎯 OVERRIDE MOVEMENT ROTATION
                            lookDir = Vector3.Normalize(lookDir);
                            // Negate direction - CreateWorld uses opposite forward convention
                            var targetRot = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, -lookDir, Vector3.UnitY));
                            t.Rotation = Quaternion.Slerp(t.Rotation, targetRot, dt * 10.0f);
                            _physics.SetPose(agent.Handle, t.Position, t.Rotation);
                        }

                        if (pComp.ShootCooldown <= 0)
                        {
                            // FORCE rotation to face target IMMEDIATELY before shooting
                            Vector3 shootDir = toEnemy;
                            shootDir.Y = 0;
                            if (shootDir.LengthSquared() > 0.001f)
                            {
                                shootDir = Vector3.Normalize(shootDir);
                                // Negate direction - CreateWorld uses opposite forward convention
                                var shootRot = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, -shootDir, Vector3.UnitY));
                                t.Rotation = shootRot; // IMMEDIATE rotation, no Slerp
                                _physics.SetPose(agent.Handle, t.Position, t.Rotation);
                            }
                            
                            Vector3 forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                            float aimDot = Vector3.Dot(forward, toEnemy);
                            

                            // REMOVED aimDot check - just shoot!
                            var wt = _world.Has<WeaponTier>(agent.Ent) ? _world.Get<WeaponTier>(agent.Ent) : new WeaponTier(WeaponType.Standard, 1);
                            pComp.ShootCooldown = 0.5f * wt.FireRateMultiplier; 
                            
                            // ⚔️ DAMAGE BOOST CHECK
                            float dmgMult = pComp.DamageBoostTimer > 0 ? 2.0f : 1.0f;
                            
                            GameEngine.Instance?.SpawnProjectile(t.Position + forward * 1.5f, forward, pComp.PlayerId, agent.Ent.Id, FactionType.Player, wt, dmgMult);
                            // Silently fire (debug log removed for performance)
                        }
                }
            } // END validTargets check

            if (hasTarget)
            {
                if (_world.Has<AIPath>(agent.Ent))
                {
                    ref var path = ref _world.Get<AIPath>(agent.Ent);
                    // Only recalculate if target moved significantly ( > 2.0m) 🛡️⚡
                    if (Vector3.DistanceSquared(path.TargetPosition, targetPos) > 4.0f || !hasTarget)
                    {
                        path.TargetPosition = targetPos;
                        path.NeedsRecalculation = true;
                    }
                }
            }
        }

        // Generic Enemy AI 👾🛸
        foreach (var enemy in genericEnemies)
        {
            var eData = _world.Get<Enemy>(enemy.Ent);
            
            // TEAM-BASED TARGETING 🏴 - RED soldiers attack BLUE player, BLUE soldiers attack RED player
            string targetTeam = eData.TeamId == 0 ? "BLUE" : "RED";
            var enemyAgents = agents.Where(a => a.Team == targetTeam).ToList();
            
            if (enemyAgents.Count > 0)
            {
                // INTELLIGENT TARGETING 🧠✨
                // 1. Prioritize Vulnerable Crystals (Critical Objectives)
                // 2. Target Players/Enemies
                // 3. Ignore Invulnerable Crystals (Waste of ammo)
                var nearestEnemy = enemyAgents.OrderBy(a => {
                    float score = Vector3.Distance(enemy.Pos, a.Pos);
                    
                    if (_world.Has<VoidCrystal>(a.Ent))
                    {
                        var crystal = _world.Get<VoidCrystal>(a.Ent);
                        if (!crystal.IsVulnerable) score += 10000.0f; // 🛡️ IGNORE INVULNERABLE
                        else score -= 100.0f; // 🎯 PRIORITIZE VULNERABLE
                    }
                    return score;
                }).First();
                Vector3 moveTarget = nearestEnemy.Pos;
                float distToPlayer = Vector3.Distance(enemy.Pos, nearestEnemy.Pos);

                // --- ARCHETYPE BEHAVIOR 🧠 ---
                switch (eData.Type)
                {
                    case EnemyType.Swarmer:
                        // ALWAYS CHARGE 🏎️⚡ + FLOCKING 🐝
                        Vector3 flockForce = Vector3.Zero;
                        int swarmerCount = 0;
                        _world.Query(in _enemyQuery, (Entity otherE, ref Transform otherT) => {
                            if (otherE == enemy.Ent) return;
                            float d = Vector3.Distance(enemy.Pos, otherT.Position);
                            if (d < 15.0f) // Flocking Radius
                            {
                                // Cohesion (Pull to center)
                                flockForce += (otherT.Position - enemy.Pos) * 0.05f;
                                // Separation (Push away if too close)
                                if (d < 4.0f) flockForce -= (otherT.Position - enemy.Pos) * 0.5f;
                                swarmerCount++;
                            }
                        });
                        moveTarget = nearestEnemy.Pos + flockForce;
                        break;

                    case EnemyType.Sniper:
                        // MAINTAIN DISTANCE (40-60) 🎯🛰️ + ORBITING 🛸
                        ref var eComp = ref _world.Get<Enemy>(enemy.Ent);
                        eComp.StrafingTimer -= dt;
                        if (eComp.StrafingTimer <= 0)
                        {
                            eComp.StrafingDirection = (Random.Shared.NextDouble() > 0.5) ? 1 : -1;
                            eComp.StrafingTimer = 2.0f + (float)Random.Shared.NextDouble() * 3.0f;
                        }

                        Vector3 toPlayer = nearestEnemy.Pos - enemy.Pos;
                        Vector3 strafeVec = Vector3.Normalize(new Vector3(-toPlayer.Z, 0, toPlayer.X)) * eComp.StrafingDirection;

                        if (distToPlayer < 35.0f) // Panic Retreat! 🏃‍♂️
                        {
                            moveTarget = enemy.Pos - Vector3.Normalize(toPlayer) * 30.0f;
                        }
                        else if (distToPlayer > 55.0f) // Close in
                        {
                            moveTarget = nearestEnemy.Pos + strafeVec * 10.0f;
                        }
                        else // Orbit
                        {
                            moveTarget = enemy.Pos + strafeVec * 15.0f;
                        }
                        break;

                    case EnemyType.Tank:
                        // SLOW INEXORABLE ADVANCE 🛡️🏗️
                        moveTarget = nearestEnemy.Pos;
                        break;
                    case EnemyType.Stalker:
                    default:
                        // MAINTAIN MEDIUM RANGE (15-25) 🐆
                        if (distToPlayer < 15.0f)
                            moveTarget = enemy.Pos + Vector3.Normalize(enemy.Pos - nearestEnemy.Pos) * 15.0f;
                        else if (distToPlayer > 25.0f)
                            moveTarget = nearestEnemy.Pos;
                        else
                            moveTarget = enemy.Pos;
                        break;
                }

                if (_world.Has<AIPath>(enemy.Ent))
                {
                    ref var path = ref _world.Get<AIPath>(enemy.Ent);
                    
                    // Safety check moveTarget
                    if (float.IsFinite(moveTarget.X))
                    {
                        path.TargetPosition = moveTarget;
                        path.NeedsRecalculation = true;
                    }
                }
            }
        }

        // --- 3. COMBAT & SPAWNING ---
        // Projectile firing handled by GameEngine for frame-sync authority. 🛡️


        // AI Auto-Shooting handled by CombatSystem.cs exclusively! 🛡️
        // Duplicate logic removed to enforce fire-rate limits.

        // Spawn logic now handled by EnemySpawnSystem & PickupSpawnSystem

        // --- 4. LIFECYCLE ---
        var finished = new List<Entity>();
        _world.Query(in _constructionQuery, (Entity e, ref Construction c, ref Transform t) => {
            c.Progress += c.Speed * dt;
            t.Scale = Vector3.Lerp(Vector3.Zero, c.TargetScale, Math.Clamp(c.Progress, 0, 1));
            if (c.Progress >= 1.0f) finished.Add(e);
        });
        foreach (var e in finished) if (_world.IsAlive(e)) _world.Remove<Construction>(e);

        _world.Query(in _lifetimeQuery, (Entity e, ref Lifetime lt) => {
            lt.RemainingSeconds -= dt;
            if (lt.RemainingSeconds <= 0 && _world.IsAlive(e)) _world.Destroy(e);
        });

        // 5.2 PARTICLE PHYSICS & FADING 🌟
        _world.Query(in _particleQuery, (ref VisualParticle p, ref Transform t, ref MeshRenderer mr, ref Lifetime lt) => {
            // Physics
            t.Position += p.Velocity * dt;
            p.Velocity += Vector3.UnitY * p.Gravity * dt; 
            
            // Billboard (Face Camera - Approximate)
            // Just simple rotation for now, quads usually face up or camera. 
            // Let's make them rotate wildly like confetti or sparkles
            t.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.Normalize(p.Velocity + Vector3.UnitY), dt * 3.0f);

            // Color Fading 🎨
            float progress = 1.0f - (lt.RemainingSeconds / lt.TotalSeconds);
            mr.Color = Vector4.Lerp(p.StartColor, p.EndColor, progress);
        });

        // 5.3 PROJECTILES 🏹GOAL COLLECTION 🔗✨ ---
        int goalsTriggered = 0;
        var goalsToRemove = new List<Entity>();
        
        _world.Query(in _sideGoalQuery, (Entity sideGoalEnt, ref Transform tGoal) =>
        {
            foreach (var pPos in players)
            {
                if (Vector3.Distance(tGoal.Position, pPos) < 4.0f) // Collection radius
                {
                    goalsTriggered++;
                    _audio.PlaySound("checkpoint", volume: 0.8f, position: tGoal.Position);
                    goalsToRemove.Add(sideGoalEnt);
                    break;
                }
            }
        });

        // Apply Side Goal Updates (SAFE: No nested Query) 🛡️
        foreach(var e in goalsToRemove) _world.Destroy(e);
        
        // 5.2 VOID CRYSTAL DESTRUCTION (Third Goal) 🔮💥
        int crystalsDestroyed = 0;
        int numRedOuter = 0;
        int numBlueOuter = 0;
        var ancients = new List<(Entity Ent, int TeamId)>();
        var crystalsToRemove = new List<Entity>();

        _world.Query(in _voidCrystalQuery, (Entity e, ref VoidCrystal vc, ref Health h, ref Transform t) => {
            if (h.Current <= 0)
            {
                crystalsToRemove.Add(e);
                crystalsDestroyed++;
                
                // 💥 EXPLOSION VFX
                GameEngine.Instance.SpawnExplosion(t.Position, 3.0f, new Vector4(0.8f, 0, 1, 1)); // Purple Boom
                _audio.PlaySound("explosion_large", volume: 1.0f, position: t.Position);
                _audio.PlaySound("objective_complete", volume: 1.0f); // Feedback

                Console.WriteLine($"[Objective] VOID CRYSTAL DESTROYED at {t.Position}! 🔮💥");
            }
            else
            {
                if (vc.IsMainCrystal)
                {
                    ancients.Add((e, vc.TeamId));
                }
                else
                {
                    if (vc.TeamId == 0) numRedOuter++;
                    else if (vc.TeamId == 1) numBlueOuter++;
                }
            }
        });
        
        // UNLOCK ANCIENTS if defenses are down! 🔓🛡️
        foreach (var ancient in ancients)
        {
            ref var vc = ref _world.Get<VoidCrystal>(ancient.Ent);
            bool shouldBeVulnerable = (ancient.TeamId == 0 && numRedOuter == 0) || 
                                      (ancient.TeamId == 1 && numBlueOuter == 0);
            
            if (vc.IsVulnerable != shouldBeVulnerable)
            {
                vc.IsVulnerable = shouldBeVulnerable;
                if (shouldBeVulnerable)
                {
                    Console.WriteLine($"[GameLogic] TEAM {ancient.TeamId} ANCIENT IS NOW VULNERABLE! 🔥💀");
                    _world.Get<MeshRenderer>(ancient.Ent).Color = new Vector4(1, 1, 1, 1); // Flash White/Bright
                }
            }
        }

        foreach(var e in crystalsToRemove) 
        {
             // 🏆 MASSIVE REWARD
             _world.Query(in _playerQuery, (ref Player p) => {
                 p.LastReward += 1000.0f; // Big reward for objective
                 p.CumulativeReward += 1000.0f;
             });
             _world.Destroy(e);
        }

        // 5.3 Side goals give XP but do NOT unlock exit anymore.
        // Exit unlocking is handled EXCLUSIVELY by QuestSystem (main quest completion).
        if (goalsTriggered > 0)
        {
            Console.WriteLine($"[SideGoal] {goalsTriggered} side goal(s) completed! +XP bonus.");
        }

        // --- 5.2 DIAMOND ANIMATION (Gated for Maritime) ---
        // Collection handled by PickupSystem.cs 💎
        if (GameEngine.Instance == null || !GameEngine.Instance.DisableAutoRespawn)
        {
            _world.Query(in _diamondQuery, (Entity e, ref Transform t, ref Diamond d) => {
                 t.Rotation *= Quaternion.CreateFromYawPitchRoll(dt * 2.0f, dt * 2.0f, 0); // Keep them spinning! 💎✨
            });
        }

        // --- 5. EXIT POINT DETECTION 🏁✨ ---
        // Co-op: Either player reaching exit advances BOTH to next floor
        var activeExits = new List<(Entity Ent, Vector3 Pos)>();
        _world.Query(in _exitQuery, (Entity e, ref Transform t, ref ExitPoint ep) => {
            if (ep.IsActive) activeExits.Add((e, t.Position));
        });

        foreach(var exit in activeExits)
        {
            bool exitTriggered = false;
            Vector3 exitPos = exit.Pos;
            
            // Check if ANY player is near the exit
            _world.Query(in _playerQuery, (Entity pEnt, ref Player p, ref Transform tp) =>
            {
                if (exitTriggered) return;
                float dist = Vector3.Distance(new Vector3(tp.Position.X, 0, tp.Position.Z), new Vector3(exitPos.X, 0, exitPos.Z));
                if (dist < 8.0f)
                {
                     Console.WriteLine($">>> 🏆 EXIT REACHED by {p.Name}! BOTH PLAYERS ADVANCE! 🏆 <<<");
                     exitTriggered = true;
                }
            });

            if (exitTriggered)
            {
                // Reward ALL players (co-op bonus)
                _world.Query(in _playerQuery, (Entity pEnt, ref Player p) =>
                {
                    p.LastReward += 1000.0f;
                    p.CumulativeReward += 1000.0f;
                    Console.WriteLine($"[Co-op] Player {p.Name} gets floor completion bonus! 🏆");
                });
                
                // Increment dungeon depth and trigger floor transition
                GameStateSystem.DungeonDepth++;
                GameStateSystem.IsFloorTransition = true;
                GameStateSystem.FloorTransitionTimer = 3.0f;
                Console.WriteLine($"[DUNGEON] Descending to Floor {GameStateSystem.DungeonDepth}...");
                
                if (GameEngine.Instance != null) GameEngine.Instance.TriggerReset();
                
                // Deactivate the exit
                if (_world.IsAlive(exit.Ent) && _world.Has<ExitPoint>(exit.Ent))
                {
                    ref var ep = ref _world.Get<ExitPoint>(exit.Ent);
                    ep.IsActive = false;
                }
            }
        }

        // --- 5.3 LAVA ZONE DAMAGE 🔥 ---
        var lavaZones = new List<(Vector3 Pos, float Radius, float DPS)>();
        _world.Query(new QueryDescription().WithAll<LavaZone, Transform>(), (ref Transform t, ref LavaZone lz) =>
        {
            lavaZones.Add((t.Position, lz.Radius, lz.DamagePerSecond));
        });

        _world.Query(in _playerQuery, (Entity pEnt, ref Player p, ref Transform tp, ref Health h) =>
        {
            // Skip if invulnerable from dash
            if (p.InvulnerabilityTimer > 0) return;
            
            foreach (var lava in lavaZones)
            {
                float dist2D = MathF.Sqrt((tp.Position.X - lava.Pos.X) * (tp.Position.X - lava.Pos.X) + 
                                         (tp.Position.Z - lava.Pos.Z) * (tp.Position.Z - lava.Pos.Z));
                if (dist2D < lava.Radius)
                {
                    h.Current -= lava.DPS * dt;
                    if (Random.Shared.NextDouble() < 0.02) // Occasional log
                        Console.WriteLine($"[Hazard] 🔥 Player {p.PlayerId} standing in LAVA! -{lava.DPS * dt:F1} HP");
                }
            }
        });

        // --- 5.4 TREASURE CHEST COLLECTION 🎁 ---
        var chestsList = new List<(Entity Ent, Vector3 Pos, TreasureChest Chest)>();
        _world.Query(new QueryDescription().WithAll<TreasureChest, Transform>(), (Entity e, ref Transform t, ref TreasureChest chest) =>
        {
            if (!chest.IsOpen) chestsList.Add((e, t.Position, chest));
        });
        
        // 🔍 DEBUG: Every second, log chest system status
        if ((int)(_accumulatedTime * 2) % 2 == 0 && chestsList.Count > 0)
        {
            float minDist = float.MaxValue;
            int closestPlayer = -1;
            _world.Query(in _playerQuery, (ref Player p, ref Transform tp) =>
            {
                foreach (var chest in chestsList)
                {
                    float d = Vector3.Distance(tp.Position, chest.Pos);
                    if (d < minDist) { minDist = d; closestPlayer = p.PlayerId; }
                }
            });
            Console.WriteLine($"[CHEST DEBUG] {chestsList.Count} chests available | Closest: Player {closestPlayer} @ {minDist:F0} units");
        }

        var chestsToOpen = new List<(Entity Ent, int PlayerId)>();
        _world.Query(in _playerQuery, (Entity pEnt, ref Player p, ref Transform tp) =>
        {
            foreach (var chest in chestsList)
            {
                float dist = Vector3.Distance(tp.Position, chest.Pos);
                // DEBUG: Always log chest proximity
                if (dist < 50.0f)
                    Console.WriteLine($"[Chest] Player {p.PlayerId} @ dist={dist:F1} from chest");
                if (dist < 30.0f) // MASSIVE collection radius - 30 units!
                {
                    chestsToOpen.Add((chest.Ent, p.PlayerId));
                    Console.WriteLine($"[Chest] 🎁🎁🎁 COLLECTING! Player {p.PlayerId} picked up chest! 🎁🎁🎁");
                    break;
                }
            }
        });

        foreach (var (chestEnt, playerId) in chestsToOpen)
        {
            if (!_world.IsAlive(chestEnt)) continue;
            ref var chest = ref _world.Get<TreasureChest>(chestEnt);
            if (chest.IsOpen) continue;
            
            chest.IsOpen = true;
            
            // Capture values
            var rewardType = chest.RewardType;
            var rewardAmount = chest.RewardAmount;
            
            // Get Position from Transform 🛡️
            ref var chestT = ref _world.Get<Transform>(chestEnt);
            Vector3 chestPos = chestT.Position;
            
            // Find the player to apply reward
            _world.Query(in _playerQuery, (Entity pEnt, ref Player p, ref Transform tp, ref Health h) =>
            {
                if (p.PlayerId != playerId) return;

                // Determine Color for Particles 🎨
                Vector4 pColor = new Vector4(1, 1, 1, 1);
                switch (rewardType)
                {
                   case ChestRewardType.Health: pColor = new Vector4(0, 1, 0, 1); break;
                   case ChestRewardType.XP: pColor = new Vector4(0, 0.5f, 1, 1); break;
                   case ChestRewardType.SpeedBoost: pColor = new Vector4(1, 1, 0, 1); break;
                   case ChestRewardType.DamageBoost: pColor = new Vector4(1, 0, 0, 1); break;
                   case ChestRewardType.Invulnerability: pColor = new Vector4(0.8f, 0.8f, 1, 1); break;
                }
                
                // SPAWN PARTICLES! 🎆
                for (int i = 0; i < 30; i++) // Increased count
                {
                    Vector3 vel = new Vector3(
                        (float)_rnd.NextDouble() - 0.5f,
                        (float)_rnd.NextDouble() - 0.5f,
                        (float)_rnd.NextDouble() - 0.5f
                    ) * 6.0f; // Soft Explosion

                    // Create Particle (Quad) ✨
                    _world.Create(
                        new Transform(chestPos + Vector3.UnitY * 1.0f) { Scale = new Vector3(1.5f, 1.5f, 1.5f) }, // 5x LARGER!
                        new MeshRenderer("cube") { Color = pColor }, // CUBE for visibility!
                        new VisualParticle { 
                            Velocity = vel + Vector3.UnitY * 8.0f, // HIGHER launch!
                            Gravity = -3.0f, // Even slower fall
                            StartColor = pColor,
                            EndColor = new Vector4(pColor.X, pColor.Y, pColor.Z, 0) // Fade to transparent
                        },
                        new Lifetime(2.0f + (float)_rnd.NextDouble() * 0.5f) // LONGER lifetime
                    );
                }
                Console.WriteLine($"[Chest] 🎆 Spawned 30 particles at {chestPos} (Color: {pColor})");
                // 🧠 AI BRAIN SIGNAL: Reward for looting! Teaches brain to seek chests
                p.LastReward += 50.0f; // Significant reward so brain learns to loot!
                p.CumulativeReward += 50.0f;
                switch (rewardType)
                {
                    case ChestRewardType.Health:
                        h.Current = MathF.Min(h.Current + rewardAmount, h.Max);
                        Console.WriteLine($"[Chest] 🎁 Player {p.PlayerId} found HEALTH! +{rewardAmount} HP");
                        _world.Create(new Transform(chestPos + Vector3.UnitY * 4), 
                            new FloatingText($"+{rewardAmount} HP", chestPos + Vector3.UnitY * 4, new Vector4(0, 1, 0, 1), 3f),
                            new Lifetime(3f));
                        break;
                    case ChestRewardType.XP:
                        p.CumulativeReward += rewardAmount;
                        p.DisplayReward += rewardAmount;
                        ProgressionSystem.AwardXP(_world, pEnt, rewardAmount);
                        Console.WriteLine($"[Chest] 🎁 Player {p.PlayerId} found XP! +{rewardAmount}");
                        _world.Create(new Transform(chestPos + Vector3.UnitY * 4), 
                            new FloatingText($"+{rewardAmount} XP!", chestPos + Vector3.UnitY * 4, new Vector4(0, 0.8f, 1, 1), 3f),
                            new Lifetime(3f));
                        break;
                    case ChestRewardType.SpeedBoost:
                        p.SpeedBoostTimer += rewardAmount;
                        Console.WriteLine($"[Chest] 🎁 Player {p.PlayerId} found SPEED BOOST! +{rewardAmount}s ⚡");
                        _world.Create(new Transform(chestPos + Vector3.UnitY * 4), 
                            new FloatingText($"SPEED BOOST {rewardAmount}s!", chestPos + Vector3.UnitY * 4, new Vector4(1, 1, 0, 1), 3f),
                            new Lifetime(3f));
                        break;
                    case ChestRewardType.DamageBoost:
                        p.DamageBoostTimer += rewardAmount;
                        Console.WriteLine($"[Chest] 🎁 Player {p.PlayerId} found DAMAGE BOOST! +{rewardAmount}s ⚔️");
                        _world.Create(new Transform(chestPos + Vector3.UnitY * 4), 
                            new FloatingText($"DAMAGE BOOST {rewardAmount}s!", chestPos + Vector3.UnitY * 4, new Vector4(1, 0.3f, 0, 1), 3f),
                            new Lifetime(3f));
                        break;
                    case ChestRewardType.Invulnerability:
                        p.InvulnerabilityTimer += rewardAmount;
                        Console.WriteLine($"[Chest] 🎁 Player {p.PlayerId} found INVULNERABILITY! +{rewardAmount}s 🛡️");
                        _world.Create(new Transform(chestPos + Vector3.UnitY * 4), 
                            new FloatingText($"INVULNERABLE {rewardAmount}s!", chestPos + Vector3.UnitY * 4, new Vector4(0.8f, 0.8f, 1, 1), 3f),
                            new Lifetime(3f));
                        break;
                    case ChestRewardType.Shotgun: // Handle shotgun explicitly if needed, or default
                        if (_world.Has<WeaponTier>(pEnt))
                        {
                            ref var wt = ref _world.Get<WeaponTier>(pEnt);
                            wt = new WeaponTier(WeaponType.Shotgun, wt.Tier);
                        }
                        else
                        {
                            _world.Add(pEnt, new WeaponTier(WeaponType.Shotgun, 1));
                        }
                        Console.WriteLine($"[Chest] 🎁 Player {p.PlayerId} found SHOTGUN! 🔫");
                        break;
                }
            });
            
            // Play sound and destroy chest + nearby label
            Vector3 chestDestroyPos = _world.Get<Transform>(chestEnt).Position;
            _audio.PlaySound("checkpoint", volume: 0.8f, position: chestDestroyPos);
            _world.Destroy(chestEnt);
            
            // 🧹 CLEANUP NEARBY FLOATING TEXT (Labels spawned with chest)
            var textEntitiesToDestroy = new List<Entity>();
            var floatTextQuery = new QueryDescription().WithAll<FloatingText, Transform>();
            _world.Query(in floatTextQuery, (Entity textEnt, ref FloatingText ft, ref Transform textT) =>
            {
                if (Vector3.Distance(textT.Position, chestDestroyPos) < 5.0f)
                {
                    textEntitiesToDestroy.Add(textEnt);
                }
            });
            foreach (var textEnt in textEntitiesToDestroy)
            {
                if (_world.IsAlive(textEnt)) _world.Destroy(textEnt);
            }
        }

        // --- Y-AXIS STABILIZATION + AI PATH MOVEMENT 📏🏎️ ---
        // SAFE: Collect entities first, then process individually with try-catch
        var aiEntities = new List<Entity>();
        var aiQuery = new QueryDescription().WithAll<Transform, RigidBody>().WithAny<Player, Enemy>();
        _world.Query(in aiQuery, (Entity e) => aiEntities.Add(e));
        
        foreach (var e in aiEntities)
        {
            try
            {
                if (!_world.IsAlive(e)) continue;
                if (!_world.Has<Transform>(e) || !_world.Has<RigidBody>(e)) continue;
                
                ref var gt = ref _world.Get<Transform>(e);
                ref var grb = ref _world.Get<RigidBody>(e);
                
                if (!grb.IsCreated || grb.Handle.Value < 0) continue;
                if (!_physics.BodyExists(grb.Handle)) continue;
                
                // --- AI PATH-BASED MOVEMENT 🏎️🧬 ---
                // Skip manual players
                if (_world.Has<Player>(e) && _world.Get<Player>(e).IsManualMoving) continue;
                
                float speed = 25.0f;
                if (_world.Has<Enemy>(e)) speed = _world.Get<Enemy>(e).MoveSpeed * 1.5f;
                if (_world.Has<Player>(e)) 
                {
                    speed = 30.0f;
                    // --- ROLE-BASED SPEED MULTIPLIERS 🏎️🎭 ---
                    if (_world.Has<AIBehavior>(e))
                    {
                        var role = _world.Get<AIBehavior>(e).CurrentRole;
                        var state = _world.Get<AIBehavior>(e).CurrentState;
                        
                        if (role == AIRole.Berserker) speed *= 1.4f; // Red is FAST 🏎️🔥
                        else if (role == AIRole.Hunter) speed *= 1.2f;
                        else if (role == AIRole.Scout && state == AIState.Retreating) speed *= 1.6f; // Run for your life! 🏃💨
                        else if (role == AIRole.Scout) speed *= 1.1f;
                        else if (role == AIRole.Scavenger) speed *= 1.15f;
                    }
                    
                    // ⚡ POWER-UP EFFECTS - WITH VISUAL FEEDBACK!
                    ref var pBoost = ref _world.Get<Player>(e);
                    bool hasBuff = false;
                    
                    if (pBoost.SpeedBoostTimer > 0) 
                    {
                        speed *= 2.0f; // DOUBLED speed! (was 1.6)
                        hasBuff = true;
                        if ((int)(pBoost.SpeedBoostTimer * 10) % 10 == 0) // Log every 1s
                            Console.WriteLine($"[Buff] ⚡ Player {pBoost.PlayerId} SPEED BOOST active: {pBoost.SpeedBoostTimer:F1}s @ speed {speed:F0}");
                    }
                    if (pBoost.DamageBoostTimer > 0) 
                    {
                        hasBuff = true;
                        if ((int)(pBoost.DamageBoostTimer * 10) % 10 == 0)
                            Console.WriteLine($"[Buff] ⚔️ Player {pBoost.PlayerId} DAMAGE BOOST active: {pBoost.DamageBoostTimer:F1}s");
                    }
                    if (pBoost.InvulnerabilityTimer > 0) 
                    {
                        hasBuff = true;
                        if ((int)(pBoost.InvulnerabilityTimer * 10) % 10 == 0)
                            Console.WriteLine($"[Buff] 🛡️ Player {pBoost.PlayerId} INVULNERABLE active: {pBoost.InvulnerabilityTimer:F1}s");
                    }
                    
                    // VISUAL GLOW: Change player mesh color when buffed! ✨
                    if (hasBuff && _world.Has<MeshRenderer>(e))
                    {
                        ref var mr = ref _world.Get<MeshRenderer>(e);
                        // Flash between white and original color
                        float flash = MathF.Sin((float)DateTime.Now.TimeOfDay.TotalSeconds * 10) * 0.5f + 0.5f;
                        mr.Color = new Vector4(mr.Color.X + flash * 0.5f, mr.Color.Y + flash * 0.5f, mr.Color.Z + flash * 0.5f, 1);
                    }
                }
                
                Vector3 dir = Vector3.Zero;
                bool hasTarget = false;
                
                if (_world.Has<AIPath>(e))
                {
                    ref var path = ref _world.Get<AIPath>(e);
                    
                    if (path.Nodes != null && path.Nodes.Count > 0 && path.CurrentNodeIndex < path.Nodes.Count)
                    {
                        Vector3 targetNode = path.Nodes[path.CurrentNodeIndex];
                        Vector3 toNode = targetNode - gt.Position;
                        
                        if (toNode.LengthSquared() > 0.0001f)
                        {
                            dir = Vector3.Normalize(toNode);
                            hasTarget = true;
                        }
                    }
                    
                    
                    // --- POSITION-BASED ANTI-STUCK 🛡️🚨 ---
                    // Track actual position change instead of velocity (wall bouncing fools velocity checks)
                    if (_physics.BodyExists(grb.Handle))
                    {
                        float posDelta = Vector2.Distance(
                            new Vector2(gt.Position.X, gt.Position.Z),
                            new Vector2(path.LastSavedPosition.X, path.LastSavedPosition.Z));
                        
                        path.StuckTimer += dt;
                        
                        // Every 0.5 seconds, check if we actually moved
                        if (path.StuckTimer > 0.5f)
                        {
                            bool wantsToMove = dir.LengthSquared() > 0.1f || hasTarget;
                            bool hasntMoved = posDelta < 2.0f; // Less than 2 units in 0.5s = stuck
                            
                            if (wantsToMove && hasntMoved && _world.Has<Enemy>(e)) // Only rescue ENEMIES, not players!
                            {
                                // 🏠 NO TELEPORT! Just recalculate path back to spawn room
                                path.CurrentNodeIndex = path.Nodes?.Count ?? 0;
                                path.TargetPosition = path.SpawnPosition; // Head back to spawn room
                                path.NeedsRecalculation = true;
                                // NO teleport — enemies stay where they are and walk back
                            }
                            
                            // Reset timer and save current position
                            path.StuckTimer = 0;
                            path.LastSavedPosition = gt.Position;
                        }
                        
                        // Constant micro-jitter when trying to move but blocked
                        if (dir.LengthSquared() > 0.1f)
                        {
                            var vel = _physics.GetLinearVelocity(grb.Handle);
                            float velMag = new Vector2(vel.X, vel.Z).Length();
                            if (velMag < 2.0f)
                            {
                                float jitterAngle = (float)(Random.Shared.NextDouble() * Math.PI * 2);
                                Vector3 jitter = new Vector3(MathF.Cos(jitterAngle), 0, MathF.Sin(jitterAngle)) * 30.0f;
                                _physics.ApplyImpulse(grb.Handle, jitter);
                            }
                        }
                    }

                    // WANDERING Logic when no target
                    if (!hasTarget)
                    {
                        if (path.TargetPosition == Vector3.Zero || path.StuckTimer > 0.5f)
                        {
                            // Pick random direction more frequently
                            float angle = (float)(Random.Shared.NextDouble() * Math.PI * 2);
                            Vector3 randomDir = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                            path.TargetPosition = gt.Position + randomDir * 20f;
                            path.StuckTimer = 0;
                        }
                        
                        Vector3 toWander = path.TargetPosition - gt.Position;
                        if (toWander.LengthSquared() > 0.01f)
                        {
                            dir = Vector3.Normalize(toWander);
                        }
                    }
                }
                
                if (dir.LengthSquared() > 0.0001f)
                {
                    if (!_physics.BodyExists(grb.Handle)) continue;
                    
                    // --- 🧭 SIMPLE 8-DIRECTION NAVIGATION (Map-Based) 🛡️ ---
                    // Always find best passable direction toward target
                    Vector3 bestDir = dir;
                    float bestScore = float.MinValue;
                    
                    // 8 directions: N, NE, E, SE, S, SW, W, NW
                    Vector3[] directions = new Vector3[] 
                    {
                        new Vector3(0, 0, 1),   // N
                        new Vector3(0.707f, 0, 0.707f),  // NE
                        new Vector3(1, 0, 0),   // E
                        new Vector3(0.707f, 0, -0.707f), // SE
                        new Vector3(0, 0, -1),  // S
                        new Vector3(-0.707f, 0, -0.707f), // SW
                        new Vector3(-1, 0, 0),  // W
                        new Vector3(-0.707f, 0, 0.707f)  // NW
                    };
                    
                    foreach (var testDir in directions)
                    {
                        // Check map data only - simple and reliable
                        float testDist = 4.0f;
                        Vector3 checkPos = gt.Position + testDir * testDist;
                        int tx = (int)(checkPos.X / Engine.Services.MapCreator.TileSize);
                        int tz = (int)(checkPos.Z / Engine.Services.MapCreator.TileSize);
                        
                        bool blocked = false;
                        if (Engine.Services.MapCreator.MapData != null &&
                            tx >= 0 && tx < Engine.Services.MapCreator.Width &&
                            tz >= 0 && tz < Engine.Services.MapCreator.Height)
                        {
                            blocked = Engine.Services.MapCreator.MapData[tx, tz] == 1; // 1 = Wall only
                        }
                        
                        if (blocked) continue;
                        
                        // Score: How aligned is this direction with target direction?
                        float alignment = Vector3.Dot(testDir, Vector3.Normalize(dir));
                        
                        if (alignment > bestScore)
                        {
                            bestScore = alignment;
                            bestDir = testDir;
                        }
                    }
                    
                    dir = bestDir;

                    // --- 🔄 AUTO-ROTATION: Look where you move! ---
                    // This prevents the "sliding" appearance and helps projectiles fire correctly.
                    // CRITICAL: We skip this if the agent is a Player receiving BRAIN COMMANDS (since Brain handles aiming).
                    bool receivingBrainLook = false;
                    if (_world.Has<Player>(e))
                    {
                        int pId = _world.Get<Player>(e).PlayerId;
                        if (_aiInputs.TryGetValue(pId - 1, out var brainCmd) && brainCmd.LookDirection != Vector3.Zero)
                        {
                            receivingBrainLook = true;
                        }
                    }

                    if (!aimingEntities.Contains(e.Id) && dir.LengthSquared() > 0.01f && !receivingBrainLook)
                    {
                        var targetRot = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, dir, Vector3.UnitY));
                        gt.Rotation = Quaternion.Slerp(gt.Rotation, targetRot, dt * 8.0f); // Smooth key movement
                        _physics.SetPose(grb.Handle, gt.Position, gt.Rotation);
                    }

                    // SMOOTH MOVEMENT (Lerp velocity) ⛸️✨
                    Vector3 targetVel = new Vector3(dir.X * speed, 0, dir.Z * speed);
                    Vector3 currentVel = _physics.GetLinearVelocity(grb.Handle);
                    
                    // Acceleration Factor: 8.0f = snappy but smooth. 
                    _physics.SetLinearVelocity(grb.Handle, Vector3.Lerp(currentVel, targetVel, dt * 8.0f));
                }
                else if (_world.Has<Player>(e) && !_world.Get<Player>(e).IsManualMoving)
                {
                    // FALLBACK: Random wandering
                    float angle = (float)(Random.Shared.NextDouble() * MathF.PI * 2);
                    Vector3 randomDir = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                    if (_physics.BodyExists(grb.Handle))
                        _physics.SetLinearVelocity(grb.Handle, new Vector3(randomDir.X * speed * 0.5f, 0, randomDir.Z * speed * 0.5f));
                }
            }
            catch (Exception) { /* Suppress physics crashes silently */ }
        }
    }

    // --- SPAWNING HELPERS removed — now in EnemySpawnSystem & PickupSpawnSystem ---
    public void SpawnExplosion(Vector3 center, Vector4 color)
    {
        // 1. CORE FLASH (Instant, bright, short-lived)
        _world.Create(
            new Transform(center) { Scale = Vector3.Zero },
            new MeshRenderer("sphere") { Color = new Vector4(1, 1, 1, 1) }, // White flash
            new Particle(Vector3.Zero, new Vector4(color.X, color.Y, color.Z, 0.0f), 0.3f, 0f),
            new Construction() { Progress = 0, Speed = 4.0f, TargetScale = Vector3.One * 15.0f }, // The "Boom" ring
            new Lifetime(0.3f)
        );

        // 3. OBSIDIAN SHARDS (Gravity-defying debris)
        for (int i = 0; i < 40; i++) 
        {
            var dir = Vector3.Normalize(new Vector3(
                (float)Random.Shared.NextDouble() - 0.5f,
                (float)Random.Shared.NextDouble() - 0.1f, // Mostly horizontal/up
                (float)Random.Shared.NextDouble() - 0.5f));
            
            float speed = 25.0f + (float)Random.Shared.NextDouble() * 35f;
            float life = 0.6f + (float)Random.Shared.NextDouble() * 1.2f;

            _world.Create(
                new Transform(center) { Scale = Vector3.One * (0.3f + (float)Random.Shared.NextDouble() * 0.5f) },
                new MeshRenderer("cube") { Color = color },
                new Particle(dir * speed, color, life, 15.0f), // Gravity pull
                new Lifetime(life)
            );
        }

        // 4. LINGERING SMOKE (Rising dark plumes)
        for (int i = 0; i < 20; i++)
        {
            var dir = new Vector3((float)Random.Shared.NextDouble()-0.5f, (float)Random.Shared.NextDouble() * 0.5f + 0.5f, (float)Random.Shared.NextDouble()-0.5f) * 8.0f;
            _world.Create(
                new Transform(center) { Scale = Vector3.One * 2.5f },
                new MeshRenderer("sphere") { Color = new Vector4(0.1f, 0.1f, 0.1f, 0.8f) },
                new Particle(dir, new Vector4(0.2f, 0.2f, 0.2f, 0.0f), 2.0f, -3.0f), // Rising/Floating smoke
                new Lifetime(2.0f)
            );
        }

        // --- AUDIO HOOKS 🔊 ---
        _audio.PlaySound("death", volume: 1.0f, position: center);
        
        // Physics Shockwave Impulse
        _world.Query(in _allDynamicQuery, (Entity neighborEnt, ref Transform nt, ref RigidBody nrb) =>
        {
             if (!nrb.IsCreated) return;
             float dist = Vector3.Distance(center, nt.Position);
             if (dist < 12.0f && dist > 0.1f) {
                 var diff = nt.Position - center;
                 if (diff.LengthSquared() > 0.001f)
                 {
                    var force = Vector3.Normalize(diff) * (400.0f / (dist * 0.5f + 1));
                    _physics.ApplyImpulse(nrb.Handle, force);
                 }
             }
        });
    }

    public void SpawnImpact(Vector3 pos, Vector4 color)
    {
        // SMALL SPARKS ⚡
        for (int i = 0; i < 5; i++)
        {
             var dir = Vector3.Normalize(new Vector3(
                (float)Random.Shared.NextDouble() - 0.5f,
                (float)Random.Shared.NextDouble() - 0.5f,
                (float)Random.Shared.NextDouble() - 0.5f));

             _world.Create(
                new Transform(pos) { Scale = Vector3.One * 0.2f },
                new MeshRenderer("cube") { Color = new Vector4(1, 1, 0, 1) }, // Yellow Sparks
                new Particle(dir * 10.0f, new Vector4(1, 1, 0, 1), 0.3f, 0f), 
                new Lifetime(0.3f)
            );
        }
    }
}
