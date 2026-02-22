using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// FleetCommandSystem - Central "Admiral" logic for naval fleets.
    /// Manages LINE-OF-BATTLE formations with proper spacing and engagement distance.
    /// </summary>
    public class FleetCommandSystem : ISystem
    {
        private World _world;
        private QueryDescription _shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, AIBehavior, Health>();
        private QueryDescription _aircraftQuery = new QueryDescription().WithAll<AircraftComponent, Transform>();
        private float _totalTime = 0;
        private int _frameCount = 0;

        // === FORMATION CONSTANTS ===
        private const float ENGAGEMENT_DISTANCE = 1500.0f;  // Default: within cruiser gun range (1800u)
        private const float LINE_SPACING = 3500.0f;  // Lateral spacing between ships in same group (was 2000)
        private const float MIN_SEPARATION = 800.0f; // Minimum separation between any two ships
        
        // === SCOUTING CONSTANTS ===
        private const float SCOUT_DETECTION_RANGE = 20000.0f;  // 20km — scouts must get this close to detect
        private const float SCOUT_FAN_DISTANCE = 40000.0f;     // How far ahead scouts fan out
        
        // === FLEET INTELLIGENCE STATE (public for Admiral AI access) ===
        public static Dictionary<int, bool> EnemyDetected = new();      // Has this fleet found the enemy?
        private Dictionary<int, Vector3> _lastKnownEnemyPos = new(); // Last known enemy position

        // === 🧠 ADMIRAL PERSONALITY SYSTEM ===
        public enum AdmiralPersonality { Aggressive, Cautious, Flanker, Turtle }
        
        public static Dictionary<int, AdmiralPersonality> AdmiralType = new();
        public static Dictionary<int, string> AdmiralName = new();
        
        private static readonly string[] _admiralNames = {
            "Yamamoto", "Nimitz", "Nelson", "Cunningham", "Halsey",
            "Spruance", "Erwin", "Fletcher", "Nagumo", "Somerville",
            "Togo", "Jellicoe", "Beatty", "Scheer", "Hipper"
        };

        public FleetCommandSystem(World world)
        {
            _world = world;
            
            // Assign random admiral personalities
            var rnd = new Random();
            foreach (int fleetId in new[] { 1, 3 })
            {
                var personality = (AdmiralPersonality)rnd.Next(4);
                AdmiralType[fleetId] = personality;
                AdmiralName[fleetId] = _admiralNames[rnd.Next(_admiralNames.Length)];
                Console.WriteLine($"[ADMIRAL] Fleet {fleetId}: Admiral {AdmiralName[fleetId]} ({personality})");
            }
        }

        public void Update(float dt)
        {
            _totalTime += dt;

            // 1. EVALUATE FLEET TARGETS (Focus Fire)
            UpdateFleetFormation(1, dt); // Red ships
            UpdateFleetFormation(3, dt); // Blue ships
            
            // 2. SIGNAL FLAGS 🚩
            ProcessSignalFlags(dt);
            
            // 3. CARRIER STRIKE WAVES ✈️
            ProcessCarrierStrikeWaves(dt);
        }

        private void UpdateFleetFormation(int fleetId, float dt)
        {
            // --- 1. GATHER FLEET INFO ---
            List<(Entity e, ShipType type, Vector3 pos)> ships = new();
            Vector3 fleetCenter = Vector3.Zero;
            Entity flagshipEntity = Entity.Null;
            Vector3 flagshipPos = Vector3.Zero;

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId == fleetId && !h.IsDead)
                {
                    ships.Add((e, ship.Type, t.Position));
                    fleetCenter += t.Position;
                    if (ship.Role == ShipRole.Flagship)
                    {
                        flagshipEntity = e;
                        flagshipPos = t.Position;
                    }
                }
            });

            if (ships.Count == 0) return;
            fleetCenter /= ships.Count;

            // --- 1B. ASSIGN CHAIN OF COMMAND ---
            AssignChainOfCommand(fleetId, flagshipEntity);

            // --- 2. FIND ENEMY FLEET CENTER ---
            int enemyFleetId = FleetHelper.GetEnemyShipFleetId(fleetId);
            Vector3 enemyCenter = Vector3.Zero;
            int enemyCount = 0;
            List<Entity> enemyEntities = new();
            float closestDist = float.MaxValue;
            Entity fallbackTarget = Entity.Null;

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId == enemyFleetId && !h.IsDead)
                {
                    enemyCenter += t.Position;
                    enemyCount++;
                    enemyEntities.Add(e);

                    float dist = Vector3.Distance(fleetCenter, t.Position);
                    if (ship.Role == ShipRole.Flagship) dist *= 0.5f; 
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        fallbackTarget = e;
                    }
                }
            });

            if (enemyCount == 0) return;
            enemyCenter /= enemyCount;

            // --- 2B. SCOUTING & DETECTION CHECK 🔭 ---
            // EnemyDetected gates AIRCRAFT only (not ship formations).
            // Ships always maintain admiral-controlled formations.
            if (!EnemyDetected.ContainsKey(fleetId))
                EnemyDetected[fleetId] = false;

            if (!EnemyDetected[fleetId])
            {
                // Only Catalina scouts trigger detection — for aircraft deployment
                float closestScoutDist = float.MaxValue;
                int aircraftFleetId = (fleetId == 1) ? 2 : 4;
                _world.Query(in _aircraftQuery, (ref AircraftComponent ac, ref Transform t) =>
                {
                    if (ac.FleetId == aircraftFleetId && ac.IsScout)
                    {
                        float dist = Vector3.Distance(t.Position, enemyCenter);
                        if (dist < closestScoutDist) closestScoutDist = dist;
                    }
                });

                if (closestScoutDist < SCOUT_DETECTION_RANGE)
                {
                    EnemyDetected[fleetId] = true;
                    _lastKnownEnemyPos[fleetId] = enemyCenter;
                    Console.WriteLine($"");
                    Console.WriteLine($"  ⚡⚡⚡ FLEET {fleetId} SCOUTS DETECTED ENEMY! Distance: {closestScoutDist:F0}u — AIRCRAFT UNLOCKED! ⚡⚡⚡");
                    Console.WriteLine($"  📍 Enemy fleet located at {enemyCenter}");
                    Console.WriteLine($"");
                    BattleLog.Add($"🔭 {FleetHelper.GetFleetLabel(fleetId)} scouts report enemy fleet located! Aircraft cleared for launch!", BattleLogType.Info);
                }
                else if (_frameCount % 600 == 0)
                {
                    Console.WriteLine($"[FLEET {fleetId}] 🔭 Scouts searching... dist: {closestScoutDist:F0}u (need <{SCOUT_DETECTION_RANGE:F0}u for aircraft)");
                }
            }
            else
            {
                _lastKnownEnemyPos[fleetId] = enemyCenter;
            }

            // NOTE: Ship formations ALWAYS proceed below — admiral controls fleet at all times.

            // --- 3. COMPUTE FORMATION ANCHOR (FLAGSHIP-CENTRIC) ⚓ ---
            // Before detection: BLIND ADVANCE toward map center in formation.
            // After detection: Orient toward known enemy position.
            
            Vector3 advanceTarget;
            if (EnemyDetected.ContainsKey(fleetId) && EnemyDetected[fleetId])
            {
                // DETECTED — engage toward enemy!
                advanceTarget = enemyCenter;
            }
            else
            {
                // NOT DETECTED — advance blindly toward map center
                float mapCenter = 100000.0f;
                Vector3 advanceDir = new Vector3(0, 0, fleetId == 1 ? 1 : -1); // Red goes +Z, Blue goes -Z
                advanceTarget = flagshipPos + advanceDir * 5000.0f; // 5km ahead of current position
                advanceTarget.X = mapCenter; // Stay centered
            }
            
            Vector3 toEnemy = advanceTarget - flagshipPos;
            toEnemy.Y = 0;
            float distToEnemy = toEnemy.Length();
            
            if (distToEnemy < 1.0f) toEnemy = Vector3.UnitZ;
            Vector3 enemyDir = Vector3.Normalize(toEnemy);
            Vector3 broadsideDir = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, enemyDir));

            // Flagship target: move to engagement distance from target point
            // 🧠 ADMIRAL PERSONALITY modifies engagement!
            float engDist = ENGAGEMENT_DISTANCE;
            float spacingMod = 1.0f;
            if (AdmiralType.TryGetValue(fleetId, out var personality))
            {
                switch (personality)
                {
                    case AdmiralPersonality.Aggressive:
                        engDist = 800.0f;   // CLOSE range brawl! All guns blazing 🔥
                        spacingMod = 0.8f;  // Tight formation
                        break;
                    case AdmiralPersonality.Cautious:
                        engDist = 2000.0f;  // Comfortable range — cruisers can still fire (1800u range)
                        spacingMod = 1.3f;  // Spread out
                        break;
                    case AdmiralPersonality.Flanker:
                        engDist = 1200.0f;  // Medium range — all ships in weapon range
                        spacingMod = 1.5f;  // Wide for flanking
                        break;
                    case AdmiralPersonality.Turtle:
                        engDist = 2500.0f;  // Defensive — but BB/CA can still fire
                        spacingMod = 0.6f;  // Very tight defensive cluster
                        break;
                }
            }
            Vector3 engagementPoint = advanceTarget - (enemyDir * engDist);
            
            // Flanker offset applied after creation
            if (AdmiralType.TryGetValue(fleetId, out var pCheck) && pCheck == AdmiralPersonality.Flanker)
            {
                engagementPoint += broadsideDir * 3000.0f * (fleetId == 1 ? 1 : -1);
            }

            if (fleetId == 1 && _frameCount % 300 == 0)
            {
                Console.WriteLine($"[FLEET {fleetId}] Flagship: {flagshipPos} | EnemyCenter: {enemyCenter} | Dist: {distToEnemy:F0}");
            }

            // --- 4. ASSIGN FORMATION SLOTS (FLAGSHIP-ANCHORED) ---
            var battleships = ships.Where(s => s.type == ShipType.Battleship)
                .OrderBy(s => s.e.Id).ToList();
            var carriers = ships.Where(s => s.type == ShipType.Carrier)
                .OrderBy(s => s.e.Id).ToList();
            var cruisers = ships.Where(s => s.type == ShipType.Cruiser)
                .OrderBy(s => s.e.Id).ToList();
            var screeningShips = ships.Where(s => s.type == ShipType.Destroyer)
                .OrderBy(s => s.e.Id).ToList();
            var torpedoBoats = ships.Where(s => s.type == ShipType.TorpedoBoat)
                .OrderBy(s => s.e.Id).ToList();
            var submarines = ships.Where(s => s.type == ShipType.Submarine)
                .OrderBy(s => s.e.Id).ToList();

            if (_frameCount % 600 == 0)
            {
                Console.WriteLine($"[FLEET {fleetId}] Formation: BB={battleships.Count} CV={carriers.Count} CA={cruisers.Count} DD={screeningShips.Count} TB={torpedoBoats.Count} SS={submarines.Count}");
            }

            // --- 4A. BATTLESHIPS: Front Broadside Line ---
            // Flagship heads to engagement point. Other BBs form a line with the flagship.
            for (int i = 0; i < battleships.Count; i++)
            {
                float lineOffset = (i - (battleships.Count / 2.0f)) * LINE_SPACING * spacingMod;
                // Flagship BB goes to engagement point, others line up beside it
                Vector3 formationPos = engagementPoint + (broadsideDir * lineOffset);
                AssignTargetAndFormation(battleships[i], formationPos, enemyFleetId, fleetId, fallbackTarget, dt);
            }

            // --- 4B. CARRIERS: Protected Rear (800u behind FLAGSHIP) ---
            for (int i = 0; i < carriers.Count; i++)
            {
                float lineOffset = (i - (carriers.Count / 2.0f)) * LINE_SPACING * 1.5f * spacingMod;
                Vector3 formationPos = flagshipPos - (enemyDir * 800.0f) + (broadsideDir * lineOffset);
                AssignTargetAndFormation(carriers[i], formationPos, enemyFleetId, fleetId, fallbackTarget, dt);
            }

            // --- 4C. CRUISERS: Forward Battle Line (500u AHEAD of battleships — long-range fire support!) ---
            for (int i = 0; i < cruisers.Count; i++)
            {
                float arcOffset = (i - (cruisers.Count / 2.0f)) * LINE_SPACING * 1.5f * spacingMod;
                // Cruisers fight AHEAD of battleships — their 2700u range guns reach first
                Vector3 formationPos = engagementPoint + (enemyDir * 500.0f) + (broadsideDir * arcOffset);
                AssignTargetAndFormation(cruisers[i], formationPos, enemyFleetId, fleetId, fallbackTarget, dt);
            }

            // --- 4D. DESTROYERS: Forward ASW Screen (1200u AHEAD of engagement point) ---
            Vector3 screenCenter = engagementPoint + (enemyDir * 1200.0f);
            for (int i = 0; i < screeningShips.Count; i++)
            {
                float screenOffset = (i - (screeningShips.Count / 2.0f)) * LINE_SPACING * 2.0f;
                Vector3 screenPos = screenCenter + (broadsideDir * screenOffset);

                // Check if this destroyer has a submarine target - break formation to hunt
                var ddData = screeningShips[i];
                bool isHuntingSub = false;

                _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                {
                    if (e.Id == ddData.e.Id && ship.TargetShipEntity != Entity.Null)
                    {
                        try
                        {
                            ref var tgtShip = ref _world.Get<ShipComponent>(ship.TargetShipEntity);
                            if (tgtShip.Type == ShipType.Submarine)
                            {
                                ref var tgtPos = ref _world.Get<Transform>(ship.TargetShipEntity);
                                ai.FormationTarget = tgtPos.Position;
                                ai.HasFormationTarget = true;
                                ai.IsInFormation = false; // Hunting mode
                                isHuntingSub = true;
                            }
                        }
                        catch { }
                    }
                });

                if (!isHuntingSub)
                {
                    AssignTargetAndFormation(ddData, screenPos, enemyFleetId, fleetId, fallbackTarget, dt);
                }
            }

            // --- 4E. TORPEDO BOATS: Flanking Wings (600u ahead, 1000u out from FLAGSHIP) ---
            for (int i = 0; i < torpedoBoats.Count; i++)
            {
                float side = (i % 2 == 0) ? 1.0f : -1.0f;
                int wingSlot = i / 2;
                float wingSpread = wingSlot * LINE_SPACING;
                
                Vector3 flankPos = flagshipPos
                    + (enemyDir * 600.0f)
                    + (broadsideDir * side * (1000.0f + wingSpread));

                AssignTargetAndFormation(torpedoBoats[i], flankPos, enemyFleetId, fleetId, fallbackTarget, dt);
            }

            // --- 4D. SUBMARINES: Independent hunters (no formation, just targeting) ---
            for (int i = 0; i < submarines.Count; i++)
            {
                // Subs don't hold formation - just assign them a target
                AssignTargetAndFormation(submarines[i], submarines[i].pos, enemyFleetId, fleetId, fallbackTarget, dt);
            }

            // --- 5. FLEET CO-OP BEHAVIORS (condition-driven) ---
            ApplyFleetCoopBehaviors(fleetId, ships, enemyCenter, flagshipPos, enemyDir, broadsideDir, dt);

            // --- 6. SQUADRON LEADER RELAY (chain of command) ---
            SquadronLeaderRelay(fleetId, enemyCenter, flagshipPos, dt);

            // --- 7. APPLY SEPARATION (prevent bumping) ---
            ApplySeparation(fleetId, dt);
            _frameCount++;
        }

        private void AssignTargetAndFormation(
            (Entity e, ShipType type, Vector3 pos) shipData,
            Vector3 formationPos, int enemyFleetId, int fleetId, Entity fallbackTarget, float dt)
        {
            // Gather enemy targets
            var enemyTargets = new List<(Entity e, Vector3 pos, ShipType type)>();
            var enemyQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in enemyQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
            {
                if (ship.FleetId == enemyFleetId && !h.IsDead)
                {
                    if (ship.IsSubmerged && shipData.type != ShipType.Destroyer) return;
                    enemyTargets.Add((e, t.Position, ship.Type));
                }
            });

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (e.Id == shipData.e.Id)
                {
                    ai.FormationTarget = formationPos;
                    ai.HasFormationTarget = true;
                    ai.IsInFormation = true;

                    // SMART TARGETING: Pick the CLOSEST enemy
                    Entity bestTarget = Entity.Null;
                    float bestDistSq = float.MaxValue;
                    Vector3 myPos = t.Position;

                    foreach (var (tgtEnt, tgtPos, tgtType) in enemyTargets)
                    {
                        float d2 = Vector3.DistanceSquared(myPos, tgtPos);
                        
                        // Destroyers prioritize submarines (10x closer weight)
                        if (ship.Type == ShipType.Destroyer && tgtType == ShipType.Submarine)
                            d2 *= 0.01f;

                        if (d2 < bestDistSq)
                        {
                            bestDistSq = d2;
                            bestTarget = tgtEnt;
                        }
                    }

                    ship.TargetShipEntity = (bestTarget != Entity.Null) ? bestTarget : fallbackTarget;

                    if (ship.Role == ShipRole.Flagship && _frameCount % 300 == 0)
                    {
                        float distToTarget = MathF.Sqrt(bestDistSq);
                        Console.WriteLine($"[FLAGSHIP {fleetId}] TargetDist: {distToTarget:F0}");
                    }
                }
            });
        }

        private void ApplySeparation(int fleetId, float dt)
        {
            // Collect all ship positions for this fleet
            List<(Entity e, Vector3 pos)> fleetShips = new();
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId == fleetId && !h.IsDead)
                {
                    fleetShips.Add((e, t.Position));
                }
            });

            // For each ship, check if too close to others and nudge formation target
            foreach (var (shipEnt, shipPos) in fleetShips)
            {
                Vector3 separationForce = Vector3.Zero;

                foreach (var (otherEnt, otherPos) in fleetShips)
                {
                    if (shipEnt.Id == otherEnt.Id) continue;

                    Vector3 diff = shipPos - otherPos;
                    diff.Y = 0;
                    float dist = diff.Length();

                    if (dist < MIN_SEPARATION && dist > 0.1f)
                    {
                        // Push away from nearby ship
                        float strength = (MIN_SEPARATION - dist) / MIN_SEPARATION;
                        separationForce += Vector3.Normalize(diff) * strength * 2500.0f;
                    }
                }

                // Apply separation as offset to formation target
                if (separationForce.LengthSquared() > 0.1f)
                {
                    _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                    {
                        if (e.Id == shipEnt.Id)
                        {
                            ai.FormationTarget += separationForce * dt;
                        }
                    });
                }
            }
        }

        // ═══════════════════════════════════════════════════════════
        //   🤝 FLEET CO-OP BEHAVIORS — Condition-driven cooperation
        // ═══════════════════════════════════════════════════════════

        private void ApplyFleetCoopBehaviors(int fleetId, List<(Entity e, ShipType type, Vector3 pos)> ships,
            Vector3 enemyCenter, Vector3 flagshipPos, Vector3 enemyDir, Vector3 broadsideDir, float dt)
        {
            // Only evaluate every ~2 seconds for performance
            if (_frameCount % 120 != 0) return;

            // --- Gather fleet health status ---
            int totalShips = 0, woundedShips = 0;
            Entity woundedCarrier = Entity.Null;
            Vector3 woundedCarrierPos = Vector3.Zero;
            Entity weakestEnemy = Entity.Null;
            float weakestEnemyPct = 1.0f;
            Vector3 weakestEnemyPos = Vector3.Zero;
            Entity weakestEnemyCapital = Entity.Null;
            float weakestCapitalPct = 1.0f;

            // Scan own fleet
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead) return;
                totalShips++;
                float pct = h.Current / h.Max;
                if (pct < 0.5f) woundedShips++;

                // 🛡️ CARRIER ESCORT: Detect wounded carrier
                if (ship.Type == ShipType.Carrier && pct < 0.7f)
                {
                    woundedCarrier = e;
                    woundedCarrierPos = t.Position;
                }

                // 🔄 WOUNDED RETREAT: Ships below 25% retreat
                if (pct < 0.25f && ship.Type != ShipType.Submarine)
                {
                    ship.CurrentOrder = FleetOrder.Retreat;
                }
            });

            // Scan enemy fleet
            int enemyFleetId = FleetHelper.GetEnemyShipFleetId(fleetId);
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != enemyFleetId || h.IsDead) return;
                float pct = h.Current / h.Max;

                if (pct < weakestEnemyPct)
                {
                    weakestEnemyPct = pct;
                    weakestEnemy = e;
                    weakestEnemyPos = t.Position;
                }

                if ((ship.Type == ShipType.Battleship || ship.Type == ShipType.Carrier) && pct < weakestCapitalPct)
                {
                    weakestCapitalPct = pct;
                    weakestEnemyCapital = e;
                }
            });

            // ═══ 1. 🛡️ CARRIER ESCORT RALLY ═══
            if (woundedCarrier != Entity.Null)
            {
                int escortsAssigned = 0;
                _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                {
                    if (ship.FleetId != fleetId || h.IsDead) return;
                    if (escortsAssigned >= 4) return; // Max 4 escorts rally

                    if (ship.Type == ShipType.Cruiser || ship.Type == ShipType.Destroyer)
                    {
                        float dist = Vector3.Distance(t.Position, woundedCarrierPos);
                        if (dist < 5000f) // Only nearby ships
                        {
                            ship.CurrentOrder = FleetOrder.EscortCarrier;
                            ship.ProtectTarget = woundedCarrier;

                            // Form ring around carrier
                            float angle = escortsAssigned * MathF.PI * 0.5f;
                            Vector3 ringPos = woundedCarrierPos + new Vector3(
                                MathF.Cos(angle) * 800f, 0, MathF.Sin(angle) * 800f);
                            ai.FormationTarget = ringPos;
                            ai.HasFormationTarget = true;
                            ai.IsInFormation = false; // Break main formation
                            escortsAssigned++;
                        }
                    }
                });

                if (escortsAssigned > 0 && _frameCount % 600 == 0)
                {
                    BattleLog.Add($"🛡️ Fleet {FleetHelper.GetFleetLabel(fleetId)}: {escortsAssigned} escorts rallying to protect carrier!", BattleLogType.Info);
                }
            }

            // ═══ 2. 🎯 FOCUS FIRE on badly damaged enemy ═══
            if (weakestEnemy != Entity.Null && weakestEnemyPct < 0.4f)
            {
                _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                {
                    if (ship.FleetId != fleetId || h.IsDead) return;
                    float dist = Vector3.Distance(t.Position, weakestEnemyPos);
                    if (dist < 3500f) // Only ships in weapon range
                    {
                        ship.TargetShipEntity = weakestEnemy;
                    }
                });

                if (_frameCount % 600 == 0)
                {
                    BattleLog.Add($"🎯 Fleet {FleetHelper.GetFleetLabel(fleetId)}: FOCUS FIRE! Enemy at {weakestEnemyPct*100:F0}% HP!", BattleLogType.Info);
                }
            }

            // ═══ 3. 🔄 WOUNDED SHIP RETREAT ═══
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead) return;
                if (ship.CurrentOrder == FleetOrder.Retreat)
                {
                    // Fall back 2000u behind flagship (away from enemy)
                    Vector3 retreatPos = flagshipPos - enemyDir * 2000f;
                    ai.FormationTarget = retreatPos;
                    ai.HasFormationTarget = true;
                    ai.IsInFormation = false;
                }
            });

            // ═══ 4. 💨 DESTROYER SMOKE SCREEN ═══
            // When flagship is wounded, nearest DD pops smoke
            bool flagshipWounded = false;
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId == fleetId && ship.Role == ShipRole.Flagship && !h.IsDead)
                {
                    if (h.Current / h.Max < 0.5f) flagshipWounded = true;
                }
            });

            if (flagshipWounded)
            {
                bool smokeDeployed = false;
                _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                {
                    if (smokeDeployed) return;
                    if (ship.FleetId != fleetId || h.IsDead) return;
                    if (ship.Type == ShipType.Destroyer && !ship.IsDeployingSmoke && ship.SmokeCooldown <= 0)
                    {
                        float dist = Vector3.Distance(t.Position, flagshipPos);
                        if (dist < 2000f)
                        {
                            ship.IsDeployingSmoke = true;
                            ship.SmokeDuration = 8.0f;
                            ship.SmokeCooldown = 30.0f;
                            smokeDeployed = true;

                            // Move DD between flagship and enemy
                            Vector3 screenPos = flagshipPos + enemyDir * 300f;
                            ai.FormationTarget = screenPos;
                            ai.HasFormationTarget = true;
                            ai.IsInFormation = false;
                        }
                    }
                });

                if (smokeDeployed && _frameCount % 600 == 0)
                {
                    BattleLog.Add($"💨 Fleet {FleetHelper.GetFleetLabel(fleetId)}: Destroyer deploying smoke screen to protect flagship!", BattleLogType.Info);
                }
            }

            // ═══ 5. 🚤 TORPEDO BOAT WOLF PACK ═══
            // When a capital ship is in range, TBs coordinate pincer attack
            if (weakestEnemyCapital != Entity.Null && weakestCapitalPct < 0.6f)
            {
                int tbIndex = 0;
                _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                {
                    if (ship.FleetId != fleetId || h.IsDead) return;
                    if (ship.Type != ShipType.TorpedoBoat) return;

                    // Pincer: even-index TBs go left, odd go right
                    float side = (tbIndex % 2 == 0) ? 1.0f : -1.0f;
                    Vector3 pincerPos = weakestEnemyPos + broadsideDir * side * 800f - enemyDir * 200f;
                    ship.TargetShipEntity = weakestEnemyCapital;
                    ai.FormationTarget = pincerPos;
                    ai.HasFormationTarget = true;
                    ai.IsInFormation = false;
                    tbIndex++;
                });

                if (tbIndex > 0 && _frameCount % 600 == 0)
                {
                    BattleLog.Add($"🚤 Fleet {FleetHelper.GetFleetLabel(fleetId)}: {tbIndex} torpedo boats executing wolf pack attack!", BattleLogType.Info);
                }
            }

            // ═══ 6. ✈️ BOMBER STRIKE COORDINATION ═══
            if (weakestEnemyCapital != Entity.Null && weakestCapitalPct < 0.5f)
            {
                int strikesRedirected = 0;
                var acQuery = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();
                _world.Query(in acQuery, (Entity e, ref AircraftComponent ac, ref Transform t, ref Health h) =>
                {
                    if (!FleetHelper.IsAllied(ac.FleetId, fleetId)) return;
                    if (h.IsDead || ac.IsFighter) return; // Only bombers
                    if (ac.State == AircraftState.Flying || ac.State == AircraftState.Launching)
                    {
                        ac.TargetEntity = weakestEnemyCapital;
                        strikesRedirected++;
                    }
                });

                if (strikesRedirected > 0 && _frameCount % 600 == 0)
                {
                    BattleLog.Add($"✈️ Fleet {FleetHelper.GetFleetLabel(fleetId)}: {strikesRedirected} bombers redirected to strike wounded capital ship!", BattleLogType.Info);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════
        //   ⛓️ CHAIN OF COMMAND — Admiral → Squadron Leader → Captain
        // ═══════════════════════════════════════════════════════════

        private void AssignChainOfCommand(int fleetId, Entity flagshipEntity)
        {
            HashSet<int> leaderAssigned = new();

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead) return;

                ship.SquadronId = ship.Type switch
                {
                    ShipType.Battleship => 1,
                    ShipType.Destroyer => 2,
                    ShipType.TorpedoBoat => 3,
                    ShipType.Submarine => 4,
                    ShipType.Carrier => 5,
                    ShipType.Cruiser => 6,
                    _ => 0
                };

                if (e.Id == flagshipEntity.Id)
                {
                    ship.Rank = CommandRank.Admiral;
                }
                else if (!leaderAssigned.Contains(ship.SquadronId))
                {
                    ship.Rank = CommandRank.SquadronLeader;
                    leaderAssigned.Add(ship.SquadronId);
                }
                else
                {
                    ship.Rank = CommandRank.Captain;
                }
            });
        }

        private void SquadronLeaderRelay(int fleetId, Vector3 enemyCenter, Vector3 flagshipPos, float dt)
        {
            if (_frameCount % 180 != 0) return;

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead) return;
                if (ship.Rank != CommandRank.SquadronLeader) return;

                FleetOrder admiralOrder = ship.CurrentOrder;
                FleetOrder squadronOrder = admiralOrder;
                string overrideReason = null;

                float distToEnemy = Vector3.Distance(t.Position, enemyCenter);
                float myHP = h.Current / h.Max;

                if (ship.Type == ShipType.Destroyer)
                {
                    if (admiralOrder == FleetOrder.Advance && distToEnemy < 2000f)
                    {
                        squadronOrder = FleetOrder.Flank;
                        overrideReason = "DD Leader: Too close — flanking!";
                    }
                    else if (myHP < 0.3f)
                    {
                        squadronOrder = FleetOrder.Retreat;
                        overrideReason = "DD Leader: Squadron damaged — falling back!";
                    }
                }
                else if (ship.Type == ShipType.TorpedoBoat)
                {
                    if (distToEnemy < 3000f && admiralOrder != FleetOrder.Retreat)
                    {
                        squadronOrder = FleetOrder.Advance;
                        overrideReason = "TB Leader: Torpedo range — attack!";
                    }
                }
                else if (ship.Type == ShipType.Carrier)
                {
                    if (distToEnemy < 4000f)
                    {
                        squadronOrder = FleetOrder.Retreat;
                        overrideReason = "CV Leader: Carriers too close — pulling back!";
                    }
                }
                else if (ship.Type == ShipType.Submarine)
                {
                    squadronOrder = FleetOrder.Advance;
                }

                if (squadronOrder != admiralOrder)
                {
                    int squadId = ship.SquadronId;
                    _world.Query(in _shipQuery, (Entity ce, ref ShipComponent cs, ref Transform ct, ref AIBehavior cai, ref Health ch) =>
                    {
                        if (cs.FleetId != fleetId || ch.IsDead) return;
                        if (cs.SquadronId == squadId && cs.Rank == CommandRank.Captain)
                        {
                            cs.CurrentOrder = squadronOrder;
                        }
                    });

                    ship.CurrentOrder = squadronOrder;

                    if (overrideReason != null && _frameCount % 600 == 0)
                    {
                        BattleLog.Add($"⛓️ {FleetHelper.GetFleetLabel(fleetId)} {overrideReason}", BattleLogType.Info);
                    }
                }
            });
        }

        // ============================================================
        // 🚩 SIGNAL FLAGS — flagship orders fleet-wide buffs
        // ============================================================
        private float _signalFlagTimer = 0;
        private Dictionary<int, string> _activeSignal = new();
        
        private void ProcessSignalFlags(float dt)
        {
            _signalFlagTimer += dt;
            if (_signalFlagTimer < 30.0f) return; // New signal every 30s
            _signalFlagTimer = 0;
            
            foreach (int fleetId in new[] { 1, 3 })
            {
                // Choose random signal based on battle conditions
                string[] signals = { "ACCURACY_BOOST", "SPEED_BOOST", "MORALE_RALLY", "BRACE_FOR_IMPACT" };
                string chosen = signals[Random.Shared.Next(signals.Length)];
                _activeSignal[fleetId] = chosen;
                
                string flagEmoji = chosen switch
                {
                    "ACCURACY_BOOST" => "🎯",
                    "SPEED_BOOST" => "⚡",
                    "MORALE_RALLY" => "🔥",
                    "BRACE_FOR_IMPACT" => "🛡️",
                    _ => "🚩"
                };
                
                string admiralName = AdmiralName.ContainsKey(fleetId) ? AdmiralName[fleetId] : "Admiral";
                BattleLog.Add($"{flagEmoji} Admiral {admiralName} signals: {chosen.Replace('_', ' ')}!", BattleLogType.Status);
                
                // Apply buff to all ships in fleet
                var buffQuery = new QueryDescription().WithAll<ShipComponent, Health>();
                _world.Query(in buffQuery, (ref ShipComponent ship, ref Health h) =>
                {
                    if (ship.IsSinking) return;
                    int fid = FleetHelper.IsRedSide(ship.FleetId) ? 1 : 3;
                    if (fid != fleetId) return;
                    
                    switch (chosen)
                    {
                        case "MORALE_RALLY":
                            ship.Morale = Math.Min(ship.Morale + 15.0f, 100.0f);
                            break;
                        case "BRACE_FOR_IMPACT":
                            // Small morale boost for bracing
                            ship.Morale = Math.Min(ship.Morale + 5.0f, 100.0f);
                            break;
                    }
                });
                
                // Visual: spawn flag particles above flagship
                var flagQuery = new QueryDescription().WithAll<ShipComponent, Transform>();
                _world.Query(in flagQuery, (ref ShipComponent ship, ref Transform t) =>
                {
                    if (ship.Role != ShipRole.Flagship) return;
                    int fid = FleetHelper.IsRedSide(ship.FleetId) ? 1 : 3;
                    if (fid != fleetId) return;
                    
                    Vector4 flagColor = chosen switch
                    {
                        "ACCURACY_BOOST" => new Vector4(1.0f, 0.8f, 0.2f, 0.8f),
                        "SPEED_BOOST" => new Vector4(0.2f, 0.8f, 1.0f, 0.8f),
                        "MORALE_RALLY" => new Vector4(1.0f, 0.3f, 0.1f, 0.8f),
                        "BRACE_FOR_IMPACT" => new Vector4(0.3f, 1.0f, 0.3f, 0.8f),
                        _ => new Vector4(1.0f, 1.0f, 1.0f, 0.8f)
                    };
                    
                    for (int p = 0; p < 5; p++)
                    {
                        _world.Create(
                            new Transform(t.Position + Vector3.UnitY * (20 + p * 5)) { Scale = new Vector3(3.0f, 2.0f, 0.5f) },
                            new MeshRenderer("cube") { Color = flagColor, ShaderId = "unlit" },
                            new Particle(Vector3.UnitY * 2f + new Vector3((Random.Shared.NextSingle() - 0.5f) * 3f, 0, 0), 
                                new Vector4(0, 0, 0, -0.05f), 15.0f, -0.1f),
                            new Lifetime(15.0f)
                        );
                    }
                });
            }
        }
        
        /// <summary>Get the active signal for a fleet</summary>
        public static string GetActiveSignal(int fleetId)
        {
            int fid = FleetHelper.IsRedSide(fleetId) ? 1 : 3;
            return _activeSignalStatic.ContainsKey(fid) ? _activeSignalStatic[fid] : "";
        }
        private static Dictionary<int, string> _activeSignalStatic = new();

        // ============================================================
        // ✈️ CARRIER STRIKE WAVES — coordinated aircraft launches
        // ============================================================
        private float _strikeWaveTimer = 0;
        
        private void ProcessCarrierStrikeWaves(float dt)
        {
            _strikeWaveTimer += dt;
            if (_strikeWaveTimer < 60.0f) return; // Strike wave every 60s
            _strikeWaveTimer = 0;
            
            var carrierQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
            _world.Query(in carrierQuery, (Entity ce, ref ShipComponent carrier, ref Transform ct, ref Health ch) =>
            {
                if (carrier.Type != ShipType.Carrier || carrier.IsSinking || ch.IsDead) return;
                if (carrier.Role == ShipRole.Atoll) return; // Atolls don't launch
                
                // Find best enemy target for strike
                float bestDist = 20000.0f;
                Vector3 bestTarget = Vector3.Zero;
                bool foundTarget = false;
                int carrierFleet = carrier.FleetId;
                Vector3 carrierPos = ct.Position;
                
                var enemyQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
                _world.Query(in enemyQuery, (ref ShipComponent es, ref Transform et, ref Health eh) =>
                {
                    if (FleetHelper.IsAllied(carrierFleet, es.FleetId) || es.IsSinking || eh.IsDead) return;
                    // Prioritize capital ships
                    float priority = es.Type switch
                    {
                        ShipType.Battleship => 0.5f,
                        ShipType.Carrier => 0.6f,
                        _ => 1.0f
                    };
                    float d = Vector3.Distance(carrierPos, et.Position) * priority;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestTarget = et.Position;
                        foundTarget = true;
                    }
                });
                
                if (!foundTarget) return;
                
                // Launch strike wave — 3-6 aircraft
                int waveSize = 3 + Random.Shared.Next(4);
                FactionType fType = FleetHelper.IsRedSide(carrierFleet) ? FactionType.Red : FactionType.Blue;
                
                for (int i = 0; i < waveSize; i++)
                {
                    Vector3 launchOffset = new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * 40f,
                        30f + Random.Shared.NextSingle() * 20f,
                        (Random.Shared.NextSingle() - 0.5f) * 40f);
                    
                    Vector3 acPos = carrierPos + launchOffset;
                    
                    if (i == 0) // First aircraft is a fighter escort
                    {
                        int acFleet = FleetHelper.IsRedSide(carrierFleet) ? 2 : 4;
                        var fighterAc = AircraftComponent.CreateFighter(acFleet, fType, carrierPos);
                        fighterAc.CarrierEntityId = ce.Id;
                        fighterAc.State = AircraftState.Flying;
                        fighterAc.FlightAltitude = 280.0f;
                        
                        Vector4 fColor = FleetHelper.IsRedSide(carrierFleet) 
                            ? new Vector4(1.0f, 0.5f, 0.4f, 1.0f) 
                            : new Vector4(0.4f, 0.5f, 1.0f, 1.0f);
                        
                        _world.Create(
                            new Transform(acPos) { Scale = new Vector3(2.0f) },
                            new MeshRenderer("Assets/Models/aircraft_bomber_v7.glb") { Color = fColor, ShaderId = "lit" },
                            fighterAc,
                            new Faction(fType),
                            new Health(50.0f),
                            new Lifetime(90.0f) // Fighter stays longer
                        );
                    }
                    else
                    {
                        bool isTorpBomber = Random.Shared.NextDouble() < 0.4;
                        string bomberModel = isTorpBomber 
                            ? "Assets/Models/aircraft_torpedo_bomber_v7.glb" 
                            : "Assets/Models/aircraft_bomber_v7.glb";
                        float waveScale = isTorpBomber ? 3.0f : 2.0f;
                        Vector4 acColor = FleetHelper.IsRedSide(carrierFleet) 
                            ? new Vector4(1.0f, 0.5f, 0.3f, 1.0f) 
                            : new Vector4(0.3f, 0.5f, 1.0f, 1.0f);
                        
                        _world.Create(
                            new Transform(acPos) { Scale = new Vector3(waveScale) },
                            new MeshRenderer(bomberModel) { Color = acColor, ShaderId = "lit" },
                            new AircraftComponent(ce.Id, carrierFleet, fType, carrierPos, 
                                Vector3.Normalize(bestTarget - carrierPos), isTorpedoBomber: isTorpBomber)
                            {
                                Speed = 250.0f + Random.Shared.NextSingle() * 50f,
                                BombDamage = 80.0f + Random.Shared.NextSingle() * 40f,
                                State = AircraftState.Flying
                            },
                            new Faction(fType),
                            new Health(50.0f),
                            new Lifetime(60.0f) // 60s mission time
                        );
                    }
                }
                
                BattleLog.Add($"✈️ {FleetHelper.GetFleetLabel(carrierFleet)} Carrier launches {waveSize}-plane strike wave!", BattleLogType.Critical);
            });
        }
    }
}
