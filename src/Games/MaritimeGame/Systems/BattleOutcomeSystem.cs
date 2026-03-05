using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;
using Engine;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// BattleOutcomeSystem — Handles ship destruction sequences, battle win conditions,
    /// kill feed notifications, and visual hull damage progression.
    /// BIG GAMEPLAY: This transforms dead ships from "instantly invisible" into dramatic sinking sequences.
    /// </summary>
    public class BattleOutcomeSystem : ISystem
    {
        private World _world;
        private float _time;
        private float _checkTimer;
        private bool _battleOver;
        private string _winner = "";
        private float _victoryTimer;

        // Track which ships we've already processed death for (by Entity ID)
        private HashSet<int> _sinkingShips = new();
        private HashSet<int> _processedDeaths = new();

        // === NIGHT BATTLE ===
        private bool _isNightBattle = false;
        private float _nightTransition = 0; // 0=day, 1=full night
        public static bool IsNight => _staticIsNight;
        private static bool _staticIsNight = false;
        public static float NightDarkness = 0;
        private float _starShellTimer = 0;
        private List<(Vector3 pos, float timer)> _starShells = new();

        // === MINE FIELDS ===
        private List<(Vector3 pos, bool detonated)> _minePositions = new();
        private bool _minesSpawned = false;

        // === REPAIR CREWS ===
        private float _repairAccum = 0;
        private Dictionary<int, float> _lastDamageTime = new(); // Track when ship was last damaged

        // === FLEET STATS THROTTLE ===
        private float _statsTimer = 0;
        private const float STATS_INTERVAL = 0.25f; // Update HUD stats 4x/s

        // === CACHED QUERIES ===
        private readonly QueryDescription _fireQuery;
        private readonly QueryDescription _moraleQuery;
        private readonly QueryDescription _shipComponentQuery;
        private readonly QueryDescription _deathQuery;
        private readonly QueryDescription _sinkQuery;
        private readonly QueryDescription _damageColorQuery;
        private readonly QueryDescription _statsQuery;
        private readonly QueryDescription _magDetQuery;
        private readonly QueryDescription _blastQuery;
        private readonly QueryDescription _boatQuery;
        private readonly QueryDescription _lifeQuery;
        private readonly QueryDescription _squallPosQuery;
        private readonly QueryDescription _squallFireQuery;

        // === ADDITIONAL CACHED QUERIES (moved from inline) ===
        private readonly QueryDescription _depthChargeQuery;
        private readonly QueryDescription _repairQuery;
        private readonly QueryDescription _nightShellQuery;
        private readonly QueryDescription _mineSpawnQuery;
        private readonly QueryDescription _mineProxQuery;
        private readonly QueryDescription _moraleRetQuery;
        private readonly QueryDescription _surrenderQuery;
        private readonly QueryDescription _retreatQuery;
        private readonly QueryDescription _boostQuery;
        private readonly QueryDescription _atollQuery;
        private readonly QueryDescription _atollEnemyQuery;

        public BattleOutcomeSystem(World world)
        {
            _world = world;
            _battleOver = false;
            BattleState.RedTotal = BattleState.BlueTotal = 0;

            _fireQuery          = new QueryDescription().WithAll<ShipComponent, Health, Transform>();
            _moraleQuery        = new QueryDescription().WithAll<ShipComponent, Health>();
            _shipComponentQuery = new QueryDescription().WithAll<ShipComponent>();
            _deathQuery         = new QueryDescription().WithAll<ShipComponent, Transform, Health, Faction>();
            _sinkQuery          = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _damageColorQuery   = new QueryDescription().WithAll<ShipComponent, Transform, Health, MeshRenderer, Faction>();
            _statsQuery         = new QueryDescription().WithAll<ShipComponent, Health>();
            _magDetQuery        = new QueryDescription().WithAll<ShipComponent, Transform, Health, Weapon>();
            _blastQuery         = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _boatQuery          = new QueryDescription().WithAll<Particle, Faction, Transform, Lifetime>();
            _lifeQuery          = new QueryDescription().WithAll<ShipComponent, Transform>();
            _squallPosQuery     = new QueryDescription().WithAll<ShipComponent, Transform>();
            _squallFireQuery    = new QueryDescription().WithAll<ShipComponent, Transform>();

            // Cached queries previously allocated inline every frame
            _depthChargeQuery   = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _repairQuery        = new QueryDescription().WithAll<ShipComponent, Health, Transform>();
            _mineSpawnQuery     = new QueryDescription().WithAll<ShipComponent, Transform>();
            _mineProxQuery      = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _nightShellQuery    = new QueryDescription().WithAll<ShipComponent, Transform>();
            _moraleRetQuery     = new QueryDescription().WithAll<ShipComponent, Health>();
            _surrenderQuery     = new QueryDescription().WithAll<ShipComponent, AIBehavior, Transform>();
            _retreatQuery       = new QueryDescription().WithAll<ShipComponent, AIBehavior>();
            _boostQuery         = new QueryDescription().WithAll<ShipComponent>();
            _atollQuery         = new QueryDescription().WithAll<ShipComponent, Transform>();
            _atollEnemyQuery    = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
        }

        public void ResetBattleState()
        {
            _battleOver = false;
            _winner = "";
            _time = 0;
            _checkTimer = 0;
            _victoryTimer = 0;
            _sinkingShips.Clear();
            _processedDeaths.Clear();
            _isNightBattle = false;
            _nightTransition = 0;
            BattleState.RedTotal = BattleState.BlueTotal = 0;
            BattleState.BattleTime = 0;

            // 🔄 RESET STATIC BATTLE STATE — prevents victory screen persisting after R restart
            BattleState.IsBattleOver = false;
            BattleState.WinnerName = "";
            BattleState.RedKills = 0;
            BattleState.BlueKills = 0;
            BattleState.RedAlive = 0;
            BattleState.BlueAlive = 0;
            BattleLog.Clear();
        }

        public void Update(float dt)
        {
            // ⏱️ TimeScale kept at 1.0 (slow-mo kill cam removed — caused permanent 10% speed)
            BattleState.TimeScale = 1.0f;

            _time += dt;
            _checkTimer += dt;
            BattleState.BattleTime = _time;

            // === 1. SHIP SINKING ANIMATION ===
            ProcessSinkingShips(dt);

            // === 2. DETECT NEW DEATHS & SPAWN SINKING ===
            DetectNewDeaths();

            // === 3. HULL DAMAGE COLOR PROGRESSION ===
            UpdateDamageColors(dt);

            // === 4. FIRE DOT SYSTEM 🔥 ===
            ProcessFireDamage(dt);

            // === 5. FLEET MORALE 📊 ===
            UpdateMorale(dt);

            // === 6. MAGAZINE DETONATION 💣 ===
            ProcessMagazineDetonations();

            // === 7. RESCUE CREWS 🚣 ===
            ProcessRescueCrews(dt);

            // === 8. WEATHER SQUALLS 🌧️ ===
            ProcessWeatherSqualls(dt);

            // === 9. DEPTH CHARGES 💣 ===
            ProcessDepthCharges(dt);

            // === 10. SHIP REPAIR CREWS 🔧 ===
            ProcessRepairCrews(dt);

            // === 11. NIGHT BATTLE 🌙 ===
            ProcessNightBattle(dt);

            // === 12. MINE FIELDS 💣 ===
            ProcessMineFields(dt);

            // === 13. SHORE BATTERIES 🏰 ===
            ProcessShoreBatteries(dt);

            // === 14. MORALE-DRIVEN RETREAT 🏳️ ===
            ProcessMoraleRetreat(dt);

            // === 15. FLEET STATS (throttled to 4x/s for GC relief) ===
            _statsTimer += dt;
            if (_statsTimer >= STATS_INTERVAL)
            {
                _statsTimer = 0;
                UpdateFleetStats();
            }

            // === 16. BATTLE OUTCOME CHECK (every 1 second) ===
            if (_checkTimer >= 1.0f)
            {
                _checkTimer = 0;
                CheckBattleOutcome();
            }

            // === 16. VICTORY SEQUENCE + AUTO-RESTART ===
            if (_battleOver)
            {
                _victoryTimer += dt;
                
                // Auto-restart after 10 seconds
                if (_victoryTimer > 10.0f)
                {
                    Console.WriteLine("[BATTLE] 🔄 Auto-restarting...");
                    GameEngine.Instance?.TriggerManualReset();
                }
            }
        }

        /// <summary>
        /// Fire DOT — burning ships take damage over time, spawn fire particles, auto-extinguish.
        /// </summary>
        private void ProcessFireDamage(float dt)
        {
            var query = _fireQuery;
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Health h, ref Transform t) =>
            {
                if (!ship.IsOnFire || ship.IsSinking) return;
                
                ship.FireTimer -= dt;
                
                // Fire damage: 10 HP/s
                float fireDmg = 10.0f * dt;
                h.Current -= fireDmg;
                ship.FireDamageAccum += fireDmg;
                
                // Fire particles 🔥
                if (Random.Shared.NextDouble() < 0.04) // Reduced from 15% to 4% to cut particle spam
                {
                    Vector3 firePos = t.Position + new Vector3(
                        (float)(Random.Shared.NextDouble() - 0.5) * 10.0f,
                        5.0f + (float)Random.Shared.NextDouble() * 8.0f,
                        (float)(Random.Shared.NextDouble() - 0.5) * 10.0f
                    );
                    Vector3 fireVel = new Vector3(0, 3.0f + (float)Random.Shared.NextDouble() * 2.0f, 0);
                    _world.Create(
                        new Transform(firePos) { Scale = new Vector3(2.0f + (float)Random.Shared.NextDouble() * 2.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.4f, 0.1f, 0.7f), ShaderId = "unlit" },
                        new Particle(fireVel, new Vector4(0, -0.1f, -0.1f, -0.5f), 1.5f, 0f),
                        new Lifetime(1.5f)
                    );
                }
                
                // Auto-extinguish after timer runs out
                if (ship.FireTimer <= 0)
                {
                    ship.IsOnFire = false;
                    if (ship.FireDamageAccum > 0)
                    {
                        BattleLog.Add($"🧯 {FleetHelper.GetFleetLabel(ship.FleetId)} {ship.Type} fire extinguished! ({(int)ship.FireDamageAccum} fire dmg)", BattleLogType.Status);
                    }
                    ship.FireDamageAccum = 0;
                }
            });
        }

        /// <summary>
        /// Fleet morale — drops when ships sink, flagship takes heavy damage, or outnumbered.
        /// Low morale = slower movement (applied in ShipMovementSystem via Morale field).
        /// Flagship death causes severe ongoing morale drain (command disruption).
        /// </summary>
        private void UpdateMorale(float dt)
        {
            // Check which fleets have lost their flagship (command disruption)
            bool redFlagshipDead = true, blueFlagshipDead = true;
            var flagQuery = _moraleQuery;
            _world.Query(in flagQuery, (ref ShipComponent ship, ref Health h) =>
            {
                if (ship.Role != ShipRole.Flagship) return;
                if (FleetHelper.IsRedSide(ship.FleetId) && !h.IsDead) redFlagshipDead = false;
                if (!FleetHelper.IsRedSide(ship.FleetId) && !h.IsDead) blueFlagshipDead = false;
            });

            var query = _shipComponentQuery;
            _world.Query(in query, (ref ShipComponent ship) =>
            {
                if (ship.IsSinking) return;

                // Gradual morale recovery (+0.5%/s)
                ship.Morale = Math.Min(100.0f, ship.Morale + 0.5f * dt);

                // ⚓ COMMAND DISRUPTION: Flagship death = ongoing morale drain
                bool myFlagshipDead = FleetHelper.IsRedSide(ship.FleetId) ? redFlagshipDead : blueFlagshipDead;
                if (myFlagshipDead)
                {
                    ship.Morale = Math.Max(10.0f, ship.Morale - 2.0f * dt); // -2%/s, floor at 10%
                }
            });
        }

        /// <summary>
        /// Detect ships that just died and start their sinking sequence.
        /// </summary>
        private void DetectNewDeaths()
        {
            var query = _deathQuery;

            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref Faction faction) =>
            {
                if (!h.IsDead) return;
                if (_processedDeaths.Contains(e.Id)) return;

                // FIRST TIME THIS SHIP DIED — start sinking sequence
                _processedDeaths.Add(e.Id);
                _sinkingShips.Add(e.Id);

                // Mark the ship as sinking
                ship.IsSinking = true;
                ship.SinkTimer = 0f;

                // (Slow-mo kill cam removed — was causing permanent 10% game speed)

                // Kill feed notification
                string fleetLabel = FleetHelper.GetFleetLabel(ship.FleetId);
                string shipName = $"{fleetLabel} {ship.Type}";
                if (ship.Role == ShipRole.Flagship) shipName += " (FLAGSHIP)";

                string killMsg = $"💀 {shipName} SUNK!";
                BattleLog.Add(killMsg, BattleLogType.Sunk);

                BattleState.AddKill(killMsg);

                // Track kills
                if (FleetHelper.IsRedSide(ship.FleetId))
                {
                    BattleState.BlueKills++; // Blue killed a Red ship
                    BattleState.RecordShipKill(false, ship.Type.ToString()); // Blue scored the kill
                    // Removed: Console kill debug (perf)
                }
                else
                {
                    BattleState.RedKills++; // Red killed a Blue ship
                    BattleState.RecordShipKill(true, ship.Type.ToString()); // Red scored the kill
                    // Removed: Console kill debug (perf)
                }

                // DEATH EXPLOSION — big VFX burst
                SpawnDeathExplosion(t.Position, ship.Type);

                // 🚣 SPAWN LIFEBOATS from sinking ship
                SpawnLifeboats(t.Position, ship.FleetId);

                // 📊 MORALE DROP — allied ships lose morale when a friend sinks
                float moraleDrop = ship.Role == ShipRole.Flagship ? 25.0f : 15.0f;
                int sunkFleetId = ship.FleetId;
                var moraleQuery = _shipComponentQuery;
                _world.Query(in moraleQuery, (ref ShipComponent ally) =>
                {
                    if (FleetHelper.IsAllied(ally.FleetId, sunkFleetId) && !ally.IsSinking)
                    {
                        ally.Morale = Math.Max(0, ally.Morale - moraleDrop);
                    }
                });

                // Removed: Console battle log (perf)
            });
        }

        /// <summary>
        /// Animate sinking ships — gradual descent, increasing roll, secondary explosions.
        /// </summary>
        private void ProcessSinkingShips(float dt)
        {
            var query = _sinkQuery;

            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (!ship.IsSinking) return;

                ship.SinkTimer += dt;
                float sinkTime = ship.SinkTimer;

                // Sinking duration depends on ship size (bigger ships sink slower)
                float sinkDuration = ship.Type switch
                {
                    ShipType.Battleship => 12.0f,
                    ShipType.Carrier => 15.0f,
                    ShipType.Cruiser => 8.0f,
                    ShipType.Destroyer => 5.0f,
                    ShipType.Submarine => 4.0f,
                    ShipType.TorpedoBoat => 3.0f,
                    _ => 6.0f
                };

                float progress = Math.Clamp(sinkTime / sinkDuration, 0f, 1f);

                // --- FADE OUT as ship sinks ---
                if (_world.Has<MeshRenderer>(e))
                {
                    ref var mr = ref _world.Get<MeshRenderer>(e);
                    mr.Color = new System.Numerics.Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, 1.0f - progress);
                }

                // --- SINKING DESCENT ---
                // Accelerating descent (slow start, faster as it goes under)
                float sinkDepth = progress * progress * 80.0f; // Max 80 units below surface
                t.Position = new Vector3(t.Position.X, -sinkDepth, t.Position.Z);

                // --- ROLL (listing to one side) ---
                float rollAngle = progress * MathF.PI * 0.4f; // Up to ~72 degrees roll
                Vector3 fwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                Quaternion rollQuat = Quaternion.CreateFromAxisAngle(Vector3.Normalize(fwd), rollAngle);
                
                // Preserve original yaw but add progressive roll
                float yaw = FleetHelper.IsRedSide(ship.FleetId) ? 0 : MathF.PI;
                Quaternion baseRot = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0);
                t.Rotation = Quaternion.Normalize(baseRot * rollQuat);

                // --- BOW DIP (ship goes down by the bow) ---
                float pitch = progress * 0.3f; // Slight pitch forward
                Quaternion pitchQuat = Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
                t.Rotation = Quaternion.Normalize(t.Rotation * pitchQuat);

                // --- SECONDARY EXPLOSIONS (during sinking) ---
                if (sinkTime > 1.0f && sinkTime < sinkDuration * 0.7f)
                {
                    // Random explosions along the hull
                    if (Random.Shared.NextSingle() < dt * 2.0f) // ~2 per second
                    {
                        Vector3 explodePos = t.Position + new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 30f,
                            Random.Shared.NextSingle() * 10f,
                            (Random.Shared.NextSingle() - 0.5f) * 50f);
                        SpawnSecondaryExplosion(explodePos);
                    }
                }

                // --- FINAL: Remove entity after fully sunk ---
                if (progress >= 1.0f)
                {
                    _sinkingShips.Remove(e.Id);
                    t.Position = new Vector3(t.Position.X, -500f, t.Position.Z);
                    // Make mesh invisible
                    if (_world.Has<MeshRenderer>(e))
                    {
                        ref var mr = ref _world.Get<MeshRenderer>(e);
                        mr.Color = new System.Numerics.Vector4(0, 0, 0, 0);
                    }
                    t.Scale = System.Numerics.Vector3.Zero; // Zero scale = invisible
                    ship.IsSinking = false;
                }
            });
        }

        /// <summary>
        /// Shift hull colors based on damage — healthy=normal, damaged=orange tint, critical=red.
        /// Also applies to turret details.
        /// </summary>
        private void UpdateDamageColors(float dt)
        {
            var query = _damageColorQuery;

            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref MeshRenderer mr, ref Faction faction) =>
            {
                if (h.IsDead) return;

                float hpPct = h.Current / h.Max;

                // Only modify color when ship is damaged (< 75% HP)
                if (hpPct >= 0.75f) return;

                // Base hull color
                Vector4 baseColor;
                if (faction.Type == FactionType.Red)
                    baseColor = new Vector4(0.82f, 0.80f, 0.78f, 1.0f);
                else
                    baseColor = new Vector4(0.25f, 0.28f, 0.35f, 1.0f);

                if (hpPct > 0.50f)
                {
                    // LIGHT DAMAGE (50-75%): subtle warm tint
                    float t2 = 1.0f - (hpPct - 0.50f) / 0.25f; // 0 at 75%, 1 at 50%
                    Vector4 warmTint = new Vector4(0.15f * t2, 0.05f * t2, -0.05f * t2, 0);
                    mr.Color = baseColor + warmTint;
                }
                else if (hpPct > 0.25f)
                {
                    // MODERATE DAMAGE (25-50%): orange/brown scorch marks
                    float t2 = 1.0f - (hpPct - 0.25f) / 0.25f;
                    mr.Color = new Vector4(
                        MathHelper.Lerp(baseColor.X, 0.45f, t2),
                        MathHelper.Lerp(baseColor.Y, 0.30f, t2),
                        MathHelper.Lerp(baseColor.Z, 0.15f, t2),
                        1.0f);
                }
                else
                {
                    // CRITICAL DAMAGE (<25%): dark burnt hull
                    float t2 = 1.0f - hpPct / 0.25f;
                    mr.Color = new Vector4(
                        MathHelper.Lerp(0.45f, 0.20f, t2),
                        MathHelper.Lerp(0.30f, 0.12f, t2),
                        MathHelper.Lerp(0.15f, 0.08f, t2),
                        1.0f);
                }

                // 💨 BATTLE DAMAGE SMOKE — damaged ships trail black smoke
                // Smoke intensity increases with damage: light at 50%, thick at <25%
                float smokeChance = hpPct < 0.25f ? 0.25f : 0.08f; // More smoke when critical
                if (Random.Shared.NextSingle() < smokeChance)
                {
                    float smokeAlpha = hpPct < 0.25f ? 0.5f : 0.3f;
                    float smokeSize = hpPct < 0.25f ? 6.0f : 3.5f;
                    Vector3 smokePos = t.Position + new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * 12f,
                        4.0f + Random.Shared.NextSingle() * 6f,
                        (Random.Shared.NextSingle() - 0.5f) * 12f);
                    Vector3 smokeVel = new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * 2f,
                        4.0f + Random.Shared.NextSingle() * 3f,
                        (Random.Shared.NextSingle() - 0.5f) * 2f);
                    _world.Create(
                        new Transform(smokePos) { Scale = new Vector3(smokeSize) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.1f, 0.1f, 0.1f, smokeAlpha), ShaderId = "unlit" },
                        new Particle(smokeVel, new Vector4(0.05f, 0.05f, 0.05f, -0.06f), smokeSize * 0.8f, -0.15f),
                        new Lifetime(3.0f + Random.Shared.NextSingle() * 2f)
                    );
                }

                // ⚓ SHIP LISTING — critically damaged ships tilt to one side
                if (hpPct < 0.30f)
                {
                    // List severity: 0° at 30% HP → 15° at 0% HP
                    float listSeverity = (0.30f - hpPct) / 0.30f; // 0→1
                    float maxListAngle = MathF.PI / 12f; // 15 degrees max
                    float listDir = (e.Id % 2 == 0) ? 1f : -1f; // Port or starboard
                    // Add slow oscillation for dramatic effect
                    float oscillation = 1f + MathF.Sin(BattleState.BattleTime * 0.8f) * 0.15f;
                    float listAngle = listSeverity * maxListAngle * listDir * oscillation;
                    t.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, listAngle);
                }
            });
        }

        /// <summary>
        /// Count alive ships and total HP for each fleet — feeds the HUD.
        /// </summary>
        private void UpdateFleetStats()
        {
            int redAlive = 0, redTotal = 0, blueAlive = 0, blueTotal = 0;
            float redHP = 0, redMaxHP = 0, blueHP = 0, blueMaxHP = 0;

            var query = _statsQuery;
            _world.Query(in query, (ref ShipComponent ship, ref Health h) =>
            {
                if (FleetHelper.IsRedSide(ship.FleetId))
                {
                    redTotal++;
                    redMaxHP += h.Max;
                    if (!h.IsDead) { redAlive++; redHP += h.Current; }
                }
                else
                {
                    blueTotal++;
                    blueMaxHP += h.Max;
                    if (!h.IsDead) { blueAlive++; blueHP += h.Current; }
                }
            });

            BattleState.RedAlive = redAlive; BattleState.RedTotal = redTotal;
            BattleState.BlueAlive = blueAlive; BattleState.BlueTotal = blueTotal;
            BattleState.RedHPPercent = redMaxHP > 0 ? redHP / redMaxHP : 0;
            BattleState.BlueHPPercent = blueMaxHP > 0 ? blueHP / blueMaxHP : 0;
        }

        /// <summary>
        /// Check if battle is over: flagship sunk AND 50%+ losses, OR 75%+ fleet destroyed.
        /// </summary>
        private void CheckBattleOutcome()
        {
            if (_battleOver) return;

            // Check flagship status
            bool redFlagshipAlive = false, blueFlagshipAlive = false;
            var query = _statsQuery; // Reuse cached query
            _world.Query(in query, (ref ShipComponent ship, ref Health h) =>
            {
                if (ship.Role == ShipRole.Flagship)
                {
                    if (FleetHelper.IsRedSide(ship.FleetId) && !h.IsDead) redFlagshipAlive = true;
                    if (!FleetHelper.IsRedSide(ship.FleetId) && !h.IsDead) blueFlagshipAlive = true;
                }
            });

            // Win conditions — require SIGNIFICANT losses, not just flagship
            string reason = "";
            
            // Condition 1: Flagship sunk AND 50%+ fleet losses
            if (!redFlagshipAlive && BattleState.RedTotal > 0 && BattleState.RedAlive <= BattleState.RedTotal * 0.5f)
            {
                _winner = "BLUE"; reason = "Red Flagship sunk + fleet crippled!";
            }
            else if (!blueFlagshipAlive && BattleState.BlueTotal > 0 && BattleState.BlueAlive <= BattleState.BlueTotal * 0.5f)
            {
                _winner = "RED"; reason = "Blue Flagship sunk + fleet crippled!";
            }
            // Condition 2: 75%+ fleet destroyed (regardless of flagship)
            else if (BattleState.RedTotal > 0 && BattleState.RedAlive <= BattleState.RedTotal * 0.25f)
            {
                _winner = "BLUE"; reason = "Red fleet destroyed (75%+ losses)!";
            }
            else if (BattleState.BlueTotal > 0 && BattleState.BlueAlive <= BattleState.BlueTotal * 0.25f)
            {
                _winner = "RED"; reason = "Blue fleet destroyed (75%+ losses)!";
            }

            if (_winner != "")
            {
                _battleOver = true;
                BattleState.IsBattleOver = true;
                BattleState.WinnerName = _winner;
                string victoryMsg = $"BATTLE OVER -- {_winner} FLEET VICTORIOUS ({reason})";
                BattleLog.Add(victoryMsg, BattleLogType.Critical);
                BattleLog.Add("Press ENTER to restart battle", BattleLogType.Status);
                BattleState.AddKill("");
                BattleState.AddKill(victoryMsg);

                // 📊 SCORE SUMMARY — detailed after-action report
                string summary = BattleState.GenerateBattleSummary();
                Console.WriteLine(summary);
                
                // Push summary lines to battle log for HUD display
                foreach (var line in summary.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    BattleLog.Add(line.Trim(), BattleLogType.Status);
                }
                
                Console.WriteLine("Press ENTER to restart...");
            }
        }

        // ========== VFX HELPERS ==========

        private void SpawnDeathExplosion(Vector3 pos, ShipType type)
        {
            float explosionScale = type switch
            {
                ShipType.Battleship => 25.0f,
                ShipType.Carrier => 30.0f,
                ShipType.Cruiser => 18.0f,
                ShipType.Destroyer => 12.0f,
                _ => 8.0f
            };

            // Main fireball
            _world.Create(
                new Transform(pos + Vector3.UnitY * 5f) { Scale = new Vector3(explosionScale) },
                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.7f, 0.2f, 0.9f), ShaderId = "unlit" },
                new Particle(Vector3.UnitY * 3f, new Vector4(0, -0.1f, -0.1f, -0.4f), explosionScale * 0.15f, -2.0f),
                new Lifetime(1.5f)
            );

            // Secondary fireballs
            for (int i = 0; i < 1; i++) // was 3
            {
                Vector3 offset = new Vector3(
                    (Random.Shared.NextSingle() - 0.5f) * explosionScale * 2f,
                    Random.Shared.NextSingle() * explosionScale * 0.5f,
                    (Random.Shared.NextSingle() - 0.5f) * explosionScale * 2f);

                Vector3 vel = Vector3.Normalize(offset) * 15f + Vector3.UnitY * 8f;
                float size = explosionScale * (0.3f + Random.Shared.NextSingle() * 0.4f);

                _world.Create(
                    new Transform(pos + offset) { Scale = new Vector3(size) },
                    new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.5f + Random.Shared.NextSingle() * 0.3f, 0.1f, 0.8f), ShaderId = "unlit" },
                    new Particle(vel, new Vector4(-0.2f, -0.1f, 0, -0.3f), size * 0.1f, -1.5f),
                    new Lifetime(1.2f + Random.Shared.NextSingle() * 0.5f)
                );
            }

            // Black smoke column (rises high, lasts long)
            for (int i = 0; i < 3; i++)
            {
                float delay = i * 0.15f;
                Vector3 smokeVel = new Vector3(
                    (Random.Shared.NextSingle() - 0.5f) * 3f,
                    5f + Random.Shared.NextSingle() * 8f,
                    (Random.Shared.NextSingle() - 0.5f) * 3f);

                _world.Create(
                    new Transform(pos + Vector3.UnitY * (i * 3f)) { Scale = new Vector3(explosionScale * 0.6f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.1f, 0.1f, 0.1f, 0.5f), ShaderId = "unlit" },
                    new Particle(smokeVel, new Vector4(0.05f, 0.05f, 0.05f, -0.08f), explosionScale * 0.1f, -0.3f),
                    new Lifetime(3.0f + Random.Shared.NextSingle() * 2f)
                );
            }

            for (int i = 0; i < 4; i++)
            {
                float angle = i * MathF.PI * 2f / 6f;
                Vector3 splashDir = new Vector3(MathF.Cos(angle), 0.5f, MathF.Sin(angle));
                Vector3 splashVel = splashDir * (10f + Random.Shared.NextSingle() * 15f);

                _world.Create(
                    new Transform(pos) { Scale = new Vector3(3.0f) },
                    new MeshRenderer("sphere") { Color = new Vector4(0.7f, 0.85f, 1.0f, 0.6f), ShaderId = "unlit" },
                    new Particle(splashVel, new Vector4(0, 0, 0, -0.3f), 0.5f, -0.5f),
                    new Lifetime(1.5f)
                );
            }

            // 📸 CAMERA SHAKE — subtle screen jolt (reduced to prevent jarring shake)
            float shakeAmount = type switch
            {
                ShipType.Battleship => 2.0f,
                ShipType.Carrier => 2.5f,
                ShipType.Cruiser => 1.5f,
                _ => 1.0f
            };
            BattleState.ShakeIntensity = Math.Max(BattleState.ShakeIntensity, shakeAmount);
            BattleState.ShakeTimer = 0.3f;

            // 🪨 DEBRIS CHUNKS — hull fragments flying outward
            int debrisCount = type switch
            {
                ShipType.Battleship => 4, // was 8
                ShipType.Carrier => 5,    // was 10
                ShipType.Cruiser => 3,    // was 6
                _ => 2                    // was 4
            };
            for (int d = 0; d < debrisCount; d++)
            {
                float dAngle = Random.Shared.NextSingle() * MathF.PI * 2f;
                float dPitch = (Random.Shared.NextSingle() - 0.3f) * MathF.PI; // Mostly upward
                float dSpeed = 15f + Random.Shared.NextSingle() * 30f;
                Vector3 debrisVel = new Vector3(
                    MathF.Cos(dAngle) * MathF.Cos(dPitch) * dSpeed,
                    MathF.Abs(MathF.Sin(dPitch)) * dSpeed * 1.5f, // Bias upward
                    MathF.Sin(dAngle) * MathF.Cos(dPitch) * dSpeed);
                
                float debrisSize = 0.5f + Random.Shared.NextSingle() * 2.5f;
                Vector4 debrisColor = Random.Shared.Next(3) switch
                {
                    0 => new Vector4(0.3f, 0.3f, 0.3f, 1.0f),  // Dark metal
                    1 => new Vector4(0.5f, 0.35f, 0.2f, 1.0f),  // Rusty brown
                    _ => new Vector4(0.15f, 0.15f, 0.15f, 1.0f)  // Charred black
                };
                
                // Debris uses gravity via Particle velocity decay
                _world.Create(
                    new Transform(pos + new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * explosionScale,
                        Random.Shared.NextSingle() * 5f,
                        (Random.Shared.NextSingle() - 0.5f) * explosionScale))
                    { Scale = new Vector3(debrisSize) },
                    new MeshRenderer("cube") { Color = debrisColor, ShaderId = "lit" },
                    new Particle(debrisVel, new Vector4(0, 0, 0, 0), 0, -0.02f),
                    new Lifetime(1.5f + Random.Shared.NextSingle() * 1f)
                );
            }

            // 🔥 BURNING OIL SLICKS — spreading fuel fires on water surface
            int oilPatchCount = type switch
            {
                ShipType.Battleship => 3,
                ShipType.Carrier => 4,
                ShipType.Cruiser => 2,
                _ => 1
            };
            for (int oil = 0; oil < oilPatchCount; oil++)
            {
                float oilAngle = Random.Shared.NextSingle() * MathF.PI * 2f;
                float oilDist = 20f + Random.Shared.NextSingle() * explosionScale * 2f;
                Vector3 oilPos = new Vector3(
                    pos.X + MathF.Cos(oilAngle) * oilDist,
                    0.15f, // Just above water
                    pos.Z + MathF.Sin(oilAngle) * oilDist);
                
                float oilSize = 4f + Random.Shared.NextSingle() * 8f;
                Vector3 driftVel = new Vector3(
                    MathF.Cos(oilAngle) * 2f,
                    0,
                    MathF.Sin(oilAngle) * 2f);
                
                // Dark oil patch
                _world.Create(
                    new Transform(oilPos) { Scale = new Vector3(oilSize, 0.2f, oilSize) },
                    new MeshRenderer("cube") { Color = new Vector4(0.05f, 0.05f, 0.02f, 0.7f), ShaderId = "unlit" },
                    new Particle(driftVel, new Vector4(0, 0, 0, -0.03f), oilSize * 0.5f, 0),
                    new Lifetime(5.0f + Random.Shared.NextSingle() * 3f)
                );
                
                // Fire on the oil
                _world.Create(
                    new Transform(oilPos + Vector3.UnitY * 0.5f) { Scale = new Vector3(oilSize * 0.6f) },
                    new MeshRenderer("sphere") { Color = new Vector4(1f, 0.5f, 0.1f, 0.6f), ShaderId = "unlit" },
                    new Particle(driftVel + Vector3.UnitY * 1.5f, new Vector4(0, -0.02f, -0.01f, -0.04f), oilSize * 0.3f, -0.1f),
                    new Lifetime(4.0f + Random.Shared.NextSingle() * 3f)
                );
            }
        }

        private void SpawnSecondaryExplosion(Vector3 pos)
        {
            _world.Create(
                new Transform(pos) { Scale = new Vector3(6.0f) },
                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.6f, 0.1f, 0.8f), ShaderId = "unlit" },
                new Particle(Vector3.UnitY * 5f, new Vector4(0, -0.1f, 0, -0.4f), 2.0f, -1.0f),
                new Lifetime(0.8f)
            );

            // Smoke puff
            _world.Create(
                new Transform(pos) { Scale = new Vector3(4.0f) },
                new MeshRenderer("sphere") { Color = new Vector4(0.15f, 0.15f, 0.15f, 0.4f), ShaderId = "unlit" },
                new Particle(Vector3.UnitY * 3f + new Vector3((Random.Shared.NextSingle()-0.5f)*2f, 0, (Random.Shared.NextSingle()-0.5f)*2f), 
                    new Vector4(0.05f, 0.05f, 0.05f, -0.1f), 1.5f, -0.2f),
                new Lifetime(2.5f)
            );
        }

        // ============================================================
        // 💣 MAGAZINE DETONATION — sinking ships with ammo explode!
        // ============================================================
        private HashSet<int> _detonatedShips = new();
        private HashSet<int> _pendingDetonations = new(); // Guard against chain in same frame
        
        private void ProcessMagazineDetonations()
        {
            _pendingDetonations.Clear();
            var query = _magDetQuery;
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref Weapon w) =>
            {
                if (!ship.IsSinking) return;
                if (_detonatedShips.Contains(e.Id)) return;
                if (_pendingDetonations.Contains(e.Id)) return; // Skip chain detonations this frame
                if (ship.SinkTimer < 2.0f) return; // Explode 2s after sinking starts
                
                // 30% chance of magazine detonation if ship still has ammo
                if (w.AmmoCount != 0 && Random.Shared.NextDouble() < 0.30)
                {
                    _detonatedShips.Add(e.Id);
                    Vector3 detonationPos = t.Position;
                    
                    BattleLog.Add($"💣 {FleetHelper.GetFleetLabel(ship.FleetId)} {ship.Type} MAGAZINE DETONATION!", BattleLogType.Critical);
                    
                    // Massive explosion VFX — reduced to 5 (was 20)
                    for (int p = 0; p < 5; p++)
                    {
                        Vector3 dir = new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 2f,
                            Random.Shared.NextSingle(),
                            (Random.Shared.NextSingle() - 0.5f) * 2f);
                        _world.Create(
                            new Transform(detonationPos + dir * 10f) { Scale = new Vector3(8.0f + Random.Shared.NextSingle() * 12.0f) },
                            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.3f + Random.Shared.NextSingle() * 0.4f, 0.1f, 0.9f), ShaderId = "unlit" },
                            new Particle(dir * 80f + Vector3.UnitY * 40f, new Vector4(0, -0.1f, -0.05f, -0.3f), 3.0f, -2.0f),
                            new Lifetime(3.0f)
                        );
                    }
                    
                    // Damage all ships within 300m — friend or foe!
                    float blastRadius = 300.0f;
                    float blastDamage = 500.0f;
                    int sourceId = e.Id; // Copy for inner lambda
                    var blastQuery = _blastQuery;
                    _world.Query(in blastQuery, (Entity be, ref ShipComponent bs, ref Transform bt, ref Health bh) =>
                    {
                        if (be.Id == sourceId) return;
                        if (bs.IsSinking) _pendingDetonations.Add(be.Id); // Defer chain detonations
                        float blastDist = Vector3.Distance(bt.Position, detonationPos);
                        if (blastDist < blastRadius)
                        {
                            float dmg = blastDamage * (1.0f - blastDist / blastRadius);
                            bh.Current -= dmg;
                            BattleLog.Add($"💥 {FleetHelper.GetFleetLabel(bs.FleetId)} {bs.Type} caught in blast! (-{(int)dmg})", BattleLogType.Hit);
                            
                            // 60% chance to ignite from blast
                            if (Random.Shared.NextDouble() < 0.60 && !bs.IsOnFire)
                            {
                                bs.IsOnFire = true;
                                bs.FireTimer = 10.0f;
                                bs.FireDamageAccum = 0;
                            }
                        }
                    });
                }
                else
                {
                    _detonatedShips.Add(e.Id); // Mark as checked even if no detonation
                }
            });
        }

        // ============================================================
        // 🚣 RESCUE CREWS — lifeboats from sunk ships
        // ============================================================
        private void SpawnLifeboats(Vector3 pos, int fleetId)
        {
            int count = 2 + Random.Shared.Next(3); // 2-4 lifeboats
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = new Vector3(
                    (Random.Shared.NextSingle() - 0.5f) * 60f,
                    -2.5f,
                    (Random.Shared.NextSingle() - 0.5f) * 60f);
                Vector3 driftVel = new Vector3(
                    (Random.Shared.NextSingle() - 0.5f) * 5f, 0,
                    (Random.Shared.NextSingle() - 0.5f) * 5f);
                
                Vector4 boatColor = FleetHelper.IsRedSide(fleetId) 
                    ? new Vector4(0.9f, 0.6f, 0.3f, 1.0f) 
                    : new Vector4(0.3f, 0.6f, 0.9f, 1.0f);
                
                _world.Create(
                    new Transform(pos + offset) { Scale = new Vector3(2.0f, 0.8f, 3.0f) },
                    new MeshRenderer("cube") { Color = boatColor, ShaderId = "unlit" },
                    new Particle(driftVel, new Vector4(0, 0, 0, -0.01f), 30.0f, 0f),
                    new Lifetime(30.0f),
                    new Faction(FleetHelper.IsRedSide(fleetId) ? FactionType.Red : FactionType.Blue)
                );
            }
        }

        private void ProcessRescueCrews(float dt)
        {
            // Check if any ship passes near lifeboats — boost morale
            var boatQuery = _boatQuery;
            var shipQuery = _lifeQuery;
            
            var boatsToRemove = new System.Collections.Generic.List<Entity>();
            _world.Query(in boatQuery, (Entity boat, ref Particle p, ref Faction boatFaction, ref Transform bt, ref Lifetime lt) =>
            {
                // Only process lifeboats (small entities with 30s lifetime)
                if (lt.TotalSeconds < 25.0f) return;
                
                // Copy to locals for nested lambda capture
                FactionType fType = boatFaction.Type;
                Vector3 boatPos = bt.Position;
                
                bool rescued = false;
                _world.Query(in shipQuery, (Entity ship, ref ShipComponent sc, ref Transform st) =>
                {
                    if (rescued) return;
                    if (sc.IsSinking) return;
                    if (!FleetHelper.IsAllied(sc.FleetId, fType == FactionType.Red ? 1 : 3)) return;
                    
                    float dist = Vector3.Distance(boatPos, st.Position);
                    if (dist < 100.0f)
                    {
                        // Rescued! Morale boost
                        sc.Morale = Math.Min(100.0f, sc.Morale + 5.0f);
                        rescued = true;
                        BattleLog.Add($"🚣 {FleetHelper.GetFleetLabel(sc.FleetId)} {sc.Type} rescued survivors! (+5 morale)", BattleLogType.Status);
                    }
                });
                
                if (rescued) lt.RemainingSeconds = 0; // Remove lifeboat
            });
        }

        // ============================================================
        // 🌧️ WEATHER SQUALLS — random squalls affect combat
        // ============================================================
        public static Vector3 SquallCenter = Vector3.Zero;
        public static float SquallRadius = 0;
        public static bool SquallActive = false;
        private float _squallTimer = 0;
        private float _nextSquallIn = 30.0f; // First squall in 30s
        
        private void ProcessWeatherSqualls(float dt)
        {
            _squallTimer += dt;
            
            // Spawn new squall every 60-120s
            if (!SquallActive && _squallTimer > _nextSquallIn)
            {
                // Spawn squall near actual fleet action (not random map position)
                Vector3 avgPos = Vector3.Zero;
                int shipCount = 0;
                var posQuery = _squallPosQuery;
                _world.Query(in posQuery, (ref ShipComponent s, ref Transform st) =>
                {
                    if (!s.IsSinking) { avgPos += st.Position; shipCount++; }
                });
                if (shipCount > 0) avgPos /= shipCount;
                float spread = 8000.0f;
                SquallCenter = avgPos + new Vector3(
                    (Random.Shared.NextSingle() - 0.5f) * spread * 2,
                    0,
                    (Random.Shared.NextSingle() - 0.5f) * spread * 2);
                SquallRadius = 3000.0f + Random.Shared.NextSingle() * 2000.0f; // 3-5km radius
                SquallActive = true;
                _squallTimer = 0;
                BattleLog.Add("🌧️ A rain squall sweeps across the battlefield!", BattleLogType.Status);
            }
            else if (SquallActive && _squallTimer > 20.0f) // Squalls last 20s
            {
                SquallActive = false;
                _squallTimer = 0;
                _nextSquallIn = 40.0f + Random.Shared.NextSingle() * 30.0f; // 40-70s until next
                BattleLog.Add("☀️ The squall has passed.", BattleLogType.Status);
            }
            
            // Squall effects: extinguish fires, spawn rain particles
            if (SquallActive)
            {
                // Rain particles
                if (Random.Shared.NextDouble() < 0.3)
                {
                    Vector3 rainPos = SquallCenter + new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * SquallRadius * 2f,
                        50.0f + Random.Shared.NextSingle() * 30.0f,
                        (Random.Shared.NextSingle() - 0.5f) * SquallRadius * 2f);
                    _world.Create(
                        new Transform(rainPos) { Scale = new Vector3(0.3f, 2.0f, 0.3f) },
                        new MeshRenderer("cube") { Color = new Vector4(0.6f, 0.7f, 0.8f, 0.3f), ShaderId = "unlit" },
                        new Particle(new Vector3(0, -80f, 0), new Vector4(0, 0, 0, 0), 1.0f, 0f),
                        new Lifetime(1.0f)
                    );
                }
                
                // Extinguish fires in squall
                var fireQuery = _squallFireQuery;
                _world.Query(in fireQuery, (ref ShipComponent ship, ref Transform t) =>
                {
                    if (ship.IsOnFire && Vector3.Distance(t.Position, SquallCenter) < SquallRadius)
                    {
                        ship.IsOnFire = false;
                        ship.FireTimer = 0;
                    }
                });
            }
        }

        // ============================================================
        // 💣 DEPTH CHARGES — Destroyers drop charges near subs
        // ============================================================
        // Timer is now per-destroyer via SmokeCooldown field repurposed as DepthChargeCD
        
        private void ProcessDepthCharges(float dt)
        {
            
            var ddQuery = _depthChargeQuery;
            _world.Query(in ddQuery, (Entity dde, ref ShipComponent dd, ref Transform ddt, ref Health ddh) =>
            {
                if (dd.Type != ShipType.Destroyer || dd.IsSinking) return;
                
                // Per-destroyer cooldown using SmokeCooldown as depth charge timer
                dd.SmokeCooldown -= dt;
                if (dd.SmokeCooldown > 0) return;
                dd.SmokeCooldown = 3.0f; // 3 second cooldown per destroyer
                
                // Copy to locals for nested lambda capture
                int ddFleetId = dd.FleetId;
                Vector3 ddPos = ddt.Position;
                
                // Check for nearby enemy subs
                var subQuery = _depthChargeQuery;
                _world.Query(in subQuery, (Entity se, ref ShipComponent sub, ref Transform st, ref Health sh) =>
                {
                    if (sub.Type != ShipType.Submarine || !sub.IsSubmerged) return;
                    if (FleetHelper.IsAllied(ddFleetId, sub.FleetId)) return;
                    
                    float dist = Vector3.Distance(ddPos, st.Position);
                    if (dist < 500.0f) // Within depth charge range
                    {
                        // Drop depth charges!
                        Vector3 chargePos = st.Position + new Vector3(
                            (Random.Shared.NextSingle() - 0.5f) * 50f,
                            -3.0f,
                            (Random.Shared.NextSingle() - 0.5f) * 50f);
                        
                        // Underwater explosion VFX — reduced to 2 (was 8)
                        for (int p = 0; p < 2; p++)
                        {
                            Vector3 expDir = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f),
                                0.5f + Random.Shared.NextSingle(),
                                (Random.Shared.NextSingle() - 0.5f));
                            _world.Create(
                                new Transform(chargePos + expDir * 5f) { Scale = new Vector3(5.0f + Random.Shared.NextSingle() * 5.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(0.9f, 0.95f, 1.0f, 0.6f), ShaderId = "unlit" },
                                new Particle(expDir * 30f, new Vector4(0, 0, 0, -0.3f), 2.0f, -1.0f),
                                new Lifetime(2.0f)
                            );
                        }
                        
                        // Depth charge damage (60-120 to sub)
                        float dcDmg = 60.0f + Random.Shared.NextSingle() * 60.0f;
                        sh.Current -= dcDmg;
                        BattleLog.Add($"💣 {FleetHelper.GetFleetLabel(ddFleetId)} DD depth charge! -{(int)dcDmg} to enemy sub", BattleLogType.Hit);
                    }
                });
            });
        }
        // ============================================================
        // 🔧 SHIP REPAIR CREWS — ships slowly self-repair when not under fire
        // ============================================================
        private void ProcessRepairCrews(float dt)
        {
            _repairAccum += dt;
            if (_repairAccum < 1.0f) return; // Check every 1s
            _repairAccum = 0;
            
            var query = _repairQuery;
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Health h, ref Transform t) =>
            {
                if (ship.IsSinking || ship.IsOnFire) return;
                if (h.Current >= h.Max * 0.5f) return; // Cap at 50% max HP
                if (h.Current <= 0) return;
                
                // Check if recently damaged (skip if damaged in last 5s)
                if (_lastDamageTime.ContainsKey(e.Id) && _time - _lastDamageTime[e.Id] < 5.0f) return;
                
                float repairRate = ship.Type switch
                {
                    ShipType.Battleship => 1.0f,
                    ShipType.Carrier => 0.8f,
                    ShipType.Cruiser => 0.6f,
                    _ => 0.3f
                };
                h.Current = Math.Min(h.Current + repairRate, h.Max * 0.5f);
                
                // Repair spark VFX (occasional)
                if (Random.Shared.NextDouble() < 0.15)
                {
                    Vector3 sparkPos = t.Position + new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * 8f,
                        3f + Random.Shared.NextSingle() * 5f,
                        (Random.Shared.NextSingle() - 0.5f) * 8f);
                    _world.Create(
                        new Transform(sparkPos) { Scale = new Vector3(1.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.9f, 0.3f, 0.8f), ShaderId = "unlit" },
                        new Particle(Vector3.UnitY * 2f, new Vector4(0, 0, 0, -0.8f), 0.5f, -0.5f),
                        new Lifetime(0.5f)
                    );
                }
            });
        }

        // ============================================================
        // 🌙 NIGHT BATTLE — sky darkens after 5 min, accuracy drops
        // ============================================================
        private void ProcessNightBattle(float dt)
        {
            // Transition to night after 5 minutes
            if (_time > 300.0f && !_isNightBattle)
            {
                _isNightBattle = true;
                BattleLog.Add("🌙 Night is falling! Visibility reduced!", BattleLogType.Critical);
            }
            
            if (_isNightBattle)
            {
                _nightTransition = Math.Min(_nightTransition + dt * 0.02f, 1.0f); // 50s transition
                _staticIsNight = _nightTransition > 0.5f;
                NightDarkness = _nightTransition;
                // Night darkness renderer disabled — caused flicker
                // Engine.Rendering.OpenGLRenderer.NightDarkness = _nightTransition;
                
                // Star shell timer
                _starShellTimer += dt;
                if (_starShellTimer > 15.0f) // Every 15s, random ships fire star shells
                {
                    _starShellTimer = 0;
                    var shellQuery = _nightShellQuery;
                    _world.Query(in shellQuery, (ref ShipComponent ship, ref Transform t) =>
                    {
                        if (ship.IsSinking) return;
                        if (Random.Shared.NextDouble() < 0.15) // 15% chance per ship
                        {
                            Vector3 shellPos = t.Position + new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 500f,
                                200f,
                                (Random.Shared.NextSingle() - 0.5f) * 500f);
                            _starShells.Add((shellPos, 10.0f));
                            
                            // Bright flare VFX
                            _world.Create(
                                new Transform(shellPos) { Scale = new Vector3(15.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.95f, 0.8f, 0.9f), ShaderId = "unlit" },
                                new Particle(Vector3.UnitY * -5f, new Vector4(0, 0, 0, -0.08f), 10.0f, -0.3f),
                                new Lifetime(10.0f)
                            );
                        }
                    });
                }
                
                // Update star shell timers
                for (int i = _starShells.Count - 1; i >= 0; i--)
                {
                    var shell = _starShells[i];
                    shell.timer -= dt;
                    if (shell.timer <= 0)
                        _starShells.RemoveAt(i);
                    else
                        _starShells[i] = shell;
                }
            }
        }
        
        /// <summary>Check if a position is illuminated by a star shell</summary>
        public bool IsIlluminated(Vector3 pos)
        {
            if (!_isNightBattle) return true;
            foreach (var shell in _starShells)
            {
                if (Vector3.Distance(pos, shell.pos) < 300.0f) return true;
            }
            return false;
        }

        // ============================================================
        // 💣 MINE FIELDS — pre-placed mines between fleets
        // ============================================================
        private void ProcessMineFields(float dt)
        {
            // Spawn mines after 30s delay (let fleets form up first)
            if (!_minesSpawned && _time > 30.0f)
            {
                _minesSpawned = true;
                // Find fleet centers to place mines between them
                Vector3 redCenter = Vector3.Zero, blueCenter = Vector3.Zero;
                int redCount = 0, blueCount = 0;
                var posQuery = _mineSpawnQuery;
                _world.Query(in posQuery, (ref ShipComponent s, ref Transform t) =>
                {
                    if (s.IsSinking) return;
                    if (FleetHelper.IsRedSide(s.FleetId)) { redCenter += t.Position; redCount++; }
                    else { blueCenter += t.Position; blueCount++; }
                });
                if (redCount > 0) redCenter /= redCount;
                if (blueCount > 0) blueCenter /= blueCount;
                
                Vector3 midPoint = (redCenter + blueCenter) * 0.5f;
                float fieldSpread = 3000.0f;
                
                // Spawn 12-18 mines in a scattered field
                int mineCount = 12 + Random.Shared.Next(7);
                for (int i = 0; i < mineCount; i++)
                {
                    Vector3 minePos = midPoint + new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * fieldSpread * 2,
                        -1.0f,
                        (Random.Shared.NextSingle() - 0.5f) * fieldSpread * 2);
                    _minePositions.Add((minePos, false));
                    
                    // Visual mine entity (small sphere with blinking red)
                    _world.Create(
                        new Transform(minePos) { Scale = new Vector3(3.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(0.3f, 0.3f, 0.3f, 0.8f), ShaderId = "unlit" },
                        new Lifetime(600.0f) // Last entire battle
                    );
                }
                BattleLog.Add($"⚠️ {mineCount} mines deployed between fleets!", BattleLogType.Critical);
            }
            
            // Check ship proximity to mines
            var shipQuery = _mineProxQuery;
            for (int i = 0; i < _minePositions.Count; i++)
            {
                if (_minePositions[i].detonated) continue;
                Vector3 minePos = _minePositions[i].pos;
                
                _world.Query(in shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
                {
                    if (ship.IsSinking) return;
                    float dist = Vector3.Distance(t.Position, minePos);
                    if (dist < 30.0f) // Contact detonation
                    {
                        _minePositions[i] = (minePos, true);
                        float mineDmg = 100.0f + Random.Shared.NextSingle() * 100.0f;
                        h.Current -= mineDmg;
                        if (Random.Shared.NextDouble() < 0.4) // 40% chance of fire
                        {
                            ship.IsOnFire = true;
                            ship.FireTimer = 5.0f;
                        }
                        ship.FireDamageAccum = 0;
                        BattleLog.Add($"💥 {FleetHelper.GetFleetLabel(ship.FleetId)} {ship.Type} hit a MINE! (-{(int)mineDmg})", BattleLogType.Critical);
                        
                        // Explosion VFX — reduced to 3 (was 12)
                        for (int p = 0; p < 3; p++)
                        {
                            Vector3 dir = new Vector3(
                                (Random.Shared.NextSingle() - 0.5f) * 2f,
                                0.5f + Random.Shared.NextSingle(),
                                (Random.Shared.NextSingle() - 0.5f) * 2f);
                            _world.Create(
                                new Transform(minePos + dir * 5f) { Scale = new Vector3(4.0f + Random.Shared.NextSingle() * 6.0f) },
                                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.5f, 0.1f, 0.8f), ShaderId = "unlit" },
                                new Particle(dir * 40f + Vector3.UnitY * 20f, new Vector4(0, -0.1f, -0.05f, -0.4f), 2.0f, -1.5f),
                                new Lifetime(2.0f)
                            );
                        }
                        // Water column
                        _world.Create(
                            new Transform(minePos) { Scale = new Vector3(6.0f, 30.0f, 6.0f) },
                            new MeshRenderer("cube") { Color = new Vector4(0.8f, 0.9f, 1.0f, 0.5f), ShaderId = "unlit" },
                            new Particle(Vector3.UnitY * 30f, new Vector4(0, 0, 0, -0.4f), 2.5f, -3.0f),
                            new Lifetime(2.5f)
                        );
                    }
                });
            }
        }

        // ============================================================
        // 🏰 SHORE BATTERIES — static guns on atolls fire at enemies
        // ============================================================
        private float _shoreBatteryTimer = 0;
        
        private void ProcessShoreBatteries(float dt)
        {
            _shoreBatteryTimer += dt;
            if (_shoreBatteryTimer < 10.0f) return; // Fire every 10 seconds
            _shoreBatteryTimer = 0;
            
            // Atolls (Carriers with Atoll role) act as shore batteries
            var atollQuery = _atollQuery;
            _world.Query(in atollQuery, (Entity ae, ref ShipComponent atoll, ref Transform at) =>
            {
                if (atoll.Role != ShipRole.Atoll) return;
                int atollFleet = atoll.FleetId;
                Vector3 atollPos = at.Position;
                
                // Find nearest enemy within 4000m
                float bestDist = 4000.0f;
                Vector3 bestTarget = Vector3.Zero;
                int bestFleetId = 0;
                string bestType = "";
                
                var enemyQuery = _atollEnemyQuery;
                _world.Query(in enemyQuery, (ref ShipComponent es, ref Transform et, ref Health eh) =>
                {
                    if (FleetHelper.IsAllied(atollFleet, es.FleetId) || es.IsSinking || eh.IsDead) return;
                    float d = Vector3.Distance(atollPos, et.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestTarget = et.Position;
                        bestFleetId = es.FleetId;
                        bestType = es.Type.ToString();
                    }
                });
                
                if (bestDist < 4000.0f)
                {
                    // Fire! Shore battery shell
                    Vector3 dir = Vector3.Normalize(bestTarget - atollPos);
                    float shellSpeed = 150.0f;
                    float scatter = 50.0f; // Less accurate than ship guns
                    Vector3 aimPoint = bestTarget + new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * scatter,
                        0,
                        (Random.Shared.NextSingle() - 0.5f) * scatter);
                    
                    // Spawn shell projectile
                    Vector3 toTarget = aimPoint - atollPos;
                    float horizontalDist = new Vector2(toTarget.X, toTarget.Z).Length();
                    float launchAngle = (MathF.PI - MathF.Asin(Math.Clamp(GRAVITY * horizontalDist / (shellSpeed * shellSpeed), -1f, 1f))) / 2f;
                    if (float.IsNaN(launchAngle)) launchAngle = MathF.PI / 4f;
                    
                    Vector3 horizontalDir = Vector3.Normalize(new Vector3(toTarget.X, 0, toTarget.Z));
                    Vector3 velocity = horizontalDir * MathF.Cos(launchAngle) * shellSpeed
                                     + Vector3.UnitY * MathF.Sin(launchAngle) * shellSpeed;
                    
                    _world.Create(
                        new Transform(atollPos + Vector3.UnitY * 15f) { Scale = new Vector3(6.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.8f, 0.2f, 1.0f), ShaderId = "unlit" },
                        new Projectile(atollFleet, 0, FleetHelper.IsRedSide(atollFleet) ? FactionType.Red : FactionType.Blue, 
                            damage: 150.0f, isBallistic: true, velocity: velocity, targetHeight: 0f),
                        new Lifetime(15.0f)
                    );
                    
                    // Muzzle flash
                    _world.Create(
                        new Transform(atollPos + Vector3.UnitY * 15f) { Scale = new Vector3(10.0f) },
                        new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.9f, 0.4f, 0.9f), ShaderId = "unlit" },
                        new Particle(Vector3.Zero, new Vector4(0, 0, 0, -2.0f), 0.3f, -5.0f),
                        new Lifetime(0.3f)
                    );
                    
                    BattleLog.Add($"🏰 Shore battery fires at {FleetHelper.GetFleetLabel(bestFleetId)} {bestType}!", BattleLogType.Hit);
                }
            });
        }
        
        private const float GRAVITY = 10.0f;

        // ============================================================
        // 🏳️ MORALE-DRIVEN RETREAT & SURRENDER — broken fleets flee or surrender
        // ============================================================
        private Dictionary<int, bool> _fleetRetreating = new();
        private Dictionary<int, bool> _fleetSurrendered = new();
        private bool _reinforcementsSpawned = false;
        private float _reinforcementTimer = 0;
        
        private void ProcessMoraleRetreat(float dt)
        {
            _reinforcementTimer += dt;
            
            // Check each fleet's average morale
            Dictionary<int, (float totalMorale, int count, float totalHP, float maxHP)> fleetStats = new();
            var moraleQuery = _moraleRetQuery;
            _world.Query(in moraleQuery, (ref ShipComponent ship, ref Health h) =>
            {
                if (ship.IsSinking || h.IsDead) return;
                int fid = FleetHelper.IsRedSide(ship.FleetId) ? 1 : 3;
                if (!fleetStats.ContainsKey(fid)) fleetStats[fid] = (0, 0, 0, 0);
                var fs = fleetStats[fid];
                fleetStats[fid] = (fs.totalMorale + ship.Morale, fs.count + 1, fs.totalHP + h.Current, fs.maxHP + h.Max);
            });
            
            foreach (var kvp in fleetStats)
            {
                float avgMorale = kvp.Value.totalMorale / Math.Max(1, kvp.Value.count);
                float hpPercent = kvp.Value.totalHP / Math.Max(1, kvp.Value.maxHP);
                bool wasRetreating = _fleetRetreating.ContainsKey(kvp.Key) && _fleetRetreating[kvp.Key];
                bool wasSurrendered = _fleetSurrendered.ContainsKey(kvp.Key) && _fleetSurrendered[kvp.Key];
                
                // === SURRENDER — morale < 5% AND less than 30% HP ===
                if (avgMorale < 5.0f && hpPercent < 0.30f && !wasSurrendered && _time > 180.0f)
                {
                    _fleetSurrendered[kvp.Key] = true;
                    string label = FleetHelper.GetFleetLabel(kvp.Key);
                    BattleLog.Add($"🏳️ {label} fleet has SURRENDERED! Cease fire!", BattleLogType.Critical);
                    
                    // All ships stop fighting — set to surrender state
                    var surrenderQuery = _surrenderQuery;
                    _world.Query(in surrenderQuery, (ref ShipComponent ship, ref AIBehavior ai, ref Transform t) =>
                    {
                        if (ship.IsSinking) return;
                        if ((FleetHelper.IsRedSide(ship.FleetId) ? 1 : 3) != kvp.Key) return;
                        
                        ship.CurrentOrder = FleetOrder.Retreat;
                        ship.CurrentMomentum = 0; // Dead stop
                        ship.Morale = 0;
                        
                        // White flag VFX — tall white rectangle above ship
                        _world.Create(
                            new Transform(t.Position + Vector3.UnitY * 20f) { Scale = new Vector3(2f, 8f, 0.3f) },
                            new MeshRenderer("cube") { Color = new Vector4(1f, 1f, 1f, 0.9f), ShaderId = "unlit" },
                            new Lifetime(30.0f)
                        );
                    });
                }
                // === RETREAT — morale < 15% ===
                else if (avgMorale < 15.0f && !wasRetreating && !wasSurrendered && _time > 120.0f)
                {
                    _fleetRetreating[kvp.Key] = true;
                    string label = FleetHelper.GetFleetLabel(kvp.Key);
                    BattleLog.Add($"🏳️ {label} fleet morale broken! RETREATING!", BattleLogType.Critical);
                    
                    // Set all surviving ships to retreat
                    var retreatQuery = _retreatQuery;
                    _world.Query(in retreatQuery, (ref ShipComponent ship, ref AIBehavior ai) =>
                    {
                        if (ship.IsSinking) return;
                        if ((FleetHelper.IsRedSide(ship.FleetId) ? 1 : 3) != kvp.Key) return;
                        
                        // Retreat toward own map edge
                        float retreatZ = FleetHelper.IsRedSide(ship.FleetId) ? 5000.0f : 195000.0f;
                        ai.FormationTarget = new Vector3(ai.FormationTarget.X, 0, retreatZ);
                        ai.HasFormationTarget = true;
                        ship.CurrentOrder = FleetOrder.Retreat;
                    });
                }
            }
            
            // === REINFORCEMENTS — delayed fleet arrives for losing side ===
            if (!_reinforcementsSpawned && _reinforcementTimer > 420.0f) // After 7 minutes
            {
                // Find which side is losing
                int losingFleet = -1;
                float worstHP = float.MaxValue;
                foreach (var kvp in fleetStats)
                {
                    float hpPct = kvp.Value.totalHP / Math.Max(1, kvp.Value.maxHP);
                    if (hpPct < worstHP && hpPct < 0.6f) // Only reinforce if below 60%
                    {
                        worstHP = hpPct;
                        losingFleet = kvp.Key;
                    }
                }
                
                if (losingFleet > 0 && !(_fleetSurrendered.ContainsKey(losingFleet) && _fleetSurrendered[losingFleet]))
                {
                    _reinforcementsSpawned = true;
                    string label = FleetHelper.GetFleetLabel(losingFleet);
                    BattleLog.Add($"⚓ REINFORCEMENTS arriving for {label} fleet! 2 destroyers and 1 cruiser inbound!", BattleLogType.Critical);
                    
                    // Spawn reinforcement ships at map edge
                    float edgeZ = FleetHelper.IsRedSide(losingFleet) ? 10000f : 190000f;
                    float centerX = 100000f;
                    
                    // Spawn 1 cruiser + 2 destroyers as reinforcements
                    SpawnReinforcementShip(centerX, edgeZ, losingFleet, ShipType.Cruiser, "Reinforcement CA");
                    SpawnReinforcementShip(centerX - 800f, edgeZ + 500f, losingFleet, ShipType.Destroyer, "Reinforcement DD-1");
                    SpawnReinforcementShip(centerX + 800f, edgeZ + 500f, losingFleet, ShipType.Destroyer, "Reinforcement DD-2");
                    
                    // Morale boost for surviving fleet
                    var boostQuery = _boostQuery;
                    _world.Query(in boostQuery, (ref ShipComponent ship) =>
                    {
                        if ((FleetHelper.IsRedSide(ship.FleetId) ? 1 : 3) == losingFleet && !ship.IsSinking)
                        {
                            ship.Morale = Math.Min(100f, ship.Morale + 25f);
                        }
                    });
                }
            }
        }
        
        private void SpawnReinforcementShip(float x, float z, int fleetId, ShipType type, string name)
        {
            float hp = type switch
            {
                ShipType.Cruiser => 800f,
                ShipType.Destroyer => 350f,
                _ => 500f
            };
            float speed = type switch
            {
                ShipType.Cruiser => 16f,
                ShipType.Destroyer => 22f,
                _ => 12f
            };
            
            float yaw = FleetHelper.IsRedSide(fleetId) ? 0 : MathF.PI;
            var pos = new Vector3(x, 0, z);
            
            _world.Create(
                new Transform(pos) { Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0), Scale = new Vector3(1) },
                new ShipComponent
                {
                    Type = type,
                    FleetId = fleetId,
                    Role = ShipRole.Escort,
                    MaxSpeed = speed,
                    CurrentMomentum = speed * 0.5f,
                    TurnRadius = 0.03f,
                    Morale = 90f,
                    CurrentOrder = FleetOrder.Advance
                },
                new Health(hp),
                new RigidBody(),
                new AIBehavior { HasFormationTarget = false, IsInFormation = false },
                new MeshRenderer("ship_mesh") { Color = FleetHelper.IsRedSide(fleetId) ? new Vector4(0.8f, 0.2f, 0.2f, 1f) : new Vector4(0.2f, 0.3f, 0.8f, 1f) }
            );
        }
    }

    /// <summary>
    /// Math helper for lerp.
    /// </summary>
    internal static class MathHelper
    {
        public static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);
    }
}
