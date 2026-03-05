using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared;
using Shared.Components;
using Engine.ECS.Systems;
using Engine.Networking;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// MaritimeBrainSystem — Central ECS system bridging RL Brain ↔ Engine.
    /// 
    /// Responsibilities:
    ///   1. BUILD rich EngineState observations per-fleet (Step 4: allies, bearings, cooldowns)
    ///   2. COMPUTE reward signals per-fleet (Step 2: damage dealt/taken, ships sunk, fleet survival)
    ///   3. APPLY brain commands (Step 1: DQN, Step 5: hybrid, Step 7: multi-ship)
    ///   4. OVERRIDE authority — detach brain-controlled ships from formation AI (Authority Override)
    /// 
    /// Protocol:
    ///   - Client 0 (RED) controls Fleet 1, Client 1 (BLUE) controls Fleet 3
    ///   - 10Hz state send, command processing every frame
    /// </summary>
    public class MaritimeBrainSystem : ISystem
    {
        private readonly World _world;
        private readonly QueryDescription _shipQuery;
        private float _stateTimer = 0f;
        private const float STATE_SEND_INTERVAL = 0.1f; // 10Hz

        // ═══ REWARD TRACKING (per-fleet, frame-over-frame deltas) ═══
        private readonly Dictionary<int, float> _prevFleetHP = new();        // Previous frame total HP
        private readonly Dictionary<int, int> _prevFleetAlive = new();       // Previous frame alive count
        private readonly Dictionary<int, float> _prevEnemyHP = new();        // Previous frame enemy total HP
        private readonly Dictionary<int, int> _prevEnemyAlive = new();       // Previous frame enemy alive count
        private readonly Dictionary<int, float> _cumulativeReward = new();   // Running total reward

        // ═══ BRAIN CONTROL STATE ═══
        private readonly HashSet<int> _brainControlledFleets = new();        // Which fleets have active brains

        // ═══ CURRICULUM TRACKING 🎓 ═══
        private readonly Dictionary<int, Queue<bool>> _winHistory = new();   // Last N battle results per fleet
        private readonly Dictionary<int, int> _curriculumStage = new();      // Current difficulty stage per fleet
        private const int CURRICULUM_WINDOW = 20;                            // Win rate computed over last N battles
        private static readonly float[] ADVANCE_THRESHOLD = { 0.70f, 0.65f, 0.60f, 0.55f, 1.0f }; // Win rate to advance
        private static readonly string[] STAGE_NAMES = { "2v2 BB", "4v4 BB+DD", "6v6 BB+DD+CA", "8v8 All Surface", "Full Fleet" };
        private const int NUM_MACRO_ACTIONS = 7;                             // 0-6 macro actions
        private const int NUM_RAW_ACTIONS = 18;                              // 9 movement × 2 fire
        private bool _hasCarrier = false;                                     // Cached per-fleet carrier presence

        public MaritimeBrainSystem(World world)
        {
            _world = world;
            _shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, AIBehavior, Health>();

            // Initialize tracking for both fleets
            foreach (int fleetId in new[] { 1, 3 })
            {
                _prevFleetHP[fleetId] = 0;
                _prevFleetAlive[fleetId] = 0;
                _prevEnemyHP[fleetId] = 0;
                _prevEnemyAlive[fleetId] = 0;
                _cumulativeReward[fleetId] = 0;
            }

            Console.WriteLine("[MaritimeBrain] 🧠 Brain System initialized — awaiting TCP connections on port 5005");

            // Initialize curriculum for both fleets
            foreach (int fid in new[] { 1, 3 })
            {
                _winHistory[fid] = new Queue<bool>();
                _curriculumStage[fid] = 0;
            }
        }

        public void Update(float dt)
        {
            // 1. PROCESS INCOMING COMMANDS (every frame for responsiveness)
            ProcessBrainCommands();

            // 2. BUILD & SEND STATE (throttled to 10Hz)
            _stateTimer += dt;
            if (_stateTimer >= STATE_SEND_INTERVAL)
            {
                _stateTimer = 0;
                SendStateToConnectedBrains(dt);
            }
        }

        // ═══════════════════════════════════════════════════════════
        //   🧠 COMMAND PROCESSING — Read from NetworkManager queue
        // ═══════════════════════════════════════════════════════════

        private void ProcessBrainCommands()
        {
            while (true)
            {
                var netCmd = NetworkManager.GetNextCommand();
                if (netCmd == null) break;

                var cmd = netCmd.Value;
                int fleetId = ClientIdToFleetId(cmd.ClientId);
                if (fleetId < 0) continue;

                _brainControlledFleets.Add(fleetId);

                // 🎖️ MACRO-ACTION MODE: Admiral-level strategic orders
                if (cmd.Command.FleetMacroAction >= 0)
                {
                    ApplyMacroAction(fleetId, cmd.Command);
                }
                // Step 7: Multi-ship control — per-entity commands
                else if (cmd.Command.FleetCommands != null && cmd.Command.FleetCommands.Count > 0)
                {
                    ApplyFleetCommands(fleetId, cmd.Command);
                }
                else
                {
                    // Raw movement control — apply to flagship
                    ApplyAdmiralCommand(fleetId, cmd.Command);
                }
            }
        }

        /// <summary>
        /// Apply admiral-level command to the fleet flagship.
        /// Step 5 (Hybrid): Brain controls movement, turrets keep auto-firing.
        /// </summary>
        private void ApplyAdmiralCommand(int fleetId, AICommand cmd)
        {
            // Two-pass approach to avoid nested ref captures (CS1628)
            int targetEntityIdToAssign = cmd.TargetEntityId;
            Entity foundTarget = Entity.Null;

            // Pass 1: Find target entity if targeting override is active
            if (targetEntityIdToAssign >= 0)
            {
                _world.Query(in _shipQuery, (Entity te, ref ShipComponent ts, ref Transform tt, ref AIBehavior tai, ref Health th) =>
                {
                    if (te.Id == targetEntityIdToAssign && !th.IsDead)
                    {
                        foundTarget = te;
                    }
                });
            }

            // Pass 2: Apply commands to flagship
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead || ship.IsSinking) return;
                if (ship.Role != ShipRole.Flagship) return;

                // Authority Override — detach from formation AI
                ai.IsInFormation = false;
                ai.HasFormationTarget = false;

                // Apply movement (Step 1: DQN commands)
                // MoveInput.X = steering (-1 to 1), MoveInput.Y = throttle (-1 to 1)
                ship.CurrentMomentum = cmd.MoveInput.Y * ship.MaxSpeed;
                t.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, cmd.MoveInput.X * ship.TurnRadius * 0.001f);

                // Step 7: Direct targeting override
                if (foundTarget != Entity.Null)
                {
                    ship.TargetShipEntity = foundTarget;
                }
            });
        }

        /// <summary>
        /// Apply per-ship commands from FleetCommands dictionary (Step 7: Multi-Ship Control).
        /// Each entity ID in the dictionary gets individual steering.
        /// </summary>
        private void ApplyFleetCommands(int fleetId, AICommand cmd)
        {
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead || ship.IsSinking) return;

                if (cmd.FleetCommands!.TryGetValue(e.Id, out var moveInput))
                {
                    // Authority Override — detach from formation
                    ai.IsInFormation = false;
                    ai.HasFormationTarget = false;

                    // Apply individual ship steering
                    ship.CurrentMomentum = moveInput.Y * ship.MaxSpeed;
                    t.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, moveInput.X * ship.TurnRadius * 0.001f);
                }
                // Ships NOT in the FleetCommands dictionary retain formation AI control
            });
        }

        /// <summary>
        /// Apply macro-action: maps brain's strategic command to FleetOrder on all fleet ships.
        /// The existing FleetCommandSystem reads CurrentOrder and handles formation execution.
        /// </summary>
        private void ApplyMacroAction(int fleetId, AICommand cmd)
        {
            // Map macro index to FleetOrder
            FleetOrder order = cmd.FleetMacroAction switch
            {
                0 => FleetOrder.Advance,
                1 => FleetOrder.HoldPosition,
                2 => FleetOrder.Retreat,
                3 => FleetOrder.Flank,
                4 => FleetOrder.EscortCarrier,
                5 => FleetOrder.Advance,        // AggressivePush = Advance + raw movement
                6 => FleetOrder.HoldPosition,   // DefensiveCircle = Hold + tighter spacing
                _ => FleetOrder.Advance,
            };

            // Apply to ALL ships in fleet (admiral-level order)
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead || ship.IsSinking) return;
                ship.CurrentOrder = order;

                // AggressivePush: also boost momentum for closing distance
                if (cmd.FleetMacroAction == 5)
                {
                    ship.CurrentMomentum = ship.MaxSpeed * 0.9f;
                }
            });
        }

        // ═══════════════════════════════════════════════════════════
        //   📡 STATE BUILDING & SENDING — Rich observations at 10Hz
        // ═══════════════════════════════════════════════════════════

        private void SendStateToConnectedBrains(float dt)
        {
            var connectedClients = NetworkManager.GetConnectedClientIds();

            foreach (int clientId in connectedClients)
            {
                int fleetId = ClientIdToFleetId(clientId);
                if (fleetId < 0) continue;

                var state = BuildFleetState(fleetId);
                NetworkManager.SendStateToClient(clientId, state);
            }
        }

        /// <summary>
        /// Build comprehensive EngineState for a specific fleet.
        /// Includes: self-state, allies, enemies, bearing, rewards, fleet stats.
        /// </summary>
        private EngineState BuildFleetState(int fleetId)
        {
            int enemyFleetId = FleetHelper.GetEnemyShipFleetId(fleetId);
            var state = new EngineState
            {
                MyPlayerId = fleetId,
                FleetId = fleetId,
            };

            // ─── Gather all ships ───
            AgentState? flagshipState = null;
            var allies = new List<AgentState>();
            var enemies = new List<AgentState>();
            float fleetTotalHP = 0;
            int fleetAlive = 0;
            float enemyTotalHP = 0;
            int enemyAlive = 0;
            float nearestEnemyDist = float.MaxValue;
            Vector3 flagshipPos = Vector3.Zero;
            Vector3 flagshipFwd = Vector3.UnitZ;
            Vector3 nearestEnemyPos = Vector3.Zero;
            string flagshipType = "";
            float weaponCooldown = 0;
            bool hasAmmo = true;
            bool hasCarrierInFleet = false;

            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (h.IsDead || ship.IsSinking) return;

                var agentState = new AgentState
                {
                    Id = e.Id,
                    Position = t.Position,
                    Rotation = $"{t.Rotation.X},{t.Rotation.Y},{t.Rotation.Z},{t.Rotation.W}",
                    Health = h.Current,
                    IsAlive = !h.IsDead,
                };

                if (ship.FleetId == fleetId)
                {
                    // Allied ship
                    fleetTotalHP += h.Current;
                    fleetAlive++;

                    if (ship.Role == ShipRole.Flagship)
                    {
                        flagshipState = agentState;
                        flagshipPos = t.Position;
                        flagshipFwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                        flagshipType = ship.Type.ToString();
                    }
                    else
                    {
                        allies.Add(agentState);
                    }
                }
                else if (FleetHelper.IsEnemy(ship.FleetId, fleetId))
                {
                    // Enemy ship
                    enemies.Add(agentState);
                    enemyTotalHP += h.Current;
                    enemyAlive++;
                }
            });

            // Get weapon cooldown + ammo from flagship, check for carriers
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead || ship.IsSinking) return;

                // Check for carrier presence
                if (ship.Type == ShipType.Carrier) hasCarrierInFleet = true;

                if (ship.Role == ShipRole.Flagship)
                {
                    if (_world.Has<Weapon>(e))
                    {
                        var wpn = _world.Get<Weapon>(e);
                        weaponCooldown = wpn.Cooldown;
                        hasAmmo = wpn.AmmoCount != 0; // -1 = unlimited
                    }
                }
            });
            _hasCarrier = hasCarrierInFleet;

            // ─── Compute nearest enemy bearing ───
            foreach (var enemy in enemies)
            {
                float dist = Vector3.Distance(flagshipPos, enemy.Position);
                if (dist < nearestEnemyDist)
                {
                    nearestEnemyDist = dist;
                    nearestEnemyPos = enemy.Position;
                }
            }

            float bearing = 0;
            if (nearestEnemyDist < float.MaxValue)
            {
                Vector3 toEnemy = nearestEnemyPos - flagshipPos;
                toEnemy.Y = 0;
                if (toEnemy.LengthSquared() > 0.01f)
                {
                    toEnemy = Vector3.Normalize(toEnemy);
                    Vector3 fwd2d = new Vector3(flagshipFwd.X, 0, flagshipFwd.Z);
                    if (fwd2d.LengthSquared() > 0.01f) fwd2d = Vector3.Normalize(fwd2d);
                    else fwd2d = Vector3.UnitZ;

                    // Bearing: angle between forward and toEnemy
                    float dot = Vector3.Dot(fwd2d, toEnemy);
                    float cross = fwd2d.X * toEnemy.Z - fwd2d.Z * toEnemy.X;
                    bearing = MathF.Atan2(cross, dot);
                }
            }

            // ─── Compute Reward (Step 2) ───
            var reward = ComputeReward(fleetId, fleetTotalHP, fleetAlive, enemyTotalHP, enemyAlive, nearestEnemyDist);

            // ─── Populate State ───
            state.Player = flagshipState;
            state.Allies = allies;
            state.Enemies = enemies;
            state.BearingToNearest = bearing;
            state.DistanceToNearest = nearestEnemyDist < float.MaxValue ? nearestEnemyDist : 0;
            state.WeaponCooldown = weaponCooldown;
            state.AlliesAlive = fleetAlive;
            state.EnemiesAlive = enemyAlive;
            state.ShipType = flagshipType;
            state.LastReward = reward;
            state.CumulativeReward = _cumulativeReward.GetValueOrDefault(fleetId);

            // Weapon status for action masking
            state.HasAmmo = hasAmmo;
            state.WeaponReady = weaponCooldown <= 0;

            // Curriculum stage
            state.CurriculumStage = _curriculumStage.GetValueOrDefault(fleetId);

            // 🎭 ACTION MASK — compute which actions are legal
            state.ActionMask = BuildActionMask(fleetId, weaponCooldown, hasAmmo, nearestEnemyDist);

            // Damage deltas for Python-side reward shaping
            float prevHP = _prevFleetHP.GetValueOrDefault(fleetId);
            float prevEnemyHP = _prevEnemyHP.GetValueOrDefault(fleetId);
            state.DamageTakenThisFrame = prevHP > 0 ? MathF.Max(0, prevHP - fleetTotalHP) : 0;
            state.DamageDealtThisFrame = prevEnemyHP > 0 ? MathF.Max(0, prevEnemyHP - enemyTotalHP) : 0;
            state.ShipsSunkThisFrame = MathF.Max(0, _prevEnemyAlive.GetValueOrDefault(fleetId) - enemyAlive) > 0
                ? _prevEnemyAlive.GetValueOrDefault(fleetId) - enemyAlive : 0;

            // Track terminal conditions for curriculum
            if (enemyAlive <= 0 && _prevEnemyAlive.GetValueOrDefault(fleetId) > 0)
                RecordBattleResult(fleetId, true);
            if (fleetAlive <= 0 && _prevFleetAlive.GetValueOrDefault(fleetId) > 0)
                RecordBattleResult(fleetId, false);

            // Update tracking for next frame
            _prevFleetHP[fleetId] = fleetTotalHP;
            _prevFleetAlive[fleetId] = fleetAlive;
            _prevEnemyHP[fleetId] = enemyTotalHP;
            _prevEnemyAlive[fleetId] = enemyAlive;

            return state;
        }

        // ═══════════════════════════════════════════════════════════
        //   🎯 REWARD COMPUTATION (Step 2: Reward Shaping)
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// Compute scalar reward for this fleet based on frame-over-frame deltas.
        /// Shaped for naval combat: damage, positioning, fleet survival.
        /// </summary>
        private float ComputeReward(int fleetId, float fleetHP, int fleetAlive, float enemyHP, int enemyAlive, float nearestDist)
        {
            float reward = 0f;

            float prevFleetHP = _prevFleetHP.GetValueOrDefault(fleetId);
            int prevFleetAlive = _prevFleetAlive.GetValueOrDefault(fleetId);
            float prevEnemyHP = _prevEnemyHP.GetValueOrDefault(fleetId);
            int prevEnemyAlive = _prevEnemyAlive.GetValueOrDefault(fleetId);

            // Skip first frame (no deltas yet)
            if (prevFleetHP <= 0 && prevEnemyHP <= 0) return 0;

            // ─── Damage dealt → positive reward ───
            float damageDealt = MathF.Max(0, prevEnemyHP - enemyHP);
            reward += damageDealt * 0.01f;

            // ─── Ship sunk → large bonus ───
            int shipsSunk = MathF.Max(0, prevEnemyAlive - enemyAlive) > 0 
                ? prevEnemyAlive - enemyAlive : 0;
            reward += shipsSunk * 50.0f;

            // ─── Damage taken → penalty ───
            float damageTaken = MathF.Max(0, prevFleetHP - fleetHP);
            reward -= damageTaken * 0.01f;

            // ─── Own ship lost → heavy penalty ───
            int shipsLost = MathF.Max(0, prevFleetAlive - fleetAlive) > 0
                ? prevFleetAlive - fleetAlive : 0;
            reward -= shipsLost * 100.0f;

            // ─── Broadside bonus: reward staying in optimal engagement range (800-2000u) ───
            if (nearestDist > 800f && nearestDist < 2000f && nearestDist < float.MaxValue)
            {
                reward += 0.5f; // Tick reward for good positioning
            }

            // ─── Fleet alive bonus: small reward for keeping allies alive ───
            reward += fleetAlive * 0.1f;

            // ─── Terminal conditions ───
            if (enemyAlive <= 0 && prevEnemyAlive > 0)
            {
                reward += 200.0f; // Battle won!
                Console.WriteLine($"[MaritimeBrain] 🏆 Fleet {FleetHelper.GetFleetLabel(fleetId)} VICTORY! Cumulative reward: {_cumulativeReward.GetValueOrDefault(fleetId) + reward:F1}");
            }
            if (fleetAlive <= 0 && prevFleetAlive > 0)
            {
                reward -= 150.0f; // Battle lost
                Console.WriteLine($"[MaritimeBrain] 💀 Fleet {FleetHelper.GetFleetLabel(fleetId)} DEFEATED! Cumulative reward: {_cumulativeReward.GetValueOrDefault(fleetId) + reward:F1}");
            }

            _cumulativeReward[fleetId] = _cumulativeReward.GetValueOrDefault(fleetId) + reward;
            return reward;
        }

        // ═══════════════════════════════════════════════════════════
        //   🔧 UTILITIES
        // ═══════════════════════════════════════════════════════════

        /// <summary>Map TCP client ID to fleet ID. Client 0 = RED (Fleet 1), Client 1 = BLUE (Fleet 3).</summary>
        private static int ClientIdToFleetId(int clientId) => clientId switch
        {
            0 => 1,  // RED
            1 => 3,  // BLUE
            _ => -1  // Unknown client — ignore
        };

        // ═══════════════════════════════════════════════════════════
        //   🎭 ACTION MASKING — Compute legal actions
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// Build action mask for raw action space (18 actions = 9 movement × 2 fire).
        /// true = action allowed, false = masked (set Q-value to -∞).
        /// Also appends 7 macro-action mask entries (total: 25 bools).
        /// </summary>
        private List<bool> BuildActionMask(int fleetId, float weaponCooldown, bool hasAmmo, float nearestEnemyDist)
        {
            var mask = new List<bool>(NUM_RAW_ACTIONS + NUM_MACRO_ACTIONS);

            bool canFire = weaponCooldown <= 0 && hasAmmo;

            // Raw actions: indices 0-8 = movement+hold, 9-17 = movement+fire
            for (int i = 0; i < NUM_RAW_ACTIONS; i++)
            {
                bool isFireAction = i >= 9; // Actions 9-17 include fire
                if (isFireAction && !canFire)
                    mask.Add(false); // Mask fire when on cooldown or no ammo
                else
                    mask.Add(true);
            }

            // Macro-actions: indices 18-24
            for (int i = 0; i < NUM_MACRO_ACTIONS; i++)
            {
                if (i == 4 && !_hasCarrier) // EscortCarrier requires a carrier
                    mask.Add(false);
                else
                    mask.Add(true);
            }

            return mask;
        }

        // ═══════════════════════════════════════════════════════════
        //   🎓 CURRICULUM TRACKING — Auto-advance difficulty
        // ═══════════════════════════════════════════════════════════

        /// <summary>
        /// Record a battle win/loss and check if the fleet should advance to the next curriculum stage.
        /// </summary>
        private void RecordBattleResult(int fleetId, bool won)
        {
            if (!_winHistory.ContainsKey(fleetId)) return;

            var history = _winHistory[fleetId];
            history.Enqueue(won);
            while (history.Count > CURRICULUM_WINDOW)
                history.Dequeue();

            // Compute win rate
            int wins = 0;
            foreach (var w in history) if (w) wins++;
            float winRate = history.Count > 0 ? (float)wins / history.Count : 0;

            int stage = _curriculumStage.GetValueOrDefault(fleetId);
            string label = FleetHelper.GetFleetLabel(fleetId);

            Console.WriteLine($"[Curriculum] Fleet {label} | Stage {stage} ({STAGE_NAMES[stage]}) | " +
                              $"Win rate: {winRate:P0} ({wins}/{history.Count}) | " +
                              $"Result: {(won ? "🏆 WIN" : "💀 LOSS")}");

            // Check for stage advancement
            if (history.Count >= CURRICULUM_WINDOW && winRate >= ADVANCE_THRESHOLD[stage] && stage < STAGE_NAMES.Length - 1)
            {
                _curriculumStage[fleetId] = stage + 1;
                _winHistory[fleetId].Clear(); // Reset history for new stage
                Console.WriteLine($"[Curriculum] 🌟 Fleet {label} ADVANCED to Stage {stage + 1}: {STAGE_NAMES[stage + 1]}!");
            }
        }
    }
}
