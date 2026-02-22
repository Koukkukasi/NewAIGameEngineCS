// ═══════════════════════════════════════════════════════════════
// Advanced Map Generator — Phase 59
// Procedural world generation with biomes, roads, rivers,
// points of interest, and balanced spawn placement.
// ═══════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Engine.Services;

namespace Engine.WorldGen;

// ─────────────────────────────────────────────────
// Enums
// ─────────────────────────────────────────────────

public enum BiomeType { Grassland, Forest, Urban, Marsh, Farm, Hill }
public enum POIType { Village, Farm, Crossroads, Bridge, Fortification, Church, Windmill, Ruin }
public enum TerrainTile { Grass, Dirt, Road, Water, Rock, Sand, Mud, Forest }

// ─────────────────────────────────────────────────
// Data Structures
// ─────────────────────────────────────────────────

public struct MapSettings
{
    public int Width { get; set; }              // Grid width
    public int Height { get; set; }             // Grid height
    public float TileSize { get; set; }         // World units per tile
    public int Seed { get; set; }
    public float HeightScale { get; set; }      // Max terrain elevation
    public float WaterLevel { get; set; }       // Water surface height
    public int NumRoads { get; set; }           // Major road count
    public int NumRivers { get; set; }          // River count
    public int NumPOIs { get; set; }            // Point-of-interest count
    public float TreeDensity { get; set; }      // Trees per tile (0-1)
    public float RockDensity { get; set; }      // Rocks per tile (0-1)

    public static MapSettings Default => new()
    {
        Width = 256,
        Height = 256,
        TileSize = 4f,
        Seed = 42,
        HeightScale = 30f,
        WaterLevel = 2f,
        NumRoads = 3,
        NumRivers = 2,
        NumPOIs = 8,
        TreeDensity = 0.15f,
        RockDensity = 0.03f,
    };

    public static MapSettings SmallBattle => new()
    {
        Width = 128,
        Height = 128,
        TileSize = 5f,
        Seed = 12345,
        HeightScale = 20f,
        WaterLevel = 1.5f,
        NumRoads = 2,
        NumRivers = 1,
        NumPOIs = 5,
        TreeDensity = 0.12f,
        RockDensity = 0.02f,
    };

    public static MapSettings LargeBattle => new()
    {
        Width = 512,
        Height = 512,
        TileSize = 4f,
        Seed = 99999,
        HeightScale = 40f,
        WaterLevel = 3f,
        NumRoads = 5,
        NumRivers = 3,
        NumPOIs = 15,
        TreeDensity = 0.18f,
        RockDensity = 0.04f,
    };
}

public struct PointOfInterest
{
    public POIType Type { get; set; }
    public Vector2 Position { get; set; }       // Grid coords
    public float Radius { get; set; }           // Influence radius
    public string Name { get; set; }
    public float Rotation { get; set; }         // Degrees
}

public struct RoadSegment
{
    public Vector2 Start { get; set; }
    public Vector2 End { get; set; }
    public float Width { get; set; }            // In tiles
    public List<Vector2> Path { get; set; }     // A* path points
}

public struct RiverSegment
{
    public Vector2 Source { get; set; }
    public List<Vector2> Path { get; set; }
    public float Width { get; set; }
}

public struct SpawnZone
{
    public string Faction { get; set; }
    public Vector2 Center { get; set; }
    public float Radius { get; set; }
    public List<Vector2> SpawnPoints { get; set; }
}

public struct TreePlacement
{
    public Vector2 Position { get; set; }
    public float Scale { get; set; }
    public float Rotation { get; set; }
    public string Model { get; set; }           // "tree_oak" or "tree_pine"
}

// ─────────────────────────────────────────────────
// Generated Map Data
// ─────────────────────────────────────────────────

public class GeneratedMap
{
    public MapSettings Settings { get; set; }
    public float[,] HeightMap { get; set; } = null!;
    public BiomeType[,] BiomeMap { get; set; } = null!;
    public TerrainTile[,] TileMap { get; set; } = null!;
    public List<PointOfInterest> POIs { get; set; } = new();
    public List<RoadSegment> Roads { get; set; } = new();
    public List<RiverSegment> Rivers { get; set; } = new();
    public List<SpawnZone> SpawnZones { get; set; } = new();
    public List<TreePlacement> Trees { get; set; } = new();
    public List<Vector2> RockPositions { get; set; } = new();

