using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems
{
    public class LootSystem : ISystem
    {
        private World _world;
        private Engine.Services.AudioService _audio;
        private float _totalTime = 0;
        private Random _rnd = new Random();

        public LootSystem(World world, Engine.Services.AudioService audio)
        {
            _world = world;
            _audio = audio;
        }

        public void Update(float dt)
        {
            _totalTime += dt;
            // Collection logic moved to PickupSystem.cs for unified handling 🛡️
        }

        public void SpawnLootCrate(Vector3 position, LootType type, float value = 1.0f)
        {
            Vector4 color = type switch
            {
                LootType.WeaponUpgrade => new Vector4(1, 0.8f, 0, 1), // Gold 🟡
                LootType.ExperienceBoost => new Vector4(0.8f, 0, 1, 1), // Purple 🟣
                LootType.HealthExpansion => new Vector4(0, 1, 0.5f, 1), // Teal 🟢
                _ => new Vector4(1, 1, 1, 1)
            };

            _world.Create(
                new Transform(position) { Scale = new Vector3(1.5f) },
                new MeshRenderer("cube") { Color = color },
                new Loot(type, value),
                new Floating(position.Y, 0.4f, 2.5f, 1.5f), // Bobbing and rotating 💎✨
                new Lifetime(30.0f) // Crates expire if not picked up
            );
        }
    }
}
