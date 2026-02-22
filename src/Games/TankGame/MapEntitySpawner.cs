// ═══════════════════════════════════════════════════════════════
// Map Entity Spawner — Phase 63
// Converts AdvancedMapGenerator output into game-ready ECS entities.
// Spawns terrain grid, POI buildings, road segments, vegetation, and tanks.
// Uses the same component patterns as Program.cs (MeshRenderer, TankComponent, etc.)
// ═══════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Engine.WorldGen;
using Shared.Components;

namespace TankGame;

/// <summary>
/// Converts a GeneratedMap into ECS entities for the TankGame.
/// </summary>
public static class MapEntitySpawner
{
    // ─── Tank type→Model name mapping (matches GetModelName in Program) ───
    private static string GetModelBaseName(TankType t) => t switch
    {
        TankType.TigerI => "tiger1",
        TankType.PanzerIV => "panzer4",
        TankType.Panther => "panther",
        TankType.PanzerIII => "panzer3",
        TankType.StuGIII => "stug3",
        TankType.Sherman => "sherman",
        TankType.T34_85 => "t34_85",
        TankType.Churchill => "churchill",
        TankType.Firefly => "firefly",
        TankType.Cromwell => "cromwell",
        _ => "panzer4"
    };

    /// <summary>
    /// Spawn all map features from a GeneratedMap.
    /// Returns total entity count.
    /// </summary>
    public static int SpawnAll(World world, GeneratedMap map)
    {
        int count = 0;
        count += SpawnTerrain(world, map);
        count += SpawnPOIs(world, map);
        count += SpawnRoads(world, map);
        count += SpawnVegetation(world, map);
        count += SpawnCombatUnits(world, map);
        Console.WriteLine($"[MAP_SPAWN] Total: {count} entities from generated map");
        return count;
    }

