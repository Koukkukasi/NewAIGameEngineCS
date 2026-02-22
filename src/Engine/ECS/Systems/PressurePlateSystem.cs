using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class PressurePlateSystem : ISystem
    {
        private World _world;
        private Engine.Services.AudioService _audio;
        private static HashSet<int> _activeTriggers = new();
        private QueryDescription _plateQuery = new QueryDescription().WithAll<Transform, PressurePlate, MeshRenderer>();
        private QueryDescription _playerQuery = new QueryDescription().WithAll<Transform, Player>();

        public PressurePlateSystem(World world, Engine.Services.AudioService audio)
        {
            _world = world;
            _audio = audio;
        }

        public void Update(float dt)
        {
            _activeTriggers.Clear();

            // 1. COLLECT ENTITY POSITIONS (Players & Enemies can press plates)
            var triggerPos = new List<Vector3>();
            _world.Query(in _playerQuery, (ref Transform t) => triggerPos.Add(t.Position));
            _world.Query(new QueryDescription().WithAll<Transform, Enemy>(), (ref Transform t) => triggerPos.Add(t.Position));

            // 2. PROCESS PLATES
            _world.Query(in _plateQuery, (Entity e, ref Transform t, ref PressurePlate plate, ref MeshRenderer mr) =>
            {
                bool isPressed = false;
                foreach (var p in triggerPos)
                {
                    if (Vector3.Distance(t.Position, p) < plate.Radius)
                    {
                        isPressed = true;
                        break;
                    }
                }

                if (isPressed && !plate.IsPressed)
                {
                    _audio.PlaySound("click", volume: 0.6f, position: t.Position);
                }
                
                plate.IsPressed = isPressed;
                if (isPressed)
                {
                    _activeTriggers.Add(plate.TriggerId);
                    mr.Color = new Vector4(0, 1, 0, 1); // Green when pressed 🟢
                }
                else
                {
                    mr.Color = new Vector4(1, 1, 0, 1); // Yellow when idle 🟡
                }
            });
        }

        public static bool IsTriggerActive(int id)
        {
            return _activeTriggers.Contains(id);
        }
    }
}
