using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.Services;

namespace Engine.ECS.Systems;

/// <summary>
/// Handles initial pickup spawning and pickup collection logic.
/// Extracted from GameLogicSystem to reduce monolith complexity.
/// </summary>
public class PickupSpawnSystem : ISystem
{
    private readonly World _world;
    private bool _pickupsSpawned;

    public PickupSpawnSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        // Skip when auto-respawn is disabled (e.g., Tank/Maritime mode)
        if (GameEngine.Instance == null || GameEngine.Instance.DisableAutoRespawn) return;

        if (!_pickupsSpawned)
        {
            SpawnPickups();
            _pickupsSpawned = true;
        }
    }

    private void SpawnPickups()
    {
        Console.WriteLine("[PickupSpawn] Spawning Collectibles...");
        float mapW = MapCreator.Width * MapCreator.TileSize;
        float mapH = MapCreator.Height * MapCreator.TileSize;

        for (int i = 0; i < 8; i++)
        {
            float rx = (float)Random.Shared.NextDouble() * (mapW - 40f) + 20f;
            float rz = (float)Random.Shared.NextDouble() * (mapH - 40f) + 20f;
            var pos = new Vector3(rx, 2, rz);

            if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y) || !float.IsFinite(pos.Z)) continue;

            _world.Create(
                new Transform(pos) { Scale = Vector3.One },
                new MeshRenderer("cube") { Color = new Vector4(0, 1, 1, 1) },
                new HealthPack(50.0f, 15.0f),
                new Floating(pos.Y)
            );
        }
    }

    /// <summary>
    /// Reset state for a new round — allows pickups to be spawned again.
    /// </summary>
    public void ResetRound()
    {
        _pickupsSpawned = false;
        Console.WriteLine("[PickupSpawn] State Reset for New Round 🚀");
    }
}