    /// <summary>Get height at world position.</summary>
    public float GetHeightAt(float worldX, float worldZ)
    {
        float gx = worldX / Settings.TileSize;
        float gz = worldZ / Settings.TileSize;
        int x0 = Math.Clamp((int)gx, 0, Settings.Width - 2);
        int z0 = Math.Clamp((int)gz, 0, Settings.Height - 2);
        float fx = gx - x0, fz = gz - z0;

        float h00 = HeightMap[x0, z0];
        float h10 = HeightMap[x0 + 1, z0];
        float h01 = HeightMap[x0, z0 + 1];
        float h11 = HeightMap[x0 + 1, z0 + 1];

        // Bilinear interpolation
        return h00 * (1 - fx) * (1 - fz) + h10 * fx * (1 - fz) +
               h01 * (1 - fx) * fz + h11 * fx * fz;
    }

    /// <summary>Get world-space center of the map.</summary>
    public Vector3 WorldCenter => new(
        Settings.Width * Settings.TileSize * 0.5f,
        0,
        Settings.Height * Settings.TileSize * 0.5f);

    public float WorldWidth => Settings.Width * Settings.TileSize;
    public float WorldDepth => Settings.Height * Settings.TileSize;

    /// <summary>Export map data to JSON for map editor interop.</summary>
    public string ToJson()
    {
        var data = new
        {
            settings = Settings,
            pois = POIs.Select(p => new { type = p.Type.ToString(), x = p.Position.X, z = p.Position.Y, radius = p.Radius, name = p.Name, rotation = p.Rotation }),
            roads = Roads.Select(r => new { start = new { x = r.Start.X, z = r.Start.Y }, end = new { x = r.End.X, z = r.End.Y }, width = r.Width, path = r.Path.Select(p => new { x = p.X, z = p.Y }) }),
            rivers = Rivers.Select(r => new { source = new { x = r.Source.X, z = r.Source.Y }, width = r.Width, path = r.Path.Select(p => new { x = p.X, z = p.Y }) }),
            spawns = SpawnZones.Select(s => new { faction = s.Faction, cx = s.Center.X, cz = s.Center.Y, radius = s.Radius }),
            treesCount = Trees.Count,
            rocksCount = RockPositions.Count,
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
    }
}

// ─────────────────────────────────────────────────
// Map Generator
// ─────────────────────────────────────────────────

public static class AdvancedMapGenerator
{
    private static Random _rng = null!;

    /// <summary>Generate a complete map from settings.</summary>
    public static GeneratedMap Generate(MapSettings settings)
    {
        _rng = new Random(settings.Seed);
        var map = new GeneratedMap { Settings = settings };

        Console.WriteLine($"[MAP_GEN] Generating {settings.Width}x{settings.Height} map (seed={settings.Seed})...");

        // 1. Heightmap
        map.HeightMap = GenerateHeightmap(settings);
        Console.WriteLine("[MAP_GEN]  ✓ Heightmap generated");

        // 2. Hydraulic erosion
        ApplyErosion(map.HeightMap, settings, iterations: 5000);
        Console.WriteLine("[MAP_GEN]  ✓ Erosion applied");

        // 3. Biome classification
        map.BiomeMap = ClassifyBiomes(map.HeightMap, settings);
        Console.WriteLine("[MAP_GEN]  ✓ Biomes classified");

        // 4. Points of interest
        map.POIs = PlacePOIs(map, settings);
        Console.WriteLine($"[MAP_GEN]  ✓ {map.POIs.Count} POIs placed");

        // 5. Road network
        map.Roads = GenerateRoads(map, settings);
        Console.WriteLine($"[MAP_GEN]  ✓ {map.Roads.Count} roads generated");

        // 6. Rivers
        map.Rivers = GenerateRivers(map, settings);
        Console.WriteLine($"[MAP_GEN]  ✓ {map.Rivers.Count} rivers generated");

        // 7. Terrain tile classification
        map.TileMap = ClassifyTiles(map, settings);
        Console.WriteLine("[MAP_GEN]  ✓ Terrain tiles classified");

        // 8. Vegetation
        map.Trees = PlaceTrees(map, settings);
        map.RockPositions = PlaceRocks(map, settings);
        Console.WriteLine($"[MAP_GEN]  ✓ {map.Trees.Count} trees, {map.RockPositions.Count} rocks placed");

        // 9. Spawn zones
        map.SpawnZones = GenerateSpawnZones(map, settings);
        Console.WriteLine($"[MAP_GEN]  ✓ {map.SpawnZones.Count} spawn zones");

        Console.WriteLine("[MAP_GEN] Map generation complete!");
        return map;
    }

