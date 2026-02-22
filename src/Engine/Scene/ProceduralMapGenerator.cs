using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.Scene;

/// <summary>
/// Procedural map generator that creates SceneFile JSON from noise-based terrain.
/// Generates heightmaps, places props, creates road networks, and assigns spawn zones.
/// </summary>
public class ProceduralMapGenerator
{
    private readonly Random _rng;
    
    // Map configuration
    public int GridSize { get; set; } = 201;         // Vertex grid (201 = 200 subdivisions)
    public float TileSize { get; set; } = 20f;        // Meters per tile
    public float MaxHeight { get; set; } = 30f;       // Peak terrain height
    public int TreeCount { get; set; } = 80;
    public int BoulderCount { get; set; } = 25;
    public int HouseCount { get; set; } = 8;
    public int WreckCount { get; set; } = 5;
    public int AxisTanks { get; set; } = 5;
    public int AlliedTanks { get; set; } = 5;
    
    // Noise parameters
    public float NoiseScale { get; set; } = 0.008f;    // Low frequency = gentle rolling hills
    public float RidgeScale { get; set; } = 0.015f;    // Ridge noise layer
    public int Octaves { get; set; } = 5;
    public float Persistence { get; set; } = 0.45f;
    public float Lacunarity { get; set; } = 2.2f;
    
    public ProceduralMapGenerator(int seed = 0)
    {
        _rng = seed == 0 ? new Random() : new Random(seed);
    }
    
    /// <summary>
    /// Generate a complete scene with terrain, props, and units.
    /// </summary>
    public SceneFile Generate(string mapName = "Procedural Battlefield")
    {
        var scene = new SceneFile
        {
            Name = mapName,
            Description = $"Procedurally generated battlefield (seed: {_rng.Next()})",
            Version = 1
        };
        
        float halfSize = (GridSize - 1) * TileSize * 0.5f;
        
        // 1. Generate heightmap
        var heights = GenerateHeightmap();
        
        // Store terrain config
        scene.Terrain = new TerrainDef
        {
            TileSize = TileSize,
            Subdivisions = GridSize - 1
        };
        
        // 2. Camera
        scene.Camera = new CameraDef
        {
            Position = new float[] { 0, 60, -120 },
            FieldOfView = 50,
            NearPlane = 1,
            FarPlane = 50000,
            Yaw = 90,
            Pitch = -25,
            FollowOffset = new float[] { -30, 50, -80 }
        };
        
        // 3. Road network (clear paths through terrain)
        var roadPoints = GenerateRoads(heights, halfSize);
        
        // 4. Spawn zones
        var axisSpawn = new Vector2(-halfSize * 0.7f, 0);
        var alliedSpawn = new Vector2(halfSize * 0.7f, 0);
        
        scene.Entities.Add(CreateMarker("Axis Spawn", axisSpawn.X, axisSpawn.Y, "Red"));
        scene.Entities.Add(CreateMarker("Allied Spawn", alliedSpawn.X, alliedSpawn.Y, "Blue"));
        
        // 5. Place tanks
        PlaceTanks(scene, heights, axisSpawn, "Red", AxisTanks, halfSize);
        PlaceTanks(scene, heights, alliedSpawn, "Blue", AlliedTanks, halfSize);
        
        // 6. Place environment props
        PlaceTrees(scene, heights, halfSize, roadPoints);
        PlaceBoulders(scene, heights, halfSize);
        PlaceBuildings(scene, heights, halfSize, roadPoints);
        PlaceWrecks(scene, heights, halfSize);
        
        return scene;
    }
    