    /// <summary>Spawn terrain as colored grid tiles following heightmap.</summary>
    public static int SpawnTerrain(World world, GeneratedMap map)
    {
        int count = 0;
        int step = Math.Max(1, map.Settings.Width / 100); // ~100x100 grid tiles

        for (int gx = 0; gx < map.Settings.Width; gx += step)
        {
            for (int gz = 0; gz < map.Settings.Height; gz += step)
            {
                float wx = (gx - map.Settings.Width / 2f) * map.Settings.TileSize;
                float wz = (gz - map.Settings.Height / 2f) * map.Settings.TileSize;
                float height = map.HeightMap[gx, gz];

                // Biome color
                var biome = map.BiomeMap[gx, gz];
                var tile = map.TileMap[gx, gz];
                Vector4 color = tile switch
                {
                    TerrainTile.Water => new Vector4(0.15f, 0.25f, 0.5f, 1f),
                    TerrainTile.Road => new Vector4(0.4f, 0.35f, 0.28f, 1f),
                    TerrainTile.Rock => new Vector4(0.45f, 0.42f, 0.38f, 1f),
                    TerrainTile.Sand => new Vector4(0.65f, 0.58f, 0.35f, 1f),
                    TerrainTile.Mud => new Vector4(0.35f, 0.30f, 0.20f, 1f),
                    TerrainTile.Forest => new Vector4(0.15f, 0.35f, 0.12f, 1f),
                    TerrainTile.Dirt => new Vector4(0.50f, 0.42f, 0.25f, 1f),
                    _ => new Vector4(0.25f, 0.45f, 0.15f, 1f), // Grass
                };

                float tileW = map.Settings.TileSize * step;
                world.Create(
                    new Transform(new Vector3(wx, height, wz)) { Scale = new Vector3(tileW, 0.5f, tileW) },
                    new MeshRenderer("cube") { Color = color }
                );
                count++;
            }
        }

        // Sun
        world.Create(
            new Transform(new Vector3(2000, 5000, -1000)) { Scale = new Vector3(500) },
            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.95f, 0.6f, 1.0f), ShaderId = "unlit" }
        );
        count++;

        Console.WriteLine($"[MAP_SPAWN] Terrain: {count} tiles + sun");
        return count;
    }

    /// <summary>Spawn POI buildings as MeshRenderer entities.</summary>
    public static int SpawnPOIs(World world, GeneratedMap map)
    {
        int count = 0;
        var rng = new Random(map.Settings.Seed + 100);

        string GetPOIModel(POIType type) => type switch
        {
            POIType.Village => "Assets/Models/env_village_house.glb",
            POIType.Farm => "Assets/Models/env_village_house.glb",
            POIType.Crossroads => "Assets/Models/env_road_intersection.glb",
            POIType.Bridge => "Assets/Models/env_bridge_stone.glb",
            POIType.Fortification => "Assets/Models/env_pillbox.glb",
            POIType.Church => "Assets/Models/env_church_ruin.glb",
            POIType.Windmill => "Assets/Models/env_windmill.glb",
            POIType.Ruin => "Assets/Models/env_church_ruin.glb",
            _ => "Assets/Models/env_village_house.glb"
        };

        foreach (var poi in map.POIs)
        {
            float worldX = poi.Position.X * map.Settings.TileSize;
            float worldZ = poi.Position.Y * map.Settings.TileSize;
            int gx = Math.Clamp((int)poi.Position.X, 0, map.Settings.Width - 1);
            int gz = Math.Clamp((int)poi.Position.Y, 0, map.Settings.Height - 1);
            float height = map.HeightMap[gx, gz];

            string model = GetPOIModel(poi.Type);

            world.Create(
                new Transform(new Vector3(worldX, height, worldZ))
                {
                    Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, poi.Rotation * MathF.PI / 180f),
                    Scale = new Vector3(10, 10, 10)
                },
                new MeshRenderer(model) { Color = Vector4.One }
            );
            count++;

            // Village/Farm scatter
            if (poi.Type == POIType.Village || poi.Type == POIType.Farm)
            {
                int extras = rng.Next(2, 5);
                for (int i = 0; i < extras; i++)
                {
                    float ox = (rng.NextSingle() - 0.5f) * poi.Radius * map.Settings.TileSize;
                    float oz = (rng.NextSingle() - 0.5f) * poi.Radius * map.Settings.TileSize;
                    int bx = Math.Clamp((int)((worldX + ox) / map.Settings.TileSize + map.Settings.Width / 2f), 0, map.Settings.Width - 1);
                    int bz = Math.Clamp((int)((worldZ + oz) / map.Settings.TileSize + map.Settings.Height / 2f), 0, map.Settings.Height - 1);
                    float bh = map.HeightMap[bx, bz];
                    float sc = 8f + rng.NextSingle() * 4f;

                    world.Create(
                        new Transform(new Vector3(worldX + ox, bh, worldZ + oz))
                        {
                            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rng.NextSingle() * MathF.PI * 2),
                            Scale = new Vector3(sc, sc, sc)
                        },
                        new MeshRenderer("Assets/Models/env_village_house.glb") { Color = Vector4.One }
                    );
                    count++;
                }
            }
        }

        Console.WriteLine($"[MAP_SPAWN] POIs: {count} buildings");
        return count;
    }

    /// <summary>Spawn road segments along generated paths.</summary>
    public static int SpawnRoads(World world, GeneratedMap map)
    {
        int count = 0;
        int step = 3;

        foreach (var road in map.Roads)
        {
            for (int i = 0; i < road.Path.Count; i += step)
            {
                var pt = road.Path[i];
                float worldX = pt.X * map.Settings.TileSize;
                float worldZ = pt.Y * map.Settings.TileSize;
                int gx = Math.Clamp((int)pt.X, 0, map.Settings.Width - 1);
                int gz = Math.Clamp((int)pt.Y, 0, map.Settings.Height - 1);
                float height = map.HeightMap[gx, gz];

                float rot = 0;
                if (i + step < road.Path.Count)
                {
                    var next = road.Path[Math.Min(i + step, road.Path.Count - 1)];
                    float dx = (next.X - pt.X);
                    float dz = (next.Y - pt.Y);
                    rot = MathF.Atan2(dx, dz);
                }

                float roadW = road.Width * map.Settings.TileSize;
                world.Create(
                    new Transform(new Vector3(worldX, height + 0.15f, worldZ))
                    {
                        Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rot),
                        Scale = new Vector3(roadW, 0.2f, map.Settings.TileSize * step)
                    },
                    new MeshRenderer("cube") { Color = new Vector4(0.4f, 0.35f, 0.28f, 1f) }
                );
                count++;
            }
        }

        Console.WriteLine($"[MAP_SPAWN] Roads: {count} segments");
        return count;
    }

    /// <summary>Spawn trees and rock entities.</summary>
    public static int SpawnVegetation(World world, GeneratedMap map)
    {
        int count = 0;
        var rng = new Random(map.Settings.Seed + 200);

        foreach (var tree in map.Trees)
        {
            float worldX = tree.Position.X * map.Settings.TileSize;
            float worldZ = tree.Position.Y * map.Settings.TileSize;
            int gx = Math.Clamp((int)tree.Position.X, 0, map.Settings.Width - 1);
            int gz = Math.Clamp((int)tree.Position.Y, 0, map.Settings.Height - 1);
            float height = map.HeightMap[gx, gz];

            string model = !string.IsNullOrEmpty(tree.Model)
                ? $"Assets/Models/env_{tree.Model}.glb"
                : "Assets/Models/env_tree_oak.glb";

            Vector4 treeColor = new Vector4(0.2f, 0.5f + rng.NextSingle() * 0.2f, 0.15f, 1f);

            world.Create(
                new Transform(new Vector3(worldX, height, worldZ))
                {
                    Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, tree.Rotation),
                    Scale = new Vector3(tree.Scale * 2f)
                },
                new MeshRenderer(model) { Color = treeColor }
            );
            count++;
        }

        foreach (var rockPos in map.RockPositions)
        {
            float worldX = rockPos.X * map.Settings.TileSize;
            float worldZ = rockPos.Y * map.Settings.TileSize;
            int gx = Math.Clamp((int)rockPos.X, 0, map.Settings.Width - 1);
            int gz = Math.Clamp((int)rockPos.Y, 0, map.Settings.Height - 1);
            float height = map.HeightMap[gx, gz];
            float scale = 2f + rng.NextSingle() * 3f;

            world.Create(
                new Transform(new Vector3(worldX, height, worldZ))
                {
                    Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rng.NextSingle() * MathF.PI * 2),
                    Scale = new Vector3(scale)
                },
                new MeshRenderer("Assets/Models/env_boulder.glb")
                {
                    Color = new Vector4(0.45f, 0.42f, 0.38f, 1f)
                }
            );
            count++;
        }

        Console.WriteLine($"[MAP_SPAWN] Vegetation: {map.Trees.Count} trees, {map.RockPositions.Count} rocks");
        return count;
    }

    /// <summary>Spawn tank platoons using TankComponent.Create + full ECS pattern from Program.cs.</summary>
    public static int SpawnCombatUnits(World world, GeneratedMap map)
    {
        int count = 0;
        var rng = new Random(map.Settings.Seed + 300);

        TankType[] axisTankTypes = { TankType.TigerI, TankType.Panther, TankType.PanzerIV, TankType.StuGIII, TankType.PanzerIII };
        TankType[] alliedTankTypes = { TankType.Sherman, TankType.T34_85, TankType.Churchill, TankType.Firefly, TankType.Cromwell };

        int platoonIdCounter = 1;

        foreach (var zone in map.SpawnZones)
        {
            bool isAxis = zone.Faction == "Axis";
            var faction = isAxis ? FactionType.Red : FactionType.Blue;
            var tankTypes = isAxis ? axisTankTypes : alliedTankTypes;

            Vector4 baseColor = isAxis
                ? new Vector4(0.55f, 0.52f, 0.40f, 1.0f)
                : new Vector4(0.35f, 0.45f, 0.30f, 1.0f);

            int numTanks = 4 + rng.Next(3);
            float spacing = 25f;
            int platoonId = platoonIdCounter++;

            for (int i = 0; i < numTanks; i++)
            {
                TankType type = tankTypes[rng.Next(tankTypes.Length)];

                // Position from spawn points
                float baseX, baseZ;
                if (zone.SpawnPoints != null && zone.SpawnPoints.Count > 0)
                {
                    var sp = zone.SpawnPoints[i % zone.SpawnPoints.Count];
                    baseX = sp.X * map.Settings.TileSize;
                    baseZ = sp.Y * map.Settings.TileSize;
                }
                else
                {
                    baseX = zone.Center.X * map.Settings.TileSize;
                    baseZ = zone.Center.Y * map.Settings.TileSize;
                }

                float wx = baseX + (rng.NextSingle() - 0.5f) * spacing;
                float wz = baseZ + (rng.NextSingle() - 0.5f) * spacing;
                int gx = Math.Clamp((int)((wx / map.Settings.TileSize) + map.Settings.Width / 2f), 0, map.Settings.Width - 1);
                int gz = Math.Clamp((int)((wz / map.Settings.TileSize) + map.Settings.Height / 2f), 0, map.Settings.Height - 1);
                float height = map.HeightMap[gx, gz];

                // Face center
                float facing = isAxis ? 0f : MathF.PI;

                string meshId = $"Assets/Models/tank_{GetModelBaseName(type)}_hull.glb";

                var tank = TankComponent.Create(type);
                tank.PlatoonId = platoonId;

                float advanceZ = isAxis ? 300f : -300f;

                var entity = world.Create(
                    new Transform(new Vector3(wx, height, wz))
                    {
                        Scale = Vector3.One,
                        Rotation = Quaternion.CreateFromYawPitchRoll(facing, 0, 0)
                    },
                    new MeshRenderer(meshId) { Color = baseColor },
                    new RigidBody(BodyType.Kinematic) { Mass = 30000f },
                    new Collider(ColliderType.Box, new Vector3(4f, 3f, 8f)),
                    new Health(tank.ArmorFront + 100f),
                    tank,
                    new Faction(faction),
                    new AIBehavior
                    {
                        IsInFormation = true,
                        HasFormationTarget = true,
                        FormationTarget = new Vector3(wx, height, wz + advanceZ)
                    },
                    new Weapon(WeaponType.HeavyCannon, tank.GunRange, tank.GunDamage, tank.ReloadTime, 250f)
                );
                count++;
            }
        }

        Console.WriteLine($"[MAP_SPAWN] Combat units: {count} tanks from {map.SpawnZones.Count} zones");
        return count;
    }
}