    // ═══════════════════════════════════════════════
    // HEIGHTMAP GENERATION
    // ═══════════════════════════════════════════════

    private static float[,] GenerateHeightmap(MapSettings s)
    {
        var heights = new float[s.Width, s.Height];
        float offsetX = _rng.NextSingle() * 1000f;
        float offsetY = _rng.NextSingle() * 1000f;

        for (int x = 0; x < s.Width; x++)
        {
            for (int z = 0; z < s.Height; z++)
            {
                // Multi-octave Perlin noise
                float h = 0;
                float freq = 0.008f, amp = 1f, totalAmp = 0f;
                for (int oct = 0; oct < 6; oct++)
                {
                    h += Noise.Perlin2D((x + offsetX) * freq, (z + offsetY) * freq) * amp;
                    totalAmp += amp;
                    freq *= 2.1f;
                    amp *= 0.45f;
                }
                h /= totalAmp;

                // Ridge noise for interesting terrain features
                float ridge = 1f - MathF.Abs(Noise.Perlin2D(
                    (x + offsetX + 500) * 0.005f,
                    (z + offsetY + 500) * 0.005f));
                ridge = ridge * ridge; // Sharpen ridges
                h = h * 0.7f + ridge * 0.3f;

                // Edge falloff — prevent cliffs at map edges
                float edgeX = MathF.Min((float)x / 20f, (float)(s.Width - 1 - x) / 20f);
                float edgeZ = MathF.Min((float)z / 20f, (float)(s.Height - 1 - z) / 20f);
                float edge = MathF.Min(1f, MathF.Min(edgeX, edgeZ));

                heights[x, z] = (h * 0.5f + 0.5f) * s.HeightScale * edge;
            }
        }

        // Flatten center zone for main battle area
        float cx = s.Width / 2f, cz = s.Height / 2f;
        float flatRadius = MathF.Min(s.Width, s.Height) * 0.15f;
        for (int x = 0; x < s.Width; x++)
        {
            for (int z = 0; z < s.Height; z++)
            {
                float dx = x - cx, dz = z - cz;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                if (dist < flatRadius * 2f)
                {
                    float blend = MathF.Max(0, 1f - dist / (flatRadius * 2f));
                    blend = blend * blend; // Smooth falloff
                    float avgH = s.HeightScale * 0.3f;
                    heights[x, z] = heights[x, z] * (1f - blend * 0.6f) + avgH * blend * 0.6f;
                }
            }
        }

        return heights;
    }

    // ═══════════════════════════════════════════════
    // HYDRAULIC EROSION (Simplified)
    // ═══════════════════════════════════════════════