    /// <summary>
    /// Generate heightmap using layered Perlin noise.
    /// </summary>
    public float[,] GenerateHeightmap()
    {
        var heights = new float[GridSize, GridSize];
        float offsetX = (float)(_rng.NextDouble() * 1000);
        float offsetZ = (float)(_rng.NextDouble() * 1000);
        
        for (int z = 0; z < GridSize; z++)
        {
            for (int x = 0; x < GridSize; x++)
            {
                float nx = x * NoiseScale + offsetX;
                float nz = z * NoiseScale + offsetZ;
                
                // FBM (Fractal Brownian Motion)
                float h = 0f;
                float amp = 1f;
                float freq = 1f;
                
                for (int oct = 0; oct < Octaves; oct++)
                {
                    h += PerlinNoise(nx * freq, nz * freq) * amp;
                    amp *= Persistence;
                    freq *= Lacunarity;
                }
                
                // Add ridge noise for interesting terrain features
                float ridge = 1f - MathF.Abs(PerlinNoise(x * RidgeScale + offsetX, z * RidgeScale + offsetZ));
                ridge *= ridge; // Sharpen ridges
                h += ridge * MaxHeight * 0.3f;
                
                // Normalize and scale
                h = (h + 1f) * 0.5f * MaxHeight;
                
                // Flatten edges for nice map boundaries
                float edgeX = MathF.Min((float)x / 20f, (float)(GridSize - 1 - x) / 20f);
                float edgeZ = MathF.Min((float)z / 20f, (float)(GridSize - 1 - z) / 20f);
                float edgeFade = MathF.Min(MathF.Min(edgeX, edgeZ), 1f);
                h *= edgeFade;
                
                heights[x, z] = h;
            }
        }
        
        return heights;
    }
    
