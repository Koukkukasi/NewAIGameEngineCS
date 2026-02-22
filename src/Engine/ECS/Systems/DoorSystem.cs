using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class DoorSystem : ISystem
    {
        private World _world;
        private PhysicsSystem _physics;
        private QueryDescription _doorQuery = new QueryDescription().WithAll<Transform, Door>();
        private QueryDescription _playerQuery = new QueryDescription().WithAll<Transform, Player>();
        private Random _rnd = new Random();

        public DoorSystem(World world, PhysicsSystem physics)
        {
            _world = world;
            _physics = physics;
        }

        public void Update(float dt)
        {
            // ... (Dormant Logic omitted/same) ...
            // 0. PROCESS DORMANT TIMERS (Staggered Awakening) ⏳
            var dormantQuery = new QueryDescription().WithAll<Transform, Dormant>();
            float deltaTime = dt; // Capture for lambda
            _world.Query(in dormantQuery, (Entity e, ref Transform dormT, ref Dormant dormant) => {
                if (dormant.VisualState == DormantVisualState.Waking)
                {
                    dormant.WakeTimer -= deltaTime;
                    if (dormant.WakeTimer <= 0)
                    {
                        dormant.IsAwake = true;
                        dormant.VisualState = DormantVisualState.Awake;
                        Console.WriteLine($"[Dormant] Entity {e.Id} AWAKENED! 👁️");
                    }
                }
            });

            // 1. COLLECT ENTITY POSITIONS (Players & Enemies can open doors) 🛡️🛰️
            var triggerPos = new System.Collections.Generic.List<Vector3>();
            _world.Query(in _playerQuery, (ref Transform t) => triggerPos.Add(t.Position));
            _world.Query(new QueryDescription().WithAll<Transform, Enemy>(), (ref Transform t) => triggerPos.Add(t.Position));

            // 2. PROCESS DOORS
            _world.Query(in _doorQuery, (Entity e, ref Transform t, ref Door door) => 
            {
                bool doorShouldOpen = false;

                if (door.RequiredTriggerId > 0)
                {
                    // 🔘 SWITCH-BASED LOGIC
                    doorShouldOpen = PressurePlateSystem.IsTriggerActive(door.RequiredTriggerId);
                }
                else
                {
                    // 🛰️ PROXIMITY-BASED LOGIC (Legacy)
                    foreach (var p in triggerPos)
                    {
                        if (Vector3.Distance(t.Position, p) < door.Proximity)
                        {
                            doorShouldOpen = true;
                            break;
                        }
                    }
                }

                // --- 🛡️ DOOR CLEARANCE CHECK (Safety Sensor) ---
                if (!doorShouldOpen && door.OpenProgress > 0.05f) 
                {
                    foreach (var p in triggerPos)
                    {
                        if (Vector3.Distance(t.Position, p) < 3.5f)
                        {
                            doorShouldOpen = true;
                            break;
                        }
                    }
                }

                bool wasOpen = door.IsOpen;
                door.IsOpen = doorShouldOpen;

                // --- 🛡️ ROOM-AWARE STAGGERED WAKEUP PULSE ---
                if (door.IsOpen && !wasOpen) // Only on door OPENING transition
                {
                    var doorPos = t.Position;
                    float tileSize = Engine.Services.MapCreator.TileSize;
                    // ... (Room logic same) ...
                    int doorRoomId = (int)(doorPos.X / tileSize) * 1000 + (int)(doorPos.Z / tileSize);
                    int wakeCount = 0;
                    _world.Query(in dormantQuery, (Entity de, ref Transform dormT, ref Dormant dormant) => {
                         if (dormant.IsAwake || dormant.VisualState != DormantVisualState.Sleeping) return;
                         bool sameRoom = (dormant.RoomId == doorRoomId) || (dormant.RoomId == -1);
                         if (Vector3.Distance(doorPos, dormT.Position) < 25.0f || sameRoom) {
                             dormant.WakeDelay = (float)_rnd.NextDouble() * 1.5f;
                             dormant.WakeTimer = dormant.WakeDelay;
                             dormant.VisualState = DormantVisualState.Waking;
                             wakeCount++;
                         }
                    });
                    if (wakeCount > 0) Console.WriteLine($"[Door] Opened at Room {doorRoomId} - {wakeCount} enemies WAKING! 🚨");
                }

                // --- 🚪 INSTANT DOOR ANIMATION (Anti-Stuck) ---
                float targetProgress = door.IsOpen ? 1.0f : 0.0f;
                door.OpenProgress = targetProgress;

                float targetY = door.BaseY - (door.Reach * door.OpenProgress);
                t.Position = new Vector3(t.Position.X, targetY, t.Position.Z);

                // CRITICAL: SYNC PHYSICS BODY 🛡️🚫
                if (_world.Has<RigidBody>(e))
                {
                    var rb = _world.Get<RigidBody>(e);
                    if (rb.IsCreated && _physics.BodyExists(rb.Handle))
                    {
                        _physics.SetPose(rb.Handle, t.Position, t.Rotation);
                    }
                }
            });
        }
    }
}