    private static void ApplyErosion(float[,] heights, MapSettings s, int iterations)
    {
        int w = s.Width, h = s.Height;
        float depositRate = 0.3f, erodeRate = 0.3f, evapRate = 0.01f;
        float gravity = 4f;

        for (int iter = 0; iter < iterations; iter++)
        {
            // Drop a raindrop at random position
            float px = _rng.NextSingle() * (w - 2) + 1;
            float pz = _rng.NextSingle() * (h - 2) + 1;
            float dirX = 0, dirZ = 0;
            float speed = 1f, water = 1f, sediment = 0f;

            for (int step = 0; step < 64; step++)
            {
                int ix = (int)px, iz = (int)pz;
                if (ix < 1 || ix >= w - 1 || iz < 1 || iz >= h - 1) break;

                // Compute gradient
                float gx = heights[ix + 1, iz] - heights[ix - 1, iz];
                float gz = heights[ix, iz + 1] - heights[ix, iz - 1];

                dirX = dirX * 0.5f - gx * 0.5f;
                dirZ = dirZ * 0.5f - gz * 0.5f;

                float len = MathF.Sqrt(dirX * dirX + dirZ * dirZ);
                if (len < 0.001f) break;
                dirX /= len; dirZ /= len;

                float newPx = px + dirX;
                float newPz = pz + dirZ;

                int nx = (int)newPx, nz = (int)newPz;
                if (nx < 1 || nx >= w - 1 || nz < 1 || nz >= h - 1) break;

                float heightDiff = heights[nx, nz] - heights[ix, iz];
                float capacity = MathF.Max(-heightDiff, 0.01f) * speed * water * gravity;

                if (sediment > capacity)
                {
                    float deposit = (sediment - capacity) * depositRate;
                    heights[ix, iz] += deposit;
                    sediment -= deposit;
                }
                else
                {
                    float erode = MathF.Min((capacity - sediment) * erodeRate, -heightDiff);
                    erode = MathF.Max(erode, 0);
                    heights[ix, iz] -= erode;
                    sediment += erode;
                }

                speed = MathF.Sqrt(MathF.Max(0, speed * speed + heightDiff * gravity));
                water *= (1f - evapRate);
                px = newPx; pz = newPz;
            }
        }
    }

    // ═══════════════════════════════════════════════
    // BIOME CLASSIFICATION
    // ═══════════════════════════════════════════════

    private static BiomeType[,] ClassifyBiomes(float[,] heights, MapSettings s)
    {
        var biomes = new BiomeType[s.Width, s.Height];
        float moistureOffsetX = _rng.NextSingle() * 1000f;
        float moistureOffsetZ = _rng.NextSingle() * 1000f;

        for (int x = 0; x < s.Width; x++)
        {
            for (int z = 0; z < s.Height; z++)
            {
                float h = heights[x, z];
                float moisture = (Noise.Perlin2D(
                    (x + moistureOffsetX) * 0.012f,
                    (z + moistureOffsetZ) * 0.012f) + 1f) * 0.5f;

                float normalized = h / s.HeightScale;

                if (h < s.WaterLevel * 1.2f)
                    biomes[x, z] = BiomeType.Marsh;
                else if (normalized > 0.65f)
                    biomes[x, z] = BiomeType.Hill;
                else if (moisture > 0.6f)
                    biomes[x, z] = BiomeType.Forest;
                else if (moisture < 0.3f)
                    biomes[x, z] = BiomeType.Farm;
                else
                    biomes[x, z] = BiomeType.Grassland;
            }
        }

        return biomes;
    }

    // ═══════════════════════════════════════════════
    // POINT OF INTEREST PLACEMENT
    // ═══════════════════════════════════════════════

