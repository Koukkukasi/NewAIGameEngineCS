using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Arch.Core;
using Engine;
using Engine.ECS.Systems;
using Engine.Networking;
using Shared;
using Shared.Components;
using Silk.NET.Input;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// Admiral personality/doctrine — determines strategic tendencies
    /// </summary>
    public enum AdmiralDoctrine
    {
        Aggressive,  // "Who dares wins!" — push forward, accept losses for kills
        Cautious,    // "Preserve the fleet" — only engage with clear advantage
        Flanker,     // "Hit them where they ain't" — prefers flanking maneuvers
        Balanced     // Standard doctrine — adapts based on situation
    }

    /// <summary>
    /// Adaptive learning memory for each fleet's admiral — tracks decision outcomes
    /// </summary>
    public class AdmiralMemory
    {
        public AdmiralDoctrine Doctrine = AdmiralDoctrine.Balanced;
        public string AdmiralName = "Unknown";
        public float AggressionBias = 0f;       // -1 = very defensive, +1 = very aggressive
        public float LastStrength = 1.0f;        // Fleet HP % at last decision
        public float LastEnemyStrength = 1.0f;   // Enemy HP % at last decision
        public FleetOrder LastOrder = FleetOrder.HoldPosition;
        public int WinsFromAdvance = 0;          // Times Advance led to enemy HP drop
        public int WinsFromRetreat = 0;          // Times Retreat preserved our HP
        public int LossesFromAdvance = 0;        // Times Advance cost us more HP
        public int LossesFromRetreat = 0;        // Times Retreat let enemy recover
        public const float LEARNING_RATE = 0.05f;
    }

    public class MaritimeBrainSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private float _timeSinceLastUpdate = 0;
        private const float UPDATE_RATE = 0.1f; // 10Hz to Brain
        private float _admiralTimer = 0;
        private const float ADMIRAL_INTERVAL = 0.5f; // Admiral evaluates every 0.5s — quick decisions!
        private int _admiralDecisionCount = 0;
        private Dictionary<int, AdmiralMemory> _admiralMemory = new(); // fleetId -> memory

        public MaritimeBrainSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        public void Update(float dt)
        {
            _timeSinceLastUpdate += dt;
            _admiralTimer += dt;

            // 🧠 AUTONOMOUS ADMIRAL AI — Runs for BOTH fleets independently (no network needed)
            if (_admiralTimer >= ADMIRAL_INTERVAL)
            {
                _admiralTimer = 0;
                UpdateAdmiralAI(1, dt); // Red fleet admiral
                UpdateAdmiralAI(3, dt); // Blue fleet admiral
            }

            // 1. Process ALL Incoming Commands 📨
            // We map ClientID -> Latest Command (Last command wins per frame)
            Dictionary<int, AICommand> frameCommands = new();
            while (true)
            {
                var netCmd = NetworkManager.GetNextCommand();
                if (netCmd == null) break;
                frameCommands[netCmd.Value.ClientId] = netCmd.Value.Command;
            }

            // --- LOCAL INPUT INJECTION (Client 0 / RED) 🎮 ---
            try
            {
                var inputCtx = GameEngine.Instance?.InputContext;
                var kb = inputCtx?.Keyboards?.FirstOrDefault();
                if (kb != null)
                {
                    Vector2 move = Vector2.Zero;
                    if (kb.IsKeyPressed(Key.W)) move.Y += 1;
                    if (kb.IsKeyPressed(Key.S)) move.Y -= 1;
                    if (kb.IsKeyPressed(Key.A)) move.X -= 1;
                    if (kb.IsKeyPressed(Key.D)) move.X += 1;

                    if (move.LengthSquared() > 0 || kb.IsKeyPressed(Key.Space))
                    {
                        frameCommands[0] = new AICommand { 
                            MoveInput = move,
                            Shoot = kb.IsKeyPressed(Key.Space)
                        };
                    }
                }
            }
            catch { /* Input not ready yet */ }
            
            // 2. Iterate through all connected Brains
            foreach (var clientId in NetworkManager.GetConnectedClientIds())
            {
                int fleetId = clientId == 0 ? 1 : 3;
                Entity avatar = Entity.Null;
                
                var query = new QueryDescription().WithAll<ShipComponent, Transform, RigidBody, Health>();
                _world.Query(in query, (Entity e, ref ShipComponent ship) => 
                {
                    if (ship.FleetId == fleetId && ship.Role == ShipRole.Flagship)
                        avatar = e;
                });

                if (avatar == Entity.Null) continue;

                ref var shipComponent = ref _world.Get<ShipComponent>(avatar);
                ref var transform = ref _world.Get<Transform>(avatar);
                ref var rb = ref _world.Get<RigidBody>(avatar);

                // 3. APPLY ACTIONS 🧠 -> 🚢
                if (frameCommands.TryGetValue(clientId, out var cmd))
                {
                    if (_world.Has<AIBehavior>(avatar))
                    {
                        ref var ai = ref _world.Get<AIBehavior>(avatar);
                        ai.IsInFormation = false;
                        ai.HasFormationTarget = false;
                    }

                    float targetSpeed = cmd.MoveInput.Y * shipComponent.MaxSpeed;
                    shipComponent.CurrentMomentum = Math.Clamp(targetSpeed, -shipComponent.MaxSpeed, shipComponent.MaxSpeed);
                    float turn = -cmd.MoveInput.X * shipComponent.TurnRadius * dt;
                    transform.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn);
                }

                // 4. SEND STATE 🚢 -> 🧠
                if (_timeSinceLastUpdate >= UPDATE_RATE)
                {
                    var state = BuildState(avatar, fleetId, ref transform, ref rb, ref _world.Get<Health>(avatar));
                    NetworkManager.SendStateToClient(clientId, state);
                }
            }
            
            if (_timeSinceLastUpdate >= UPDATE_RATE) _timeSinceLastUpdate = 0;

            // --- LOCAL WASD (Client 0) WITHOUT NETWORK ---
            if (frameCommands.ContainsKey(0) && !NetworkManager.GetConnectedClientIds().Contains(0))
            {
                int fleetId = 1;
                Entity avatar = Entity.Null;
                var localQuery = new QueryDescription().WithAll<ShipComponent, Transform, RigidBody, Health>();
                _world.Query(in localQuery, (Entity e, ref ShipComponent ship) => 
                {
                    if (ship.FleetId == fleetId && ship.Role == ShipRole.Flagship)
                        avatar = e;
                });

                if (avatar != Entity.Null)
                {
                    ref var shipComp = ref _world.Get<ShipComponent>(avatar);
                    ref var transform = ref _world.Get<Transform>(avatar);
                    var cmd = frameCommands[0];

                    if (_world.Has<AIBehavior>(avatar))
                    {
                        ref var ai = ref _world.Get<AIBehavior>(avatar);
                        ai.IsInFormation = false;
                        ai.HasFormationTarget = false;
                    }

                    float targetSpeed = cmd.MoveInput.Y * shipComp.MaxSpeed;
                    shipComp.CurrentMomentum = Math.Clamp(targetSpeed, -shipComp.MaxSpeed, shipComp.MaxSpeed);
                    float turn = -cmd.MoveInput.X * shipComp.TurnRadius * 0.016f;
                    transform.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn);
                }
            }
        }

        // ═══════════════════════════════════════════════════════════
        //   🧠 AUTONOMOUS AI ADMIRAL — Strategic fleet-level decisions
        // ═══════════════════════════════════════════════════════════

        private void UpdateAdmiralAI(int fleetId, float dt)
        {
            // --- GET/CREATE ADMIRAL MEMORY (with distinct personalities!) ---
            if (!_admiralMemory.ContainsKey(fleetId))
            {
                var mem2 = new AdmiralMemory();
                if (fleetId == 1) // Red Fleet
                {
                    mem2.Doctrine = AdmiralDoctrine.Aggressive;
                    mem2.AdmiralName = "Tanaka";
                    mem2.AggressionBias = 0.3f; // Starts bold
                }
                else // Blue Fleet
                {
                    mem2.Doctrine = AdmiralDoctrine.Cautious;
                    mem2.AdmiralName = "Spruance";
                    mem2.AggressionBias = -0.2f; // Starts defensive
                }
                _admiralMemory[fleetId] = mem2;
            }
            var mem = _admiralMemory[fleetId];

            // --- FOG OF WAR CHECK 🔭 ---
            // Admiral can only make strategic combat decisions AFTER scouts detect the enemy
            bool detected = FleetCommandSystem.EnemyDetected.TryGetValue(fleetId, out bool d) && d;
            if (!detected)
            {
                // Fleet hasn't found the enemy yet — hold position, let scouts search
                _world.Query(new QueryDescription().WithAll<ShipComponent, Transform, AIBehavior, Health>(),
                    (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
                    {
                        if (ship.FleetId == fleetId && !h.IsDead)
                            ship.CurrentOrder = FleetOrder.HoldPosition;
                    });

                _admiralDecisionCount++;
                if (_admiralDecisionCount % 10 == 0)
                {
                    string label = FleetHelper.GetFleetLabel(fleetId);
                    BattleLog.Add($"🧠 Admiral {label}: SEARCHING — scouts deployed, awaiting contact", BattleLogType.Info);
                }
                return;
            }

            // --- GATHER FLEET STRENGTH ---
            int myShips = 0, myCapitals = 0;
            float myTotalHP = 0, myMaxHP = 0;
            int enemyFleetId = FleetHelper.GetEnemyShipFleetId(fleetId);
            int enemyShips = 0, enemyCapitals = 0;
            float enemyTotalHP = 0, enemyMaxHP = 0;
            float distToEnemy = float.MaxValue;
            Vector3 myCenter = Vector3.Zero, enemyCenter = Vector3.Zero;

            var query = new QueryDescription().WithAll<ShipComponent, Transform, AIBehavior, Health>();
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (h.IsDead) return;

                if (ship.FleetId == fleetId)
                {
                    myShips++;
                    myTotalHP += h.Current;
                    myMaxHP += h.Max;
                    myCenter += t.Position;
                    if (ship.Type == ShipType.Battleship || ship.Type == ShipType.Carrier)
                        myCapitals++;
                }
                else if (ship.FleetId == enemyFleetId)
                {
                    enemyShips++;
                    enemyTotalHP += h.Current;
                    enemyMaxHP += h.Max;
                    enemyCenter += t.Position;
                    if (ship.Type == ShipType.Battleship || ship.Type == ShipType.Carrier)
                        enemyCapitals++;
                }
            });

            if (myShips == 0 || enemyShips == 0) return;
            myCenter /= myShips;
            enemyCenter /= enemyShips;
            distToEnemy = Vector3.Distance(myCenter, enemyCenter);

            float myStrength = myTotalHP / Math.Max(myMaxHP, 1);
            float enemyStrength = enemyTotalHP / Math.Max(enemyMaxHP, 1);
            float strengthRatio = myStrength / Math.Max(enemyStrength, 0.01f);
            bool isDeadlocked = distToEnemy < 4000f && Math.Abs(strengthRatio - 1.0f) < 0.2f;

            // ═══════════════════════════════════════════════════
            //   📊 LEARN FROM PREVIOUS DECISION — reward/punish
            // ═══════════════════════════════════════════════════
            float myHPDelta = myStrength - mem.LastStrength;        // Positive = we gained HP%
            float enemyHPDelta = enemyStrength - mem.LastEnemyStrength; // Negative = enemy lost HP%

            if (mem.LastOrder == FleetOrder.Advance)
            {
                if (enemyHPDelta < -0.02f) // Enemy lost >2% HP — advance worked!
                {
                    mem.WinsFromAdvance++;
                    mem.AggressionBias = Math.Clamp(mem.AggressionBias + AdmiralMemory.LEARNING_RATE, -1f, 1f);
                }
                else if (myHPDelta < -0.05f) // We lost >5% HP while advancing — bad!
                {
                    mem.LossesFromAdvance++;
                    mem.AggressionBias = Math.Clamp(mem.AggressionBias - AdmiralMemory.LEARNING_RATE, -1f, 1f);
                }
            }
            else if (mem.LastOrder == FleetOrder.Retreat)
            {
                if (myHPDelta > -0.01f) // We stopped bleeding — retreat worked!
                {
                    mem.WinsFromRetreat++;
                    mem.AggressionBias = Math.Clamp(mem.AggressionBias - AdmiralMemory.LEARNING_RATE * 0.5f, -1f, 1f);
                }
                else if (enemyHPDelta > 0.02f) // Enemy recovered while we retreated — bad!
                {
                    mem.LossesFromRetreat++;
                    mem.AggressionBias = Math.Clamp(mem.AggressionBias + AdmiralMemory.LEARNING_RATE, -1f, 1f);
                }
            }

            // Store snapshot for next evaluation
            mem.LastStrength = myStrength;
            mem.LastEnemyStrength = enemyStrength;

            // ═══════════════════════════════════════════════════
            //   🎯 DECIDE FLEET ORDER — doctrine + learned bias
            // ═══════════════════════════════════════════════════
            // Doctrine modifies BASE thresholds, bias fine-tunes from experience
            float doctrineShift = mem.Doctrine switch
            {
                AdmiralDoctrine.Aggressive => 0.4f,  // Aggressive: advance easily
                AdmiralDoctrine.Cautious => -0.3f,   // Cautious: need big advantage
                AdmiralDoctrine.Flanker => 0.1f,     // Flanker: slight aggression
                _ => 0f
            };
            float totalBias = mem.AggressionBias + doctrineShift;

            float advanceThreshold = 1.3f - (totalBias * 0.3f);  // Aggressive→0.78, Cautious→1.69
            float retreatThreshold = 0.4f + (totalBias * 0.1f);  // Aggressive→0.47, Cautious→0.35

            FleetOrder order;
            string reason;

            if (myStrength < 0.25f)
            {
                order = FleetOrder.Retreat;
                reason = $"CRITICAL ({myStrength*100:F0}% HP)";
            }
            else if (strengthRatio > advanceThreshold && myCapitals > 0)
            {
                order = FleetOrder.Advance;
                reason = $"ADVANTAGE {strengthRatio:F1}x (thresh:{advanceThreshold:F1})";
            }
            else if (myStrength < retreatThreshold && strengthRatio < 0.7f)
            {
                order = FleetOrder.Retreat;
                reason = $"OUTMATCHED ({myStrength*100:F0}% vs {enemyStrength*100:F0}%)";
            }
            else if (isDeadlocked)
            {
                // Doctrine determines deadlock response!
                order = mem.Doctrine switch
                {
                    AdmiralDoctrine.Aggressive => FleetOrder.Advance,  // Charge through!
                    AdmiralDoctrine.Flanker => FleetOrder.Flank,       // Classic flanking
                    AdmiralDoctrine.Cautious => FleetOrder.HoldPosition, // Hold the line
                    _ => FleetOrder.Flank
                };
                reason = $"DEADLOCK {distToEnemy:F0}u — {mem.Doctrine} response";
            }
            else
            {
                order = FleetOrder.HoldPosition;
                reason = $"STEADY {myStrength*100:F0}% [{mem.Doctrine}]";
            }

            mem.LastOrder = order;

            // --- APPLY ORDERS TO ALL SHIPS ---
            FleetOrder currentOrder = order;
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform t, ref AIBehavior ai, ref Health h) =>
            {
                if (ship.FleetId != fleetId || h.IsDead) return;
                if (ship.CurrentOrder == FleetOrder.EscortCarrier) return;
                if (ship.CurrentOrder == FleetOrder.Retreat && h.Current / h.Max < 0.25f) return;

                ship.CurrentOrder = currentOrder;

                if (currentOrder == FleetOrder.Flank)
                {
                    if (ship.Type == ShipType.TorpedoBoat || ship.Type == ShipType.Destroyer)
                    {
                        Vector3 toEnemy = Vector3.Normalize(enemyCenter - myCenter);
                        Vector3 flankDir = Vector3.Cross(Vector3.UnitY, toEnemy);
                        float side = (e.Id % 2 == 0) ? 1.0f : -1.0f;
                        Vector3 flankTarget = enemyCenter + flankDir * side * 3000f;
                        ai.FormationTarget = flankTarget;
                        ai.HasFormationTarget = true;
                        ai.IsInFormation = false;
                    }
                    else
                    {
                        ship.CurrentOrder = FleetOrder.HoldPosition;
                    }
                }
            });

            // --- LOG ADMIRAL DECISION (with personality + learning stats) ---
            _admiralDecisionCount++;
            if (_admiralDecisionCount % 5 == 0)
            {
                string learnStats = $"bias:{mem.AggressionBias:+0.00;-0.00} W:{mem.WinsFromAdvance+mem.WinsFromRetreat} L:{mem.LossesFromAdvance+mem.LossesFromRetreat}";
                BattleLog.Add($"🧠 Admiral {mem.AdmiralName} ({mem.Doctrine}): {order} — {reason} [{learnStats}]", BattleLogType.Info);
            }
        }

        private EngineState BuildState(Entity avatar, int myFleetId, ref Transform t, ref RigidBody rb, ref Health h)
        {
            // Get Velocity from Physics System
            Vector3 velocity = Vector3.Zero;
            if (rb.IsCreated)
            {
                velocity = _physics.GetLinearVelocity(rb.Handle);
            }

            var state = new EngineState
            {
                FrameCount = 0, 
                DeltaTime = 0.1f,
                MyPlayerId = myFleetId,
                Player = new AgentState
                {
                    Id = avatar.Id,
                    Position = t.Position,
                    Velocity = velocity,
                    Rotation = t.Rotation.ToString(),
                    Health = h.Current,
                    IsAlive = h.Current > 0
                }
            };

            // Add Enemies
            var query = new QueryDescription().WithAll<ShipComponent, Transform, RigidBody, Health>();
            _world.Query(in query, (Entity e, ref ShipComponent ship, ref Transform et, ref RigidBody erb, ref Health eh) => 
            {
                if (e.Id == avatar.Id) return; 

                Vector3 eVel = Vector3.Zero;
                if (erb.IsCreated) eVel = _physics.GetLinearVelocity(erb.Handle);

                var enemyState = new AgentState
                {
                    Id = e.Id,
                    Position = et.Position,
                    Velocity = eVel,
                    Rotation = et.Rotation.ToString(),
                    Health = eh.Current,
                    IsAlive = eh.Current > 0
                };

                state.Enemies.Add(enemyState);
            });

            return state;
        }
    }
}
