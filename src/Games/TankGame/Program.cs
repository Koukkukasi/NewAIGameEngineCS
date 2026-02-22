using System;
using System.Linq;
using System.Numerics;
using Arch.Core;
using Engine;
using Engine.ECS.Systems;
using Shared.Components;
using TankGame.Systems;

namespace TankGame;

internal class Program
{
    private static World _world = null!;

    private static void Main(string[] args)
    {
        Console.Title = "[TANKS] Prokhorovka — Axis vs Allies";
        Console.WriteLine("Initializing Tank Battle Operations...");

        bool isTurbo = args.Contains("-turbo");

        using var engine = new GameEngine("Tank Battle", 1920, 1080, isTurbo);
        _world = engine.World;
        engine.DisableAutoRespawn = true;
        engine.IsMaritimeMode = false; // Don't use maritime rendering (ocean sky, no grid, naval UI)

        engine.OnLoad += () => CreateBattlefield(engine);

        try
        {
            engine.Initialize();
            engine.DisableAutoRespawn = true;

            // Configure UI — hide RPG elements
            var uiSys = engine.Systems.OfType<UISystem>().FirstOrDefault();
            if (uiSys != null) { uiSys.IsTacticalMode = true; uiSys.IsTankMode = true; }

            // Configure Camera for tank mode
            var camSys = engine.Systems.OfType<CameraSystem>().FirstOrDefault();
            if (camSys != null) camSys.IsTankMode = true;

            // Register Tank Systems — ORDER MATTERS:
            // 1. Comms (recon scan) → 2. FoW → 3. AI → 4. Movement → 5. Combat
            engine.Systems.Add(new TankCommsSystem(engine.World));   // Radio comms & recon intel FIRST
            // Fog of War: 120x120 grid covering 12000x12000m battlefield (100m cells)
            engine.Systems.Add(new FogOfWarSystem(engine.World, 120, 120, 100f, -6000f, -6000f));
            engine.Systems.Add(new TankAISystem(engine.World));       // AI uses recon data for targeting
            engine.Systems.Add(new TankMovementSystem(engine.World));  // Movement follows AI targets
            engine.Systems.Add(new TankCombatSystem(engine.World));
            engine.Systems.Add(new TankBattleSystem(engine.World));
            engine.Systems.Add(new TankDetailSystem(engine.World));
            engine.Systems.Add(new TankVFXSystem(engine.World));
            engine.Systems.Add(new TankAudioSystem(engine.World, engine.Audio));

            // Hook restart callback for round restarts
            TankBattleSystem.OnRestartRound = () =>
            {
                SpawnAxisForce(engine);
                SpawnAlliedForce(engine);
                Console.WriteLine("[RESTART] All forces respawned ⚔️");
            };

            Console.WriteLine("[TanksGame] All Tank Systems Active ⚔️🔫 (VFX Enabled 💥)");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CRITICAL STARTUP ERROR] {ex.Message}");
            return;
        }

        // Manual Main Loop
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double lastTime = watch.Elapsed.TotalSeconds;
        long frameCount = 0;