    private static List<PointOfInterest> PlacePOIs(GeneratedMap map, MapSettings s)
    {
        var pois = new List<PointOfInterest>();
        int margin = s.Width / 8;
        float minDist = s.Width / (MathF.Sqrt(s.NumPOIs) + 1);

        var poiTypes = Enum.GetValues<POIType>();
        var namePool = new Dictionary<POIType, string[]>
        {
            [POIType.Village] = new[] { "Arnhem", "Carentan", "Villers", "Bastogne", "Oosterbeek", "Eindhoven" },
            [POIType.Farm] = new[] { "Müller Farm", "Dubois Farm", "Smith Farm", "Weber Farm" },
            [POIType.Crossroads] = new[] { "Five Points", "Devil's Cross", "King's Junction", "Red Crossroads" },
            [POIType.Bridge] = new[] { "Stone Bridge", "Bailey Bridge", "Railway Bridge", "Pontoon Bridge" },
            [POIType.Fortification] = new[] { "Fort Gustav", "Bunker Hill", "The Redoubt", "Strongpoint Alpha" },
            [POIType.Church] = new[] { "St. Mary's", "Old Chapel", "Ruins of St. Paul" },
            [POIType.Windmill] = new[] { "Old Mill", "North Windmill", "Miller's Point" },
            [POIType.Ruin] = new[] { "War Ruins", "Demolished Factory", "Shell Crater Farm" },
        };

        for (int i = 0; i < s.NumPOIs; i++)
        {
            for (int attempt = 0; attempt < 50; attempt++)
            {
                int x = _rng.Next(margin, s.Width - margin);
                int z = _rng.Next(margin, s.Height - margin);
                var pos = new Vector2(x, z);

                // Check minimum distance from other POIs
                bool tooClose = pois.Any(p => Vector2.Distance(p.Position, pos) < minDist);
                if (tooClose) continue;

                // Prefer non-water, non-steep areas
                float h = map.HeightMap[x, z];
                if (h < s.WaterLevel * 1.5f) continue;

                var type = poiTypes[_rng.Next(poiTypes.Length)];
                var names = namePool.GetValueOrDefault(type, new[] { "Unknown" });

                pois.Add(new PointOfInterest
                {
                    Type = type,
                    Position = pos,
                    Radius = 8f + _rng.NextSingle() * 8f,
                    Name = names[_rng.Next(names.Length)] + (pois.Count > 0 ? $" {pois.Count}" : ""),
                    Rotation = _rng.NextSingle() * 360f,
                });
                break;
            }
        }

        return pois;
    }

    // ═══════════════════════════════════════════════
    // ROAD NETWORK (A* Pathfinding)
    // ═══════════════════════════════════════════════

    private static List<RoadSegment> GenerateRoads(GeneratedMap map, MapSettings s)
    {
        var roads = new List<RoadSegment>();
        if (map.POIs.Count < 2) return roads;

        // Connect POIs via A* pathfinding
        var connected = new HashSet<int> { 0 };
        var unconnected = new HashSet<int>(Enumerable.Range(1, map.POIs.Count - 1));

        // Also add edge-to-edge main roads
        var edgePoints = new List<Vector2>
        {
            new(s.Width / 2f, 2),           // South
            new(s.Width / 2f, s.Height - 3),  // North
            new(2, s.Height / 2f),            // West
            new(s.Width - 3, s.Height / 2f),  // East
        };

        // Connect nearest-neighbor POIs to form a spanning tree
        while (unconnected.Count > 0 && roads.Count < s.NumRoads * 3)
        {
            float bestDist = float.MaxValue;
            int bestFrom = -1, bestTo = -1;

            foreach (int from in connected)
            {
                foreach (int to in unconnected)
                {
                    float d = Vector2.Distance(map.POIs[from].Position, map.POIs[to].Position);
                    if (d < bestDist) { bestDist = d; bestFrom = from; bestTo = to; }
                }
            }

            if (bestFrom < 0) break;

            var path = FindPath(map, map.POIs[bestFrom].Position, map.POIs[bestTo].Position);
            if (path.Count > 0)
            {
                roads.Add(new RoadSegment
                {
                    Start = map.POIs[bestFrom].Position,
                    End = map.POIs[bestTo].Position,
                    Width = 2f + _rng.NextSingle(),
                    Path = path,
                });
            }

            connected.Add(bestTo);
            unconnected.Remove(bestTo);
        }

        // Add main roads from map edges to nearest POI
        foreach (var edge in edgePoints.Take(s.NumRoads))
        {
            var nearest = map.POIs.OrderBy(p => Vector2.Distance(p.Position, edge)).First();
            var path = FindPath(map, edge, nearest.Position);
            if (path.Count > 0)
            {
                roads.Add(new RoadSegment
                {
                    Start = edge,
                    End = nearest.Position,
                    Width = 3f,
                    Path = path,
                });
            }
        }

        return roads;
    }