    private List<Vector2> GenerateRoads(float[,] heights, float halfSize)
    {
        var roadPoints = new List<Vector2>();
        
        // Main road: east-west through center
        for (float x = -halfSize * 0.9f; x < halfSize * 0.9f; x += TileSize * 2)
        {
            float z = MathF.Sin(x * 0.002f) * halfSize * 0.1f; // Slight curve
            roadPoints.Add(new Vector2(x, z));
            
            // Flatten terrain near roads
            int gx = (int)((x + halfSize) / TileSize);
            int gz = (int)((z + halfSize) / TileSize);
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    int ix = gx + dx;
                    int iz = gz + dz;
                    if (ix >= 0 && ix < GridSize && iz >= 0 && iz < GridSize)
                    {
                        heights[ix, iz] *= 0.3f; // Flatten near road
                    }
                }
            }
        }
        
        return roadPoints;
    }
    
    private void PlaceTanks(SceneFile scene, float[,] heights, Vector2 spawnCenter, 
        string faction, int count, float halfSize)
    {
        string[] axisTanks = { "TigerI", "Panther", "PanzerIV", "StuGIII", "PanzerIII" };
        string[] alliedTanks = { "Churchill", "T34_85", "Sherman", "Firefly", "Cromwell" };
        string[] tanks = faction == "Red" ? axisTanks : alliedTanks;
        
        for (int i = 0; i < count; i++)
        {
            float x = spawnCenter.X + (float)(_rng.NextDouble() * 200 - 100);
            float z = spawnCenter.Y + (float)(_rng.NextDouble() * 300 - 150);
            float h = SampleHeight(heights, x, z, halfSize);
            
            string tankType = tanks[i % tanks.Length];
            string modelPath = $"Assets/Models/{tankType.ToLower()}.glb";
            
            var def = new EntityDef
            {
                Name = $"{tankType}_{i + 1}",
                Category = "tank",
                Position = new float[] { x, h, z },
                Scale = new float[] { 10, 10, 10 },
                ModelPath = modelPath,
                Color = faction == "Red" ? new float[] { 0.55f, 0.52f, 0.40f, 1 } : new float[] { 0.40f, 0.55f, 0.30f, 1 },
                Health = 200,
                Faction = faction,
                Tank = new TankDef { Type = tankType, PlatoonId = 1, MaxSpeed = 30, GunRange = 450, GunDamage = 120, ReloadTime = 3f },
                Weapon = new WeaponDef { Type = "Standard", Range = 450, Damage = 120, ReloadTime = 3, ProjectileSpeed = 250 },
                AI = new AIDef { IsInFormation = true, HasFormationTarget = true, FormationTarget = new float[] { x, h, z } }
            };
            scene.Entities.Add(def);
        }
    }
    
    private void PlaceTrees(SceneFile scene, float[,] heights, float halfSize, List<Vector2> roadPoints)
    {
        string[] treeModels = { "Assets/Models/env_tree_oak.glb", "Assets/Models/env_tree_pine.glb" };
        
        for (int i = 0; i < TreeCount; i++)
        {
            float x = (float)(_rng.NextDouble() * halfSize * 1.6 - halfSize * 0.8);
            float z = (float)(_rng.NextDouble() * halfSize * 1.6 - halfSize * 0.8);
            
            // Avoid roads
            bool nearRoad = false;
            foreach (var rp in roadPoints)
            {
                if (Vector2.Distance(new Vector2(x, z), rp) < TileSize * 4)
                {
                    nearRoad = true;
                    break;
                }
            }
            if (nearRoad) continue;
            
            float h = SampleHeight(heights, x, z, halfSize);
            float scale = 8f + (float)(_rng.NextDouble() * 6);
            float rot = (float)(_rng.NextDouble() * 360);
            
            scene.Entities.Add(new EntityDef
            {
                Name = $"tree_{i}",
                Category = "prop",
                Position = new float[] { x, h, z },
                Scale = new float[] { scale, scale, scale },
                Rotation = new float[] { rot, 0, 0 },
                ModelPath = treeModels[_rng.Next(treeModels.Length)],
                Color = new float[] { 1, 1, 1, 1 }
            });
        }
    }
    
    private void PlaceBoulders(SceneFile scene, float[,] heights, float halfSize)
    {
        for (int i = 0; i < BoulderCount; i++)
        {
            float x = (float)(_rng.NextDouble() * halfSize * 1.6 - halfSize * 0.8);
            float z = (float)(_rng.NextDouble() * halfSize * 1.6 - halfSize * 0.8);
            float h = SampleHeight(heights, x, z, halfSize);
            float scale = 3f + (float)(_rng.NextDouble() * 8);
            
            scene.Entities.Add(new EntityDef
            {
                Name = $"boulder_{i}",
                Category = "prop",
                Position = new float[] { x, h, z },
                Scale = new float[] { scale, scale, scale },
                ModelPath = "Assets/Models/env_boulder.glb",
                Color = new float[] { 1, 1, 1, 1 }
            });
        }
    }
    
    private void PlaceBuildings(SceneFile scene, float[,] heights, float halfSize, List<Vector2> roadPoints)
    {
        // Place buildings near roads
        int placed = 0;
        for (int i = 0; i < roadPoints.Count && placed < HouseCount; i += 8)
        {
            if (i >= roadPoints.Count) break;
            var rp = roadPoints[i];
            float offset = (float)((_rng.NextDouble() > 0.5 ? 1 : -1) * (TileSize * 3 + _rng.NextDouble() * TileSize * 2));
            float x = rp.X + (float)(_rng.NextDouble() * 20 - 10);
            float z = rp.Y + offset;
            float h = SampleHeight(heights, x, z, halfSize);
            
            scene.Entities.Add(new EntityDef
            {
                Name = $"house_{placed}",
                Category = "building",
                Position = new float[] { x, h, z },
                Scale = new float[] { 10, 10, 10 },
                ModelPath = "Assets/Models/env_village_house.glb",
                Color = new float[] { 1, 1, 1, 1 }
            });
            placed++;
        }
    }
    
    private void PlaceWrecks(SceneFile scene, float[,] heights, float halfSize)
    {
        for (int i = 0; i < WreckCount; i++)
        {
            float x = (float)(_rng.NextDouble() * halfSize * 1.0 - halfSize * 0.5);
            float z = (float)(_rng.NextDouble() * halfSize * 1.0 - halfSize * 0.5);
            float h = SampleHeight(heights, x, z, halfSize);
            float rot = (float)(_rng.NextDouble() * 360);
            
            scene.Entities.Add(new EntityDef
            {
                Name = $"wreck_{i}",
                Category = "prop",
                Position = new float[] { x, h, z },
                Scale = new float[] { 10, 10, 10 },
                Rotation = new float[] { rot, 0, 0 },
                ModelPath = "Assets/Models/env_wreck.glb",
                Color = new float[] { 0.4f, 0.35f, 0.3f, 1 }
            });
        }
    }
    
    private EntityDef CreateMarker(string name, float x, float z, string faction)
    {
        return new EntityDef
        {
            Name = name,
            Category = "spawn",
            Position = new float[] { x, 5, z },
            Faction = faction
        };
    }
    
    private float SampleHeight(float[,] heights, float wx, float wz, float halfSize)
    {
        int gx = (int)((wx + halfSize) / TileSize);
        int gz = (int)((wz + halfSize) / TileSize);
        gx = Math.Clamp(gx, 0, GridSize - 1);
        gz = Math.Clamp(gz, 0, GridSize - 1);
        return heights[gx, gz];
    }
    
    // --- Perlin Noise Implementation ---
    
    private static float PerlinNoise(float x, float y)
    {
        int xi = (int)MathF.Floor(x) & 255;
        int yi = (int)MathF.Floor(y) & 255;
        float xf = x - MathF.Floor(x);
        float yf = y - MathF.Floor(y);
        
        float u = Fade(xf);
        float v = Fade(yf);
        
        int aa = Perm[Perm[xi] + yi];
        int ab = Perm[Perm[xi] + yi + 1];
        int ba = Perm[Perm[xi + 1] + yi];
        int bb = Perm[Perm[xi + 1] + yi + 1];
        
        float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1, yf), u);
        float x2 = Lerp(Grad(ab, xf, yf - 1), Grad(bb, xf - 1, yf - 1), u);
        
        return Lerp(x1, x2, v);
    }
    
    private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
    private static float Lerp(float a, float b, float t) => a + t * (b - a);
    
    private static float Grad(int hash, float x, float y)
    {
        int h = hash & 3;
        float u = h < 2 ? x : y;
        float v = h < 2 ? y : x;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }
    
    // Ken Perlin's permutation table
    private static readonly int[] Perm = new int[512];
    
    static ProceduralMapGenerator()
    {
        int[] p = {
            151,160,137,91,90,15,131,13,201,95,96,53,194,233,7,225,140,36,103,30,69,142,
            8,99,37,240,21,10,23,190,6,148,247,120,234,75,0,26,197,62,94,252,219,203,117,
            35,11,32,57,177,33,88,237,149,56,87,174,20,125,136,171,168,68,175,74,165,71,
            134,139,48,27,166,77,146,158,231,83,111,229,122,60,211,133,230,220,105,92,41,
            55,46,245,40,244,102,143,54,65,25,63,161,1,216,80,73,209,76,132,187,208,89,
            18,169,200,196,135,130,116,188,159,86,164,100,109,198,173,186,3,64,52,217,226,
            250,124,123,5,202,38,147,118,126,255,82,85,212,207,206,59,227,47,16,58,17,182,
            189,28,42,223,183,170,213,119,248,152,2,44,154,163,70,221,153,101,155,167,43,
            172,9,129,22,39,253,19,98,108,110,79,113,224,232,178,185,112,104,218,246,97,
            228,251,34,242,193,238,210,144,12,191,179,162,241,81,51,145,235,249,14,239,
            107,49,192,214,31,181,199,106,157,184,84,204,176,115,121,50,45,127,4,150,254,
            138,236,205,93,222,114,67,29,24,72,243,141,128,195,78,66,215,61,156,180
        };
        for (int i = 0; i < 256; i++) { Perm[i] = p[i]; Perm[256 + i] = p[i]; }
    }
}