        while (!engine.IsClosing)
        {
            frameCount++;
            double currentTime = watch.Elapsed.TotalSeconds;
            double dt = currentTime - lastTime;
            lastTime = currentTime;

            engine.ProcessEvents();
            engine.Update(dt);
            engine.Render();
        }
    }

    // ═══════════════════════════════════════════════════════
    // BATTLEFIELD SETUP — Kursk/Prokhorovka
    // ═══════════════════════════════════════════════════════

    // Ridge parameters matching Python generator
    private const float RidgeStrength = 8.0f;
    private const float RidgeFreq = 0.0008f;
    private static readonly float RidgeAngle = MathF.PI * 135f / 180f;

    private static void CreateBattlefield(GameEngine engine)
    {
        Console.WriteLine("[SCENE] 🏗️ Generating Kursk Battlefield...");
        var rnd = new Random(42);

        float tileSize = 30.0f;  // 30 * 400 = 12000m (12km) battlefield
        int subdivisions = 400;
        int vertexCount = subdivisions + 1;
        float totalSize = tileSize * subdivisions;
        float halfSize = totalSize / 2.0f;

        TerrainHeightmap.Init(vertexCount, tileSize, halfSize);

        // Flat base terrain
        for (int gz = 0; gz < vertexCount; gz++)
        for (int gx = 0; gx < vertexCount; gx++)
            TerrainHeightmap.SetHeight(gx, gz, 0f);

        Console.WriteLine($"[TERRAIN] {totalSize}m x {totalSize}m battlefield");

        // ═══════════════════════════════════════════════════
        // 1. SUN
        // ═══════════════════════════════════════════════════
        _world.Create(
            new Transform(new Vector3(3000, 8000, -1500)) { Scale = new Vector3(800) },
            new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.95f, 0.6f, 1.0f), ShaderId = "unlit" }
        );

        // ═══════════════════════════════════════════════════
        // 2. TERRAIN FEATURES — Hills & Ridges
        // ═══════════════════════════════════════════════════
        BattlefieldObstacles.Clear();

        PlaceHill(new Vector3(-1800, 0, -1050), 600f, 6f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(1950, 0, 1275), 600f, 6f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(-2550, 0, 1650), 630f, 7f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(2100, 0, -1950), 570f, 5f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(0, 0, -2700), 675f, 8f, "Assets/Models/env_ridge_line.glb");
        PlaceHill(new Vector3(0, 0, 2700), 675f, 8f, "Assets/Models/env_ridge_line.glb");
        PlaceHill(new Vector3(-3150, 0, 0), 600f, 5f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(3150, 0, 0), 600f, 5f, "Assets/Models/env_hill_gentle.glb");
        // Outer ring hills — hull-down positions near spawn zones
        PlaceHill(new Vector3(-4500, 0, -3750), 750f, 8f, "Assets/Models/env_ridge_line.glb");
        PlaceHill(new Vector3(4500, 0, 3750), 750f, 8f, "Assets/Models/env_ridge_line.glb");
        PlaceHill(new Vector3(-5400, 0, 1650), 600f, 6f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(5400, 0, -1650), 600f, 6f, "Assets/Models/env_hill_gentle.glb");
        PlaceHill(new Vector3(0, 0, -5400), 750f, 7f, "Assets/Models/env_ridge_line.glb");
        PlaceHill(new Vector3(0, 0, 5400), 750f, 7f, "Assets/Models/env_ridge_line.glb");
        Console.WriteLine("[TERRAIN] ⛰  14 hills/ridges placed with heightmap deformation");

        // ═══════════════════════════════════════════════════
        // 3. ROAD NETWORK
        // ═══════════════════════════════════════════════════
        PlaceRoadNetwork();

        // ═══════════════════════════════════════════════════
        // 4. VILLAGES — Using new procedural buildings
        // ═══════════════════════════════════════════════════
        // Core battlefield villages
        PlaceVillageV2(new Vector3(-1500, 0, -1050), "Dubrovka", rnd);
        PlaceVillageV2(new Vector3(1950, 0, 1275), "Oktjabrskij", rnd);
        PlaceVillageV2(new Vector3(-2100, 0, 1650), "Prokhorovka", rnd);
        PlaceVillageV2(new Vector3(2550, 0, -1650), "Komsomolsk", rnd);
        // Center village removed — battlefield crossroads area
        PlaceVillageV2(new Vector3(-900, 0, 2550), "Olkhovatka", rnd);
        PlaceVillageV2(new Vector3(1050, 0, -2250), "Teploye", rnd);
        // Outer ring villages — fill the 12km map edges
        PlaceVillageV2(new Vector3(-4650, 0, -3750), "Kursavka", rnd);
        PlaceVillageV2(new Vector3(4650, 0, 3750), "Novgorod", rnd);
        PlaceVillageV2(new Vector3(-3750, 0, 4800), "Ivanovka", rnd);
        PlaceVillageV2(new Vector3(3750, 0, -4800), "Stalinsk", rnd);
        PlaceVillageV2(new Vector3(-5400, 0, 0), "Svetlograd", rnd);
        PlaceVillageV2(new Vector3(5400, 0, 0), "Krasnoye", rnd);
        PlaceVillageV2(new Vector3(-1200, 0, -5400), "Zarya", rnd);
        PlaceVillageV2(new Vector3(1200, 0, 5400), "Petrovka", rnd);
        Console.WriteLine("[SCENE] 🏘️ 15 villages placed with procedural buildings");

        // ═══════════════════════════════════════════════════
        // 5. FORTIFICATION LINES — Axis (south) and Allied (north)
        // ═══════════════════════════════════════════════════
        PlaceFortificationLine(new Vector3(0, 0, -2400), true, rnd);   // Axis front line
        PlaceFortificationLine(new Vector3(0, 0, -4800), true, rnd);   // Axis rear defense
        PlaceFortificationLine(new Vector3(0, 0, 2400), false, rnd);   // Allied front line
        PlaceFortificationLine(new Vector3(0, 0, 4800), false, rnd);   // Allied rear defense
        Console.WriteLine("[SCENE] 🏰 4 fortification lines deployed");

        // ═══════════════════════════════════════════════════
        // 6. FORESTS — Dense mixed forests with new foliage
        // ═══════════════════════════════════════════════════
        Vector3[] forestCenters = {
            // Core battlefield spread
            new(-2100,0,-1050), new(2100,0,1050), new(-1275,0,1500), new(840,0,-1650),
            new(-2550,0,420), new(2550,0,-420), new(-420,0,2100), new(1650,0,-1500),
            // Mid ring
            new(-4200,0,-2550), new(4200,0,2550), new(-3150,0,2250), new(3150,0,-2250),
            new(-4500,0,0), new(4500,0,0), new(0,0,-3750), new(0,0,3750),
            new(-3000,0,-3300), new(3000,0,3300), new(3750,0,1275), new(-3750,0,-1275),
            // Gap fillers
            new(-5100,0,-1650), new(5100,0,1650), new(-2250,0,-1950), new(2250,0,1950),
            new(-840,0,3150), new(840,0,-3150), new(-3300,0,3150), new(3300,0,-3150),
            new(1275,0,2700), new(-1275,0,-2700),
            // Outer ring — fill to map edges (±5700)
            new(-5550,0,-4200), new(5550,0,4200), new(-5700,0,1275), new(5700,0,-1275),
            new(-5100,0,3750), new(5100,0,-3750), new(-2100,0,5400), new(2100,0,-5400),
            new(0,0,5550), new(0,0,-5550),
            new(-4200,0,5250), new(4200,0,-5250), new(-5700,0,-840), new(5700,0,840),
            new(-1650,0,5700), new(1650,0,-5700), new(-5250,0,4500), new(5250,0,-4500),
            new(-5550,0,2550), new(5550,0,-2550)
        };
        PlaceForests(forestCenters, rnd);
        Console.WriteLine($"[SCENE] 🌲 {forestCenters.Length} mixed forests placed");

        // ═══════════════════════════════════════════════════
        // 7. SCATTERED ENVIRONMENT — boulders, wrecks, wildflowers, grass
        // ═══════════════════════════════════════════════════
        PlaceScatteredEnvironment(rnd);
        Console.WriteLine("[SCENE] 🌿 Environment scatter complete — boulders, wrecks, wildflowers, grass");

        // ═══════════════════════════════════════════════════
        // 8. AT GUN EMPLACEMENTS
        // ═══════════════════════════════════════════════════
        // PlaceATGuns(); // REMOVED: User requested no AT guns

        // ═══════════════════════════════════════════════════
        // 9. SPAWN TANK FORCES
        // ═══════════════════════════════════════════════════
        Console.WriteLine("[SCENE] ⚔️ Deploying Axis Panzerkeil...");
        SpawnAxisForce(engine);
        Console.WriteLine("[SCENE] ⚔️ Deploying Soviet/Allied assault wave...");
        SpawnAlliedForce(engine);

        // ═══════════════════════════════════════════════════════
        // 10. INFANTRY POSITIONS — MGs and AT squads at fortifications
        // ═══════════════════════════════════════════════════════
        // SpawnInfantryDefenses(engine, rnd); // REMOVED: User requested no infantry

        // ═══════════════════════════════════════════════════
        // 10. CAMERA — Fixed overhead view of full 12km battlefield
        // ═══════════════════════════════════════════════════
        // Create an invisible anchor at battlefield center for the camera to orbit
        var battlefieldAnchor = _world.Create(
            new Transform(new Vector3(0, 0, 0))  // Center of 12km map
        );

        _world.Create(
            new Transform(new Vector3(0, 1800, -1200)),  // Strategic height — close enough to see tanks
            new Camera()
            {
                FieldOfView = 60, NearPlane = 1.0f, FarPlane = 20000f,
                Yaw = 90f, Pitch = -55f  // Angled for good depth perspective
            },
            new CameraFollow()
            {
                Target = battlefieldAnchor,  // Follow the static center anchor
                Offset = new Vector3(0, 1800, -1200),  // Strategic overhead offset
                PivotOffset = Vector3.Zero,
                SmoothSpeed = 0f  // No smoothing — fixed position
            }
        );
        Console.WriteLine($"[CAMERA] 🎬 Fixed overhead battlefield view at Y=1800");

        // Count forces
        int axisCount = 0, alliedCount = 0;
        _world.Query(new QueryDescription().WithAll<TankComponent, Faction>(), (ref TankComponent tc, ref Faction f) =>
        {
            if (f.Type == FactionType.Red) axisCount++; else alliedCount++;
        });
        Console.WriteLine($"[BATTLE] ⚔️ PROKHOROVKA — Axis: {axisCount} | Allies: {alliedCount}");
    }

    // ═══════════════════════════════════════════════════════
    // VILLAGE V2 — Uses new procedural building GLBs
    // ═══════════════════════════════════════════════════════

    private static readonly string[] BuildingModels = {
        "Assets/Models/building_village_1f.glb",
        "Assets/Models/building_village_2f.glb",
        "Assets/Models/building_urban_1f.glb",
        "Assets/Models/building_urban_2f.glb",
        "Assets/Models/building_ruins_1f.glb",
        "Assets/Models/building_industrial_1f.glb",
        "Assets/Models/env_building_ruined.glb",       // High-poly original
        "Assets/Models/env_building_ruined_v2.glb",    // High-poly original v2
    };

    private static void PlaceVillageV2(Vector3 center, string villageName, Random rnd)
    {
        int buildingCount = rnd.Next(5, 8);
        for (int i = 0; i < buildingCount; i++)
        {
            float bx = center.X + (float)(rnd.NextDouble() * 240 - 120);
            float bz = center.Z + (float)(rnd.NextDouble() * 240 - 120);
            float by = TerrainHeightmap.GetHeight(bx, bz);
            float scale = 4f + (float)rnd.NextDouble() * 2f;
            string model = BuildingModels[rnd.Next(BuildingModels.Length)];

            _world.Create(
                new Transform(new Vector3(bx, by, bz)) {
                    Scale = new Vector3(scale),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                },
                new ModelComponent(model, new Vector4(1, 1, 1, 1)));

            BattlefieldObstacles.AddSolid(new Vector3(bx, by + 4f, bz), new Vector3(scale * 0.4f, 5f, scale * 0.4f));
        }

        // Hedgerows around village edges
        for (int h = 0; h < 6; h++)
        {
            float hx = center.X + (float)(rnd.NextDouble() * 160 - 80);
            float hz = center.Z + (float)(rnd.NextDouble() * 160 - 80);
            float hy = TerrainHeightmap.GetHeight(hx, hz);
            float hs = 3f + (float)rnd.NextDouble() * 2f;
            _world.Create(
                new Transform(new Vector3(hx, hy, hz)) {
                    Scale = new Vector3(hs * 2f, hs * 1.2f, hs * 1.5f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI), 0, 0)
                },
                new ModelComponent("Assets/Models/hedge_summer.glb", new Vector4(1, 1, 1, 1)));
        }

        // Sandbag positions near villages
        for (int s = 0; s < 3; s++)
        {
            float sx = center.X + (float)(rnd.NextDouble() * 90 - 45);
            float sz = center.Z + (float)(rnd.NextDouble() * 90 - 45);
            float sy = TerrainHeightmap.GetHeight(sx, sz);
            _world.Create(
                new Transform(new Vector3(sx, sy, sz)) {
                    Scale = new Vector3(3f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI), 0, 0)
                },
                new ModelComponent("Assets/Models/sandbag_wall.glb", new Vector4(1, 1, 1, 1)));
        }

        // Village name label
        _world.Create(
            new Transform(center + Vector3.UnitY * 18f),
            new FloatingText(villageName, center + Vector3.UnitY * 18f,
                new Vector4(0.9f, 0.85f, 0.6f, 0.9f), 5000f));
    }

    // ═══════════════════════════════════════════════════════
    // FORTIFICATION LINE — Bunkers, trenches, wire, tank traps
    // ═══════════════════════════════════════════════════════

    private static void PlaceFortificationLine(Vector3 center, bool isAxis, Random rnd)
    {
        float spread = 1200f;  // Line width (scaled for 8km map)
        float depth = 120f;    // Line depth

        // Central bunker
        float cy = TerrainHeightmap.GetHeight(center.X, center.Z);
        _world.Create(
            new Transform(new Vector3(center.X, cy, center.Z)) {
                Scale = new Vector3(6f),
                Rotation = Quaternion.CreateFromYawPitchRoll(isAxis ? 0 : MathF.PI, 0, 0)
            },
            new ModelComponent("Assets/Models/bunker.glb", new Vector4(0.45f, 0.43f, 0.40f, 1)));

        // Pillboxes on flanks
        for (int flank = -1; flank <= 1; flank += 2)
        {
            float px = center.X + flank * 500;
            float py = TerrainHeightmap.GetHeight(px, center.Z);
            _world.Create(
                new Transform(new Vector3(px, py, center.Z + (float)(rnd.NextDouble() * 30 - 15))) {
                    Scale = new Vector3(4f),
                    Rotation = Quaternion.CreateFromYawPitchRoll(isAxis ? 0 : MathF.PI, 0, 0)
                },
                new ModelComponent("Assets/Models/pillbox.glb", new Vector4(0.45f, 0.43f, 0.40f, 1)));
        }

        // Trench segments across the front
        for (int t = 0; t < 5; t++)
        {
            float tx = center.X - spread * 0.4f + t * (spread * 0.2f);
            float tz = center.Z + (float)(rnd.NextDouble() * depth - depth / 2);
            float ty = TerrainHeightmap.GetHeight(tx, tz);
            _world.Create(
                new Transform(new Vector3(tx, ty, tz)) {
                    Scale = new Vector3(4f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * 0.3f), 0, 0)
                },
                new ModelComponent("Assets/Models/trench.glb", new Vector4(0.35f, 0.28f, 0.20f, 1)));
        }

        // Tank traps in front of the line
        float trapZ = isAxis ? center.Z + 40 : center.Z - 40;
        for (int i = 0; i < 8; i++)
        {
            float tx = center.X - 280 + i * 80 + (float)(rnd.NextDouble() * 20 - 10);
            float ty = TerrainHeightmap.GetHeight(tx, trapZ);
            _world.Create(
                new Transform(new Vector3(tx, ty, trapZ)) {
                    Scale = new Vector3(3f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * 0.5f), 0, 0)
                },
                new ModelComponent("Assets/Models/tank_trap.glb", new Vector4(0.42f, 0.38f, 0.32f, 1)));
        }

        // Barbed wire
        float wireZ = isAxis ? center.Z + 60 : center.Z - 60;
        for (int i = 0; i < 6; i++)
        {
            float wx = center.X - 250 + i * 100 + (float)(rnd.NextDouble() * 20 - 10);
            float wy = TerrainHeightmap.GetHeight(wx, wireZ);
            _world.Create(
                new Transform(new Vector3(wx, wy, wireZ)) {
                    Scale = new Vector3(3f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * 0.4f), 0, 0)
                },
                new ModelComponent("Assets/Models/barbed_wire.glb", new Vector4(0.30f, 0.28f, 0.25f, 1)));
        }

        // Sandbag walls along trench
        for (int i = 0; i < 6; i++)
        {
            float sx = center.X - 200 + i * 80 + (float)(rnd.NextDouble() * 30 - 15);
            float sz = center.Z + (float)(rnd.NextDouble() * 20 - 10);
            float sy = TerrainHeightmap.GetHeight(sx, sz);
            _world.Create(
                new Transform(new Vector3(sx, sy, sz)) {
                    Scale = new Vector3(3.5f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI), 0, 0)
                },
                new ModelComponent("Assets/Models/sandbag_wall.glb", new Vector4(0.50f, 0.45f, 0.35f, 1)));
        }
    }

    // ═══════════════════════════════════════════════════════
    // FORESTS — Mixed species with understory
    // ═══════════════════════════════════════════════════════

    private static readonly string[] TreeModels = {
        "Assets/Models/env_tree_oak.glb",       // High-poly original (2983KB)
        "Assets/Models/env_tree_pine.glb",      // High-poly original (578KB)
        "Assets/Models/oak_tree_summer.glb",    // New proc gen
        "Assets/Models/pine_tree_summer.glb",   // New proc gen
        "Assets/Models/birch_tree_summer.glb",  // New proc gen
        "Assets/Models/willow_tree_summer.glb", // New proc gen
    };

    private static readonly string[] UnderstoryModels = {
        "Assets/Models/shrub_summer.glb",
        "Assets/Models/fern_summer.glb",
        "Assets/Models/wildflower_summer.glb",
        "Assets/Models/tall_grass_summer.glb",
        "Assets/Models/env_hedgerow.glb",
    };

    private static void PlaceForests(Vector3[] centers, Random rnd)
    {
        foreach (var fc in centers)
        {
            // Large canopy trees (35-55 per forest)
            int treeCount = rnd.Next(35, 55);
            for (int t = 0; t < treeCount; t++)
            {
                float tx = fc.X + (float)(rnd.NextDouble() * 300 - 150);
                float tz = fc.Z + (float)(rnd.NextDouble() * 300 - 150);
                float ty = TerrainHeightmap.GetHeight(tx, tz);
                float s = 6f + (float)rnd.NextDouble() * 8f;
                // Favor high-poly originals (first 2) with 40% probability each
                int modelIdx = rnd.NextDouble() < 0.4 ? 0 : rnd.NextDouble() < 0.7 ? 1 : rnd.Next(2, TreeModels.Length);
                _world.Create(
                    new Transform(new Vector3(tx, ty, tz)) {
                        Scale = new Vector3(s) * 1.3f,
                        Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                    },
                    new ModelComponent(TreeModels[modelIdx], new Vector4(1, 1, 1, 1)));
            }

            // Understory (shrubs, ferns, grass — 15-25 per forest)
            int understoryCount = rnd.Next(20, 35);
            for (int u = 0; u < understoryCount; u++)
            {
                float ux = fc.X + (float)(rnd.NextDouble() * 240 - 120);
                float uz = fc.Z + (float)(rnd.NextDouble() * 240 - 120);
                float uy = TerrainHeightmap.GetHeight(ux, uz);
                float us = 2f + (float)rnd.NextDouble() * 4f;
                _world.Create(
                    new Transform(new Vector3(ux, uy, uz)) {
                        Scale = new Vector3(us * 2f, us * 1.5f, us * 2f),
                        Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                    },
                    new ModelComponent(UnderstoryModels[rnd.Next(UnderstoryModels.Length)], new Vector4(1, 1, 1, 1)));
            }

            // Dead trees (1-3 per forest for atmosphere)
            for (int d = 0; d < rnd.Next(1, 3); d++)
            {
                float dx = fc.X + (float)(rnd.NextDouble() * 200 - 100);
                float dz = fc.Z + (float)(rnd.NextDouble() * 200 - 100);
                float dy = TerrainHeightmap.GetHeight(dx, dz);
                _world.Create(
                    new Transform(new Vector3(dx, dy, dz)) {
                        Scale = new Vector3(5f + (float)rnd.NextDouble() * 4f),
                        Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0.05f)
                    },
                    new ModelComponent("Assets/Models/dead_tree.glb", new Vector4(1, 1, 1, 1)));
            }
        }
    }

    // ═══════════════════════════════════════════════════════
    // SCATTERED ENVIRONMENT — Open field decoration
    // ═══════════════════════════════════════════════════════

    private static void PlaceScatteredEnvironment(Random rnd)
    {
        // Wrecked vehicles (20)
        for (int i = 0; i < 20; i++)
        {
            float x = (float)(rnd.NextDouble() * 11400 - 5700);
            float z = (float)(rnd.NextDouble() * 11400 - 5700);
            float y = TerrainHeightmap.GetHeight(x, z);
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(5f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0.1f, 0)
                },
                new ModelComponent("Assets/Models/env_wreck.glb", new Vector4(0.30f, 0.25f, 0.20f, 1)));
        }

        // Boulders (120 — scattered across entire battlefield)
        for (int i = 0; i < 120; i++)
        {
            float x = (float)(rnd.NextDouble() * 28800 - 14400);
            float z = (float)(rnd.NextDouble() * 28800 - 14400);
            float y = TerrainHeightmap.GetHeight(x, z);
            float s = 2f + (float)rnd.NextDouble() * 5f;
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(s, s * 0.6f, s * 0.9f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI), 0, 0)
                },
                new ModelComponent("Assets/Models/env_boulder.glb", new Vector4(0.50f, 0.48f, 0.44f, 1)));
        }

        // Wildflower patches (80 — scattered in open fields)
        for (int i = 0; i < 80; i++)
        {
            float x = (float)(rnd.NextDouble() * 25600 - 12800);
            float z = (float)(rnd.NextDouble() * 25600 - 12800);
            float y = TerrainHeightmap.GetHeight(x, z);
            float s = 4f + (float)rnd.NextDouble() * 6f;
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(s),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                },
                new ModelComponent("Assets/Models/wildflower_summer.glb", new Vector4(1, 1, 1, 1)));
        }

        // Tall grass clusters (100 — across field edges)
        for (int i = 0; i < 100; i++)
        {
            float x = (float)(rnd.NextDouble() * 27200 - 13600);
            float z = (float)(rnd.NextDouble() * 27200 - 13600);
            float y = TerrainHeightmap.GetHeight(x, z);
            float s = 3f + (float)rnd.NextDouble() * 5f;
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(s * 1.5f, s, s * 1.5f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                },
                new ModelComponent("Assets/Models/tall_grass_summer.glb", new Vector4(1, 1, 1, 1)));
        }

        // Fern clusters (50)
        for (int i = 0; i < 50; i++)
        {
            float x = (float)(rnd.NextDouble() * 12000 - 6000);
            float z = (float)(rnd.NextDouble() * 12000 - 6000);
            float y = TerrainHeightmap.GetHeight(x, z);
            float s = 3f + (float)rnd.NextDouble() * 4f;
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(s),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                },
                new ModelComponent("Assets/Models/fern_summer.glb", new Vector4(1, 1, 1, 1)));
        }

        // Lone trees in open fields (60 — scattered across full battlefield)
        for (int i = 0; i < 60; i++)
        {
            float x = (float)(rnd.NextDouble() * 13600 - 6800);
            float z = (float)(rnd.NextDouble() * 13600 - 6800);
            float y = TerrainHeightmap.GetHeight(x, z);
            float s = 8f + (float)rnd.NextDouble() * 6f;
            string model = rnd.NextDouble() < 0.5 ? "Assets/Models/env_tree_oak.glb" : "Assets/Models/env_tree_pine.glb";
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(s) * 1.2f,
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI * 2), 0, 0)
                },
                new ModelComponent(model, new Vector4(1, 1, 1, 1)));
        }

        // Dragon's teeth defensive obstacles (8 clusters)
        for (int i = 0; i < 8; i++)
        {
            float x = -320 + i * 90 + (float)(rnd.NextDouble() * 20 - 10);
            float z = -420 + (float)(rnd.NextDouble() * 30 - 15);
            float y = TerrainHeightmap.GetHeight(x, z);
            _world.Create(
                new Transform(new Vector3(x, y, z)) {
                    Scale = new Vector3(4f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * 0.3f), 0, 0)
                },
                new ModelComponent("Assets/Models/env_dragons_teeth.glb", new Vector4(0.55f, 0.53f, 0.50f, 1)));
        }

        // Road barriers (4 — blocking key intersections)
        for (int i = 0; i < 4; i++)
        {
            float x = (float)(rnd.NextDouble() * 400 - 200);
            float z = (float)(rnd.NextDouble() * 400 - 200);
            float y = TerrainHeightmap.GetHeight(x, z);
            _world.Create(
                new Transform(new Vector3(x, y + 0.1f, z)) {
                    Scale = new Vector3(5f),
                    Rotation = Quaternion.CreateFromYawPitchRoll((float)(rnd.NextDouble() * MathF.PI), 0, 0)
                },
                new ModelComponent("Assets/Models/env_road_barrier.glb", new Vector4(0.40f, 0.38f, 0.35f, 1)));
        }
    }

    // ═══════════════════════════════════════════════════════
    // AT GUNS — Combat-ready emplacements
    // ═══════════════════════════════════════════════════════

    private static void PlaceATGuns()
    {
        float gunScale = 12f;

        // Axis: Three 88mm FlaK/AT guns
        float axisGunZ = -1575f;
        for (int g = -1; g <= 1; g++)
        {
            var pos88 = new Vector3(g * 300, TerrainHeightmap.GetHeight(g * 300, axisGunZ), axisGunZ);
            var gun88 = new TankComponent
            {
                Type = TankType.Flak88, PlatoonId = 11,
                MaxSpeed = 0f, TurnRate = 0f, TurretTurnRate = 0f,
                GunRange = 1200f, GunDamage = 180f, ReloadTime = 4.0f,
                ArmorFront = 15f, ArmorSide = 5f, Penetration = 200f,
                Commander = CommanderPersonality.Methodical, CommanderName = "Flak Crew",
                TargetTank = Entity.Null, TacState = TacticalState.Halted
            };
            _world.Create(
                new Transform(pos88) { Scale = new Vector3(gunScale),
                    Rotation = Quaternion.CreateFromYawPitchRoll(MathF.PI, 0, 0) },
                new MeshRenderer("Assets/Models/env_at_gun_88.glb") { Color = new Vector4(0.70f, 0.62f, 0.40f, 1.0f) },
                new Health(120f), gun88,
                new Faction(FactionType.Red),
                new AIBehavior { IsInFormation = true, HasFormationTarget = true, FormationTarget = pos88 },
                new Weapon(WeaponType.HeavyCannon, 1200f, 180f, 4.0f, 250f)
            );
        }
        Console.WriteLine("[SCENE] 🔫 Axis 88mm AT guns deployed (x3)");

        // Allied: Three 17-pounder AT guns
        float alliedGunZ = 1575f;
        for (int g = -1; g <= 1; g++)
        {
            var pos17 = new Vector3(g * 300, TerrainHeightmap.GetHeight(g * 300, alliedGunZ), alliedGunZ);
            var gun17 = new TankComponent
            {
                Type = TankType.QF17Pdr, PlatoonId = 12,
                MaxSpeed = 0f, TurnRate = 0f, TurretTurnRate = 0f,
                GunRange = 1300f, GunDamage = 185f, ReloadTime = 3.5f,
                ArmorFront = 12f, ArmorSide = 4f, Penetration = 210f,
                Commander = CommanderPersonality.Methodical, CommanderName = "AT Crew",
                TargetTank = Entity.Null, TacState = TacticalState.Halted
            };
            _world.Create(
                new Transform(pos17) { Scale = new Vector3(gunScale),
                    Rotation = Quaternion.CreateFromYawPitchRoll(0, 0, 0) },
                new MeshRenderer("Assets/Models/env_at_gun_17pdr.glb") { Color = new Vector4(0.40f, 0.55f, 0.30f, 1.0f) },
                new Health(100f), gun17,
                new Faction(FactionType.Blue),
                new AIBehavior { IsInFormation = true, HasFormationTarget = true, FormationTarget = pos17 },
                new Weapon(WeaponType.HeavyCannon, 1300f, 185f, 3.5f, 250f)
            );
        }
        Console.WriteLine("[SCENE] 🔫 Allied 17-pdr AT guns deployed (x3)");
    }

    private static void PlaceHill(Vector3 pos, float radius, float peakHeight, string modelPath)
    {
        // NOTE: Hill GLB visual models removed — they rendered as giant white domes.
        // The heightmap deformation below still creates real terrain elevation.

        // Physics (Gaussian Add to Heightmap)
        // H(x,z) += peakHeight * exp(-dist^2 / radius^2)
        // We iterate over the affected grid area
        int gridSize = 400; // Match CreateBattlefield subdivision
        float tileSize = 20.0f;
        float halfSize = gridSize * tileSize / 2.0f;

        int minX = (int)((pos.X - radius + halfSize) / tileSize);
        int maxX = (int)((pos.X + radius + halfSize) / tileSize);
        int minZ = (int)((pos.Z - radius + halfSize) / tileSize);
        int maxZ = (int)((pos.Z + radius + halfSize) / tileSize);

        minX = Math.Max(0, minX); maxX = Math.Min(gridSize, maxX);
        minZ = Math.Max(0, minZ); maxZ = Math.Min(gridSize, maxZ);

        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                // World pos of this grid node
                float wx = x * tileSize - halfSize;
                float wz = z * tileSize - halfSize;
                float distSq = (wx - pos.X)*(wx - pos.X) + (wz - pos.Z)*(wz - pos.Z);
                
                if (distSq < radius * radius)
                {
                    float h = peakHeight * MathF.Exp(-distSq / (radius * radius * 0.5f)); // Sharper peak to match model
                    float oldH = TerrainHeightmap.GetHeightGrid(x, z);
                    TerrainHeightmap.SetHeight(x, z, Math.Max(oldH, h)); // Combine hills (Max or Add? Max usually better for terrain)
                }
            }
        }
    }

    private static void PlaceRoadNetwork()
    {
        // Key supply roads only — not every village needs a connection
        var roadColor = new Vector4(0.55f, 0.35f, 0.15f, 1); // Warm brown dirt road
        
        // Village positions (12km map):
        var connections = new (Vector3 from, Vector3 to)[] {
            // Direct connections between nearby villages (no center hub)
            (new Vector3(-1500,0,-1050), new Vector3(2550,0,-1650)),   // Dubrovka -> Komsomolsk
            (new Vector3(-2100,0,1650), new Vector3(1950,0,1275)),     // Prokhorovka -> Oktjabrskij
            (new Vector3(-1500,0,-1050), new Vector3(-2100,0,1650)),   // Dubrovka -> Prokhorovka
            (new Vector3(1950,0,1275), new Vector3(2550,0,-1650)),     // Oktjabrskij -> Komsomolsk
            // N-S supply routes through inner ring
            (new Vector3(-1500,0,-1050), new Vector3(-1200,0,-5400)),  // Dubrovka -> Zarya
            (new Vector3(1950,0,1275), new Vector3(1200,0,5400)),      // Oktjabrskij -> Petrovka
            // Outer spokes
            (new Vector3(-1500,0,-1050), new Vector3(-4650,0,-3750)),  // Dubrovka -> Kursavka
            (new Vector3(1950,0,1275), new Vector3(4650,0,3750)),      // Oktjabrskij -> Novgorod
            (new Vector3(-2100,0,1650), new Vector3(-5400,0,0)),       // Prokhorovka -> Svetlograd
            (new Vector3(2550,0,-1650), new Vector3(5400,0,0)),        // Komsomolsk -> Krasnoye
            // Flanking roads
            (new Vector3(-900,0,2550), new Vector3(-3750,0,4800)),     // Olkhovatka -> Ivanovka
            (new Vector3(1050,0,-2250), new Vector3(3750,0,-4800)),    // Teploye -> Stalinsk
            // E-W lateral supply
            (new Vector3(-5400,0,0), new Vector3(-4650,0,-3750)),      // Svetlograd -> Kursavka
            (new Vector3(5400,0,0), new Vector3(4650,0,3750)),         // Krasnoye -> Novgorod
        };
        
        // Winding countryside roads — segmented with random lateral offsets
        var roadRnd = new Random(42); // Deterministic seed for road curves
        foreach (var (from, to) in connections)
        {
            Vector3 fullDir = to - from;
            float totalLength = fullDir.Length();
            if (totalLength < 1f) continue;
            
            Vector3 forward = Vector3.Normalize(fullDir);
            Vector3 perp = new Vector3(-forward.Z, 0, forward.X); // Perpendicular for lateral offset
            
            // Break into segments — more segments for longer roads
            int segments = Math.Max(6, (int)(totalLength / 300f));
            
            // Generate waypoints with random lateral wobble
            var waypoints = new Vector3[segments + 1];
            waypoints[0] = from;
            waypoints[segments] = to;
            for (int i = 1; i < segments; i++)
            {
                float t = (float)i / segments;
                Vector3 straight = Vector3.Lerp(from, to, t);
                // Random lateral offset — countryside roads meander
                float wobble = (float)(roadRnd.NextDouble() * 60 - 30); // ±30m drift
                waypoints[i] = straight + perp * wobble;
            }
            
            // Render each segment as a small cube
            var rutColor = new Vector4(0.38f, 0.22f, 0.08f, 1);
            for (int i = 0; i < segments; i++)
            {
                Vector3 segStart = waypoints[i];
                Vector3 segEnd = waypoints[i + 1];
                Vector3 segDir = segEnd - segStart;
                float segLen = segDir.Length();
                if (segLen < 0.5f) continue;
                
                segDir = Vector3.Normalize(segDir);
                float segYaw = MathF.Atan2(segDir.X, segDir.Z);
                Vector3 segMid = (segStart + segEnd) * 0.5f;
                float y = TerrainHeightmap.GetHeight(segMid.X, segMid.Z) + 0.5f;
                
                // Road surface
                _world.Create(
                    new Transform(new Vector3(segMid.X, y, segMid.Z)) { 
                        Scale = new Vector3(8f, 0.1f, segLen + 2f), // 8m wide + slight overlap
                        Rotation = Quaternion.CreateFromYawPitchRoll(segYaw, 0, 0) 
                    },
                    new MeshRenderer("cube") { Color = roadColor });
                
                // Tire ruts
                Vector3 segPerp = new Vector3(-segDir.Z, 0, segDir.X);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 rutMid = segMid + segPerp * (side * 2.2f);
                    float rutY = TerrainHeightmap.GetHeight(rutMid.X, rutMid.Z) + 0.6f;
                    _world.Create(
                        new Transform(new Vector3(rutMid.X, rutY, rutMid.Z)) { 
                            Scale = new Vector3(1.5f, 0.1f, segLen + 2f),
                            Rotation = Quaternion.CreateFromYawPitchRoll(segYaw, 0, 0) 
                        },
                        new MeshRenderer("cube") { Color = rutColor });
                }
            }
        }
    }


    private static void PlaceVillage(Vector3 center, int count, Random rnd)
    {
        string[] bldg = { "Assets/Models/env_building_ruined.glb", "Assets/Models/env_building_ruined_v2.glb" };
        for (int i=0; i<count; i++)
        {
            float bx = center.X + (float)(rnd.NextDouble()*300 - 150);
            float bz = center.Z + (float)(rnd.NextDouble()*300 - 150);
            float by = TerrainHeightmap.GetHeight(bx, bz);
            float scale = 8f + (float)rnd.NextDouble()*4f;
            _world.Create(new Transform(new Vector3(bx, by, bz)) { 
                Scale = new Vector3(scale, scale * 0.8f, scale),
                Rotation = Quaternion.CreateFromYawPitchRoll((float)rnd.NextDouble()*6f, 0, 0)
            }, new ModelComponent(bldg[i%2], new Vector4(1,1,1,1)));
            BattlefieldObstacles.AddSolid(new Vector3(bx, by+5f, bz), new Vector3(scale/2, 5f, scale/2));
        }
        
        // Add Floating Label
        var lc = new Vector4(0.7f, 0.8f, 0.5f, 0.9f);
        _world.Create(new Transform(center + Vector3.UnitY*15f), new FloatingText("VILLAGE", center + Vector3.UnitY*15f, lc, 5000f));
    }


    private static void SpawnAxisForce(GameEngine engine)
    {
        // Panzerkeil (wedge) formation — spread across full 8km battlefield
        // Scouts removed — tanks have direct visual contact
        SpawnPlatoon(engine, TankType.PanzerIII, 3, 5, FactionType.Red, new Vector3(2000, 0, -2200), 600f);    // Fast light right
        SpawnPlatoon(engine, TankType.PanzerIV,  3, 3, FactionType.Red, new Vector3(3200, 0, -2800), 600f);    // Medium flanking far right
        SpawnPlatoon(engine, TankType.Panther,   4, 2, FactionType.Red, new Vector3(-2400, 0, -2600), 600f);   // Main battle line left
        SpawnPlatoon(engine, TankType.StuGIII,   3, 4, FactionType.Red, new Vector3(-3600, 0, -3200), 500f);   // Assault guns wide left
        SpawnPlatoon(engine, TankType.TigerI,    2, 1, FactionType.Red, new Vector3(0, 0, -3800), 800f);       // Heavy support rear center
    }

    private static void SpawnAlliedForce(GameEngine engine)
    {
        // Allied assault — spread across full 8km battlefield
        // Scouts removed — tanks have direct visual contact
        SpawnPlatoon(engine, TankType.Churchill,3, 6, FactionType.Blue, new Vector3(-2000, 0, 2200), 600f);    // Heavy center left
        SpawnPlatoon(engine, TankType.T34_85,  4, 7, FactionType.Blue, new Vector3(-3200, 0, 2800), 600f);     // Fast left flank
        SpawnPlatoon(engine, TankType.Sherman, 3, 8, FactionType.Blue, new Vector3(2400, 0, 2600), 600f);      // Medium right flank
        SpawnPlatoon(engine, TankType.Firefly, 3, 9, FactionType.Blue, new Vector3(-800, 0, 3200), 600f);      // Snipers center-left
        SpawnPlatoon(engine, TankType.Cromwell,2,10, FactionType.Blue, new Vector3(3600, 0, 3200), 500f);      // Fast cruisers wide right
    }

    private static void SpawnInfantryDefenses(GameEngine engine, Random rnd)
    {
        // Axis infantry at fortification lines (Z = -2400 and -4800)
        float[] axisLines = { -2400f, -4800f };
        foreach (float lineZ in axisLines)
        {
            // 3 MG42 nests spread across the line
            for (int i = -1; i <= 1; i++)
            {
                float x = i * 1200 + (float)(rnd.NextDouble() * 150 - 75);
                var pos = new Vector3(x, TerrainHeightmap.GetHeight(x, lineZ), lineZ);
                SpawnInfantryUnit(engine, TankType.InfantryMG42, FactionType.Red, pos, 20);
            }
            // 2 Panzerfaust AT teams on flanks
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * 1800 + (float)(rnd.NextDouble() * 120 - 60);
                var pos = new Vector3(x, TerrainHeightmap.GetHeight(x, lineZ), lineZ);
                SpawnInfantryUnit(engine, TankType.InfantryPanzerfaust, FactionType.Red, pos, 21);
            }
        }

        // Allied infantry at fortification lines (Z = 2400 and 4800)
        float[] alliedLines = { 2400f, 4800f };
        foreach (float lineZ in alliedLines)
        {
            // 3 Bren MG teams spread across the line
            for (int i = -1; i <= 1; i++)
            {
                float x = i * 1200 + (float)(rnd.NextDouble() * 150 - 75);
                var pos = new Vector3(x, TerrainHeightmap.GetHeight(x, lineZ), lineZ);
                SpawnInfantryUnit(engine, TankType.InfantryBren, FactionType.Blue, pos, 22);
            }
            // 2 PIAT AT teams on flanks
            for (int i = -1; i <= 1; i += 2)
            {
                float x = i * 1800 + (float)(rnd.NextDouble() * 120 - 60);
                var pos = new Vector3(x, TerrainHeightmap.GetHeight(x, lineZ), lineZ);
                SpawnInfantryUnit(engine, TankType.InfantryPIAT, FactionType.Blue, pos, 23);
            }
        }

        Console.WriteLine("[SCENE] 🪖 Infantry defenses deployed: 6 MG42 + 4 Panzerfaust (Axis), 6 Bren + 4 PIAT (Allied)");
    }

    private static void SpawnInfantryUnit(GameEngine engine, TankType type, FactionType faction, Vector3 pos, int platoonId)
    {
        var inf = TankComponent.Create(type);
        inf.PlatoonId = platoonId;
        inf.Commander = CommanderPersonality.Methodical;
        inf.CommanderName = type switch {
            TankType.InfantryMG42 => "MG42 Crew",
            TankType.InfantryBren => "Bren Team",
            TankType.InfantryPanzerfaust => "Panzerfaust Team",
            TankType.InfantryPIAT => "PIAT Team",
            _ => "Infantry"
        };
        inf.TacState = TacticalState.Halted; // Infantry doesn't move

        float yaw = faction == FactionType.Red ? 0f : MathF.PI;
        Vector4 color = faction == FactionType.Red
            ? new Vector4(0.65f, 0.58f, 0.40f, 1.0f)  // Axis: khaki
            : new Vector4(0.45f, 0.55f, 0.35f, 1.0f); // Allies: olive

        string meshId = type switch {
            TankType.InfantryMG42 or TankType.InfantryBren => "Assets/Models/sandbag_wall.glb",
            _ => "Assets/Models/sandbag_wall.glb"
        };

        engine.World.Create(
            new Transform(pos) {
                Scale = new Vector3(4f),
                Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0)
            },
            new MeshRenderer(meshId) { Color = color },
            new Health(GetTankHealth(type)),
            inf,
            new Faction(faction),
            new AIBehavior { IsInFormation = true, HasFormationTarget = true, FormationTarget = pos },
            new Weapon(WeaponType.HeavyCannon, inf.GunRange, inf.GunDamage, inf.ReloadTime, 150f)
        );
    }

    private static void SpawnPlatoon(GameEngine engine, TankType type, int count, int platoonId,
        FactionType faction, Vector3 center, float spacing)
    {
        // Assign commander personality based on platoon
        var (commander, name) = platoonId switch
        {
            1  => (CommanderPersonality.Blitzkrieg, "Guderian"),
            2  => (CommanderPersonality.DesertFox,  "Rommel"),
            3  => (CommanderPersonality.Methodical, "Von Manstein"),
            4  => (CommanderPersonality.Blitzkrieg, "Wittmann"),
            5  => (CommanderPersonality.DesertFox,  "Knispel"),
            6  => (CommanderPersonality.Methodical, "Montgomery"),
            7  => (CommanderPersonality.DeepBattle, "Rotmistrov"),
            8  => (CommanderPersonality.BoldCharge, "Patton"),
            9  => (CommanderPersonality.Methodical, "Montgomery"),
            10 => (CommanderPersonality.BoldCharge, "Hobart"),
            11 => (CommanderPersonality.Blitzkrieg, "Recon Alfa"),
            12 => (CommanderPersonality.Blitzkrieg, "Recon Bravo"),
            _  => (CommanderPersonality.Methodical, "Unknown")
        };

        // Determine GLB model (hull is the main body)
        string meshId = $"Assets/Models/tank_{GetModelName(type)}_hull.glb";

        // Determine facing direction: Axis faces +Z (toward allies), Allies face -Z
        float yaw = faction == FactionType.Red ? 0f : MathF.PI;

        // Tank colors by faction — BOLD, instantly distinguishable
        Vector4 color = faction == FactionType.Red
            ? new Vector4(1.0f, 0.82f, 0.40f, 1.0f)   // Axis: bright desert yellow / dunkelgelb
            : new Vector4(0.30f, 0.60f, 0.22f, 1.0f);  // Allies: deep forest green

        for (int i = 0; i < count; i++)
        {
            // Spread tanks laterally
            float xOffset = (i - (count - 1) / 2.0f) * spacing;
            Vector3 pos = center + new Vector3(xOffset, 0, 0);

            var tank = TankComponent.Create(type);
            tank.PlatoonId = platoonId;
            tank.Commander = commander;
            tank.CommanderName = name;
            tank.SpawnPosition = pos;
            tank.MaxAdvanceRadius = 8000f; // Zone leash — 8km from spawn on 12km map (must exceed spawn-to-center gap)

            var entity = engine.World.Create(
                new Transform(pos) {
                    Scale = type switch {
                        TankType.Kubelwagen => new Vector3(4.0f),     // Scout vehicles
                        TankType.WillysJeep => new Vector3(4.0f),     // Scout vehicles
                        TankType.StuGIII => new Vector3(3.0f, 3.45f, 3.0f),  // StuG slight Y boost
                        _ => new Vector3(3.0f)                        // Standard tanks
                    },
                    Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0)
                },
                new MeshRenderer(meshId) { Color = color },
                new RigidBody(BodyType.Kinematic) { Mass = 30000f },
                new Collider(ColliderType.Box, new Vector3(12f, 9f, 24f)),
                new Health(GetTankHealth(type)),
                tank,
                new Faction(faction),
                new AIBehavior {
                    IsInFormation = true,
                    HasFormationTarget = true,
                    FormationTarget = pos + new Vector3(0, 0, faction == FactionType.Red ? 3000f : -3000f) // Push 3km toward center on 12km map
                },
                new Weapon(WeaponType.HeavyCannon, tank.GunRange, tank.GunDamage, tank.ReloadTime, 250f)
            );

            // === TURRET CHILD ENTITY (all except casemate/turretless vehicles) ===
            bool hasTurret = type != TankType.StuGIII && type != TankType.Kubelwagen && type != TankType.WillysJeep;
            if (hasTurret)
            {
                var (turretOffset, turretSize, barrelLen) = GetTurretDimensions(type);
                Vector4 turretColor = color; // Match hull faction color

                var turretMeshId = $"Assets/Models/tank_{GetModelName(type)}_turret.glb";
                var scaledTurretOffset = turretOffset * 3f;
                var turretEntity = engine.World.Create(
                    new Transform(pos + scaledTurretOffset) { Scale = new Vector3(3f) },
                    new MeshRenderer(turretMeshId) { Color = turretColor },
                    new TankDetail { ParentTank = entity, LocalOffset = scaledTurretOffset, IsTurret = true }
                );

                // (Gun barrel is now baked into the turret GLB for higher fidelity)
                // If we ever need a separate barrel, we can re-add it here.
            }

            // === TRACK / WHEEL ASSEMBLIES ===
            var trackMeshId = $"Assets/Models/tank_{GetModelName(type)}_track.glb";
            bool isScout = type == TankType.Kubelwagen || type == TankType.WillysJeep;
            
            if (isScout)
            {
                // Scout vehicles: single centered wheel assembly (4 car wheels baked into one GLB)
                engine.World.Create(
                    new Transform(pos) { Scale = new Vector3(3f), Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0) },
                    new MeshRenderer(trackMeshId) { Color = color },
                    new TankDetail { ParentTank = entity, LocalOffset = Vector3.Zero, IsTrack = true }
                );
            }
            else
            {
                // Tanks: two copies of single-side track GLB, offset left/right
                float hullWidth = GetHullWidth(type);
                float trackX = hullWidth * 0.48f * 3f; // Tighter fit against hull
                var trackColor = color;
                
                // Left track
                Vector3 leftOffset = new Vector3(-trackX, 0, 0);
                engine.World.Create(
                    new Transform(pos + Vector3.Transform(leftOffset, Quaternion.CreateFromYawPitchRoll(yaw, 0, 0)))
                        { Scale = new Vector3(3f), Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0) },
                    new MeshRenderer(trackMeshId) { Color = trackColor },
                    new TankDetail { ParentTank = entity, LocalOffset = leftOffset, IsTrack = true }
                );
                // Right track
                Vector3 rightOffset = new Vector3(trackX, 0, 0);
                engine.World.Create(
                    new Transform(pos + Vector3.Transform(rightOffset, Quaternion.CreateFromYawPitchRoll(yaw, 0, 0)))
                        { Scale = new Vector3(3f), Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0) },
                    new MeshRenderer(trackMeshId) { Color = trackColor },
                    new TankDetail { ParentTank = entity, LocalOffset = rightOffset, IsTrack = true }
                );
            }


            // Register first tank of platoon 1 as camera target
            if (platoonId == 1 && i == 0)
            {
                engine.RegisterPlayerEntity(0, entity);
                Console.WriteLine($"[TANK] 🎖 AXIS Commander ({type}) registered for camera 🎬");
            }
            if (platoonId == 6 && i == 0)
            {
                engine.RegisterPlayerEntity(1, entity);
                Console.WriteLine($"[TANK] 🎖 ALLIES Commander ({type}) registered for camera 🎬");
            }
        }

        Console.WriteLine($"[PLATOON] Spawned {count}x {type} for {faction} at {center}");
    }

    private static float GetTankHealth(TankType type) => type switch
    {
        // Axis
        TankType.TigerI    => 500f,
        TankType.Panther   => 400f,
        TankType.PanzerIV  => 300f,
        TankType.PanzerIII => 220f,
        TankType.StuGIII   => 340f,
        // Allies — buffed for balance
        TankType.Churchill => 650f,   // Heavy fortress
        TankType.T34_85    => 420f,   // Fast medium
        TankType.Sherman   => 380f,   // Reliable
        TankType.Firefly   => 370f,   // Glass cannon
        TankType.Cromwell  => 350f,   // Speed compensates
        TankType.Kubelwagen=> 60f,    // Scout car — fragile
        TankType.WillysJeep=> 50f,    // Scout jeep — fragile
        // Infantry
        TankType.InfantryMG42 => 70f,          // MG nest
        TankType.InfantryBren => 60f,          // Bren team
        TankType.InfantryPanzerfaust => 55f,   // AT team
        TankType.InfantryPIAT => 50f,          // AT team
        _ => 250f
    };

    // Turret dimensions: (offset from hull center, turret box size, barrel length)
    private static (Vector3 offset, Vector3 size, float barrelLen) GetTurretDimensions(TankType type) => type switch
    {
        TankType.TigerI    => (new Vector3(0, 1.5f, -0.5f), new Vector3(2.8f, 1.2f, 2.5f), 5.0f),
        TankType.Panther   => (new Vector3(0, 1.4f, -0.3f), new Vector3(2.6f, 1.1f, 2.4f), 5.5f),
        TankType.PanzerIV  => (new Vector3(0, 1.3f, 0f),    new Vector3(2.4f, 1.0f, 2.2f), 4.0f),
        TankType.PanzerIII => (new Vector3(0, 1.2f, 0f),    new Vector3(2.2f, 1.0f, 2.0f), 3.5f),
        TankType.Churchill => (new Vector3(0, 1.4f, -0.3f), new Vector3(2.4f, 1.0f, 2.2f), 4.0f),
        TankType.T34_85    => (new Vector3(0, 1.3f, 0f),    new Vector3(2.4f, 1.0f, 2.2f), 4.5f),
        TankType.Sherman   => (new Vector3(0, 1.4f, 0f),    new Vector3(2.4f, 1.2f, 2.2f), 4.0f),
        TankType.Firefly   => (new Vector3(0, 1.4f, 0f),    new Vector3(2.4f, 1.2f, 2.2f), 5.5f),
        TankType.Cromwell  => (new Vector3(0, 1.3f, 0f),    new Vector3(2.3f, 1.0f, 2.1f), 4.0f),
        _                  => (new Vector3(0, 1.3f, 0f),    new Vector3(2.4f, 1.0f, 2.2f), 4.0f)
    };

    private static (float width, float height, float length) GetTrackDimensions(TankType type) => type switch
    {
        TankType.TigerI    => (0.7f, 0.8f, 7.5f),
        TankType.Panther   => (0.6f, 0.7f, 7.0f),
        TankType.PanzerIV  => (0.5f, 0.6f, 6.0f),
        TankType.PanzerIII => (0.5f, 0.6f, 5.5f),
        TankType.StuGIII   => (0.5f, 0.6f, 6.0f),
        TankType.Churchill => (0.65f, 0.75f, 6.5f),
        TankType.T34_85    => (0.6f, 0.7f, 6.5f),
        TankType.Sherman   => (0.6f, 0.7f, 6.0f),
        TankType.Firefly   => (0.6f, 0.7f, 6.0f),
        TankType.Cromwell  => (0.6f, 0.6f, 6.5f),
        _                  => (0.5f, 0.6f, 6.0f)
    };

    private static float GetHullWidth(TankType type) => type switch
    {
        TankType.TigerI    => 3.8f,
        TankType.Panther   => 3.6f,
        TankType.PanzerIV  => 3.2f,
        TankType.PanzerIII => 3.0f,
        TankType.StuGIII   => 3.2f,
        TankType.Churchill => 3.4f,
        TankType.T34_85    => 3.2f,
        TankType.Sherman   => 3.0f,
        TankType.Firefly   => 3.0f,
        TankType.Cromwell  => 3.2f,
        _                  => 3.0f
    };

    private static string GetModelName(TankType type) => type switch
    {
        TankType.TigerI    => "tiger_i",
        TankType.Panther   => "panther",
        TankType.PanzerIV  => "panzeriv",
        TankType.PanzerIII => "panzeriii",
        TankType.StuGIII   => "stugiii",
        TankType.Churchill => "churchill",
        TankType.T34_85    => "t34_85",
        TankType.Sherman   => "sherman",
        TankType.Firefly   => "firefly",
        TankType.Cromwell  => "cromwell",
        TankType.Kubelwagen=> "kubelwagen",
        TankType.WillysJeep=> "willys_jeep",
        TankType.InfantryMG42 => "infantry_mg42",
        TankType.InfantryBren => "infantry_bren",
        TankType.InfantryPanzerfaust => "infantry_panzerfaust",
        TankType.InfantryPIAT => "infantry_piat",
        _                  => "sherman"
    };

    /// <summary>
    /// Simple hash-based coherent noise for terrain generation. 
    /// Produces smooth values in [-1, 1] range.
    /// Must match terrain_generator.py exactly.
    /// </summary>
    private static float SmoothNoise(float x, float z)
    {
        // Integer cell coords
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        float fx = x - ix;
        float fz = z - iz;

        // Smoothstep interpolation
        float sx = fx * fx * (3f - 2f * fx);
        float sz = fz * fz * (3f - 2f * fz);

        // Hash corners
        float n00 = Hash(ix, iz);
        float n10 = Hash(ix + 1, iz);
        float n01 = Hash(ix, iz + 1);
        float n11 = Hash(ix + 1, iz + 1);

        // Bilinear interpolation with smoothstep
        float n0 = n00 + (n10 - n00) * sx;
        float n1 = n01 + (n11 - n01) * sx;
        return n0 + (n1 - n0) * sz;
    }

    private static float Hash(int x, int z)
    {
        int n = x * 374761393 + z * 668265263;
        n = (n ^ (n >> 13)) * 1274126177;
        return (n & 0x7FFFFFFF) / (float)0x7FFFFFFF * 2f - 1f;
    }
}