    /// <summary>A* pathfinding on the heightmap grid.</summary>
    private static List<Vector2> FindPath(GeneratedMap map, Vector2 start, Vector2 end)
    {
        var s = map.Settings;
        int sx = Math.Clamp((int)start.X, 0, s.Width - 1);
        int sz = Math.Clamp((int)start.Y, 0, s.Height - 1);
        int ex = Math.Clamp((int)end.X, 0, s.Width - 1);
        int ez = Math.Clamp((int)end.Y, 0, s.Height - 1);

        var openSet = new PriorityQueue<(int x, int z), float>();
        var cameFrom = new Dictionary<int, int>();
        var gScore = new Dictionary<int, float>();

        int Key(int x, int z) => z * s.Width + x;
        float Heuristic(int x, int z) => MathF.Sqrt((x - ex) * (x - ex) + (z - ez) * (z - ez));

        int startKey = Key(sx, sz);
        gScore[startKey] = 0;
        openSet.Enqueue((sx, sz), Heuristic(sx, sz));

        int[] dx = { -1, 1, 0, 0, -1, 1, -1, 1 };
        int[] dz = { 0, 0, -1, 1, -1, -1, 1, 1 };

        int iterations = 0;
        int maxIter = s.Width * s.Height / 2;

        while (openSet.Count > 0 && iterations++ < maxIter)
        {
            var (cx, cz) = openSet.Dequeue();
            int ck = Key(cx, cz);

            if (cx == ex && cz == ez)
            {
                // Reconstruct path
                var path = new List<Vector2>();
                int current = ck;
                while (cameFrom.ContainsKey(current))
                {
                    int pz2 = current / s.Width, px2 = current % s.Width;
                    path.Add(new Vector2(px2, pz2));
                    current = cameFrom[current];
                }
                path.Add(new Vector2(sx, sz));
                path.Reverse();

                // Simplify path — keep every Nth point
                var simplified = new List<Vector2> { path[0] };
                for (int i = 1; i < path.Count - 1; i++)
                    if (i % 4 == 0) simplified.Add(path[i]);
                simplified.Add(path[^1]);
                return simplified;
            }

            for (int d = 0; d < 8; d++)
            {
                int nx = cx + dx[d], nz = cz + dz[d];
                if (nx < 0 || nx >= s.Width || nz < 0 || nz >= s.Height) continue;

                int nk = Key(nx, nz);
                float heightDiff = MathF.Abs(map.HeightMap[nx, nz] - map.HeightMap[cx, cz]);
                float moveCost = d < 4 ? 1f : 1.414f;
                moveCost += heightDiff * 3f; // Prefer flat terrain
                if (map.HeightMap[nx, nz] < s.WaterLevel) moveCost += 50f; // Avoid water

                float tentG = gScore.GetValueOrDefault(ck, float.MaxValue) + moveCost;
                if (tentG < gScore.GetValueOrDefault(nk, float.MaxValue))
                {
                    cameFrom[nk] = ck;
                    gScore[nk] = tentG;
                    openSet.Enqueue((nx, nz), tentG + Heuristic(nx, nz));
                }
            }
        }

        return new List<Vector2>(); // No path found
    }

    // ═══════════════════════════════════════════════
    // RIVER GENERATION
    // ═══════════════════════════════════════════════

    private static List<RiverSegment> GenerateRivers(GeneratedMap map, MapSettings s)
    {
        var rivers = new List<RiverSegment>();

        for (int r = 0; r < s.NumRivers; r++)
        {
            // Start from a high point on the edge
            int edge = _rng.Next(4);
            int startX, startZ;
            switch (edge)
            {
                case 0: startX = _rng.Next(s.Width); startZ = 0; break;
                case 1: startX = _rng.Next(s.Width); startZ = s.Height - 1; break;
                case 2: startX = 0; startZ = _rng.Next(s.Height); break;
                default: startX = s.Width - 1; startZ = _rng.Next(s.Height); break;
            }

            var path = new List<Vector2> { new(startX, startZ) };
            int px = startX, pz = startZ;
            float width = 1.5f + _rng.NextSingle() * 2f;

            for (int step = 0; step < s.Width + s.Height; step++)
            {
                // Flow downhill
                float minH = map.HeightMap[px, pz];
                int bestX = px, bestZ = pz;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = px + dx, nz = pz + dz;
                        if (nx < 0 || nx >= s.Width || nz < 0 || nz >= s.Height) continue;

                        float h = map.HeightMap[nx, nz];
                        // Add slight randomness for natural curves
                        h += (_rng.NextSingle() - 0.5f) * 0.5f;
                        if (h < minH) { minH = h; bestX = nx; bestZ = nz; }
                    }
                }

                if (bestX == px && bestZ == pz) break; // Pooled
                px = bestX; pz = bestZ;

                // Carve river bed
                map.HeightMap[px, pz] = MathF.Min(map.HeightMap[px, pz], s.WaterLevel * 0.8f);

                if (step % 3 == 0)
                    path.Add(new Vector2(px, pz));

                // Widen as river flows
                width = MathF.Min(width + 0.01f, 6f);

                // Stop at map edge
                if (px <= 1 || px >= s.Width - 2 || pz <= 1 || pz >= s.Height - 2) break;
            }

            rivers.Add(new RiverSegment
            {
                Source = new Vector2(startX, startZ),
                Path = path,
                Width = width,
            });
        }

        return rivers;
    }

    // ═══════════════════════════════════════════════
    // TERRAIN TILE CLASSIFICATION
    // ═══════════════════════════════════════════════

    private static TerrainTile[,] ClassifyTiles(GeneratedMap map, MapSettings s)
    {
        var tiles = new TerrainTile[s.Width, s.Height];

        // Initialize from biome
        for (int x = 0; x < s.Width; x++)
        {
            for (int z = 0; z < s.Height; z++)
            {
                float h = map.HeightMap[x, z];
                if (h < s.WaterLevel)
                    tiles[x, z] = TerrainTile.Water;
                else
                    tiles[x, z] = map.BiomeMap[x, z] switch
                    {
                        BiomeType.Forest => TerrainTile.Forest,
                        BiomeType.Marsh => TerrainTile.Mud,
                        BiomeType.Hill => TerrainTile.Rock,
                        BiomeType.Farm => TerrainTile.Dirt,
                        _ => TerrainTile.Grass,
                    };
            }
        }

        // Paint roads
        foreach (var road in map.Roads)
        {
            foreach (var point in road.Path)
            {
                int rx = (int)point.X, rz = (int)point.Y;
                int roadW = (int)MathF.Ceiling(road.Width);
                for (int dx = -roadW; dx <= roadW; dx++)
                {
                    for (int dz = -roadW; dz <= roadW; dz++)
                    {
                        int nx = rx + dx, nz = rz + dz;
                        if (nx >= 0 && nx < s.Width && nz >= 0 && nz < s.Height)
                        {
                            if (tiles[nx, nz] != TerrainTile.Water)
                                tiles[nx, nz] = TerrainTile.Road;
                        }
                    }
                }
            }
        }

        // Paint river banks as sand
        foreach (var river in map.Rivers)
        {
            foreach (var point in river.Path)
            {
                int rx = (int)point.X, rz = (int)point.Y;
                int bankW = (int)river.Width + 2;
                for (int dx = -bankW; dx <= bankW; dx++)
                {
                    for (int dz = -bankW; dz <= bankW; dz++)
                    {
                        int nx = rx + dx, nz = rz + dz;
                        if (nx >= 0 && nx < s.Width && nz >= 0 && nz < s.Height)
                        {
                            float d = MathF.Sqrt(dx * dx + dz * dz);
                            if (d <= river.Width)
                                tiles[nx, nz] = TerrainTile.Water;
                            else if (d <= river.Width + 2 && tiles[nx, nz] == TerrainTile.Grass)
                                tiles[nx, nz] = TerrainTile.Sand;
                        }
                    }
                }
            }
        }

        return tiles;
    }

    // ═══════════════════════════════════════════════
    // VEGETATION PLACEMENT
    // ═══════════════════════════════════════════════

    private static List<TreePlacement> PlaceTrees(GeneratedMap map, MapSettings s)
    {
        var trees = new List<TreePlacement>();
        int step = Math.Max(1, (int)(1f / MathF.Max(0.01f, s.TreeDensity)));

        for (int x = 5; x < s.Width - 5; x += step)
        {
            for (int z = 5; z < s.Height - 5; z += step)
            {
                // Skip non-tree biomes
                if (map.TileMap[x, z] == TerrainTile.Water ||
                    map.TileMap[x, z] == TerrainTile.Road ||
                    map.TileMap[x, z] == TerrainTile.Rock) continue;

                // Noise-based density variation
                float density = (Noise.Perlin2D(x * 0.05f, z * 0.05f) + 1f) * 0.5f;
                if (map.BiomeMap[x, z] == BiomeType.Forest) density += 0.3f;
                if (map.BiomeMap[x, z] == BiomeType.Farm) density -= 0.4f;

                if (_rng.NextSingle() > density * s.TreeDensity * 3f) continue;

                // Skip POI areas
                bool nearPOI = map.POIs.Any(p => Vector2.Distance(p.Position, new Vector2(x, z)) < p.Radius + 3);
                if (nearPOI) continue;

                string model = map.BiomeMap[x, z] == BiomeType.Forest && _rng.NextSingle() > 0.4f
                    ? "tree_pine" : "tree_oak";

                trees.Add(new TreePlacement
                {
                    Position = new Vector2(
                        x + (_rng.NextSingle() - 0.5f) * 0.8f,
                        z + (_rng.NextSingle() - 0.5f) * 0.8f),
                    Scale = 0.7f + _rng.NextSingle() * 0.6f,
                    Rotation = _rng.NextSingle() * 360f,
                    Model = model,
                });
            }
        }

        return trees;
    }

    private static List<Vector2> PlaceRocks(GeneratedMap map, MapSettings s)
    {
        var rocks = new List<Vector2>();
        int step = Math.Max(1, (int)(1f / MathF.Max(0.01f, s.RockDensity)));

        for (int x = 3; x < s.Width - 3; x += step)
        {
            for (int z = 3; z < s.Height - 3; z += step)
            {
                if (map.TileMap[x, z] == TerrainTile.Water ||
                    map.TileMap[x, z] == TerrainTile.Road) continue;

                float density = s.RockDensity;
                if (map.BiomeMap[x, z] == BiomeType.Hill) density *= 3f;

                if (_rng.NextSingle() > density) continue;

                rocks.Add(new Vector2(
                    x + (_rng.NextSingle() - 0.5f),
                    z + (_rng.NextSingle() - 0.5f)));
            }
        }

        return rocks;
    }

    // ═══════════════════════════════════════════════
    // SPAWN ZONE GENERATION
    // ═══════════════════════════════════════════════

    private static List<SpawnZone> GenerateSpawnZones(GeneratedMap map, MapSettings s)
    {
        var zones = new List<SpawnZone>();
        float margin = s.Width * 0.15f;
        float spawnRadius = s.Width * 0.08f;

        // Axis spawns on west side
        var axisCenter = new Vector2(margin, s.Height / 2f);
        var axisSpawns = new List<Vector2>();
        for (int i = 0; i < 8; i++)
        {
            float angle = _rng.NextSingle() * MathF.PI * 2f;
            float r = _rng.NextSingle() * spawnRadius;
            var sp = axisCenter + new Vector2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
            int sx = Math.Clamp((int)sp.X, 1, s.Width - 2);
            int sz = Math.Clamp((int)sp.Y, 1, s.Height - 2);
            if (map.TileMap[sx, sz] != TerrainTile.Water)
                axisSpawns.Add(sp);
        }
        zones.Add(new SpawnZone
        {
            Faction = "Axis",
            Center = axisCenter,
            Radius = spawnRadius,
            SpawnPoints = axisSpawns,
        });

        // Allied spawns on east side
        var alliedCenter = new Vector2(s.Width - margin, s.Height / 2f);
        var alliedSpawns = new List<Vector2>();
        for (int i = 0; i < 8; i++)
        {
            float angle = _rng.NextSingle() * MathF.PI * 2f;
            float r = _rng.NextSingle() * spawnRadius;
            var sp = alliedCenter + new Vector2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
            int sx = Math.Clamp((int)sp.X, 1, s.Width - 2);
            int sz = Math.Clamp((int)sp.Y, 1, s.Height - 2);
            if (map.TileMap[sx, sz] != TerrainTile.Water)
                alliedSpawns.Add(sp);
        }
        zones.Add(new SpawnZone
        {
            Faction = "Allies",
            Center = alliedCenter,
            Radius = spawnRadius,
            SpawnPoints = alliedSpawns,
        });

        return zones;
    }
}
