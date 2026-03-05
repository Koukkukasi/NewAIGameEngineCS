using System;
using Arch.Core;
using Engine;
using Engine.ECS.Systems;
using Engine.Services;
using MaritimeGame.Services;
using MaritimeGame.Systems;
using Shared.Components;
using System.Numerics;
using System.Linq;

namespace MaritimeGame
{
    internal class Program
    {
        private static World _world;

        private static void Main(string[] args)
        {
            Console.Title = "[MARITIME] Command & Conquer";
            Console.WriteLine("Initializing Maritime Operations...");

            bool isTurbo = args.Contains("-turbo");

            using var engine = new GameEngine("Maritime Command", 1920, 1080, isTurbo);
            _world = engine.World;
            engine.DisableAutoRespawn = true;
            engine.IsMaritimeMode = true; // ⚓ Skip dungeon crawler systems

            // Register Maritime Systems (Initial container)
            var fleetSys = new FleetCommandSystem(engine.World);
            // engine.Systems.Add(fleetSys); // MOVED to post-initialize to prevent wipe 🛡️

            BattleOutcomeSystem battleOutcomeSys = null!;

            engine.OnLoad += () =>
            {
                CreateMaritimeEnvironment(engine);
            };

            // 🔄 R KEY RESET — re-spawn entire naval theater
            engine.WorldReset += () =>
            {
                // Clear all static UI state from previous battle
                BattleLog.Clear();
                BattleState.IsBattleOver = false;
                BattleState.WinnerName = "";
                BattleState.RedAlive = 0; BattleState.RedTotal = 0;
                BattleState.BlueAlive = 0; BattleState.BlueTotal = 0;
                BattleState.RedHPPercent = 1f; BattleState.BlueHPPercent = 1f;
                BattleState.RedKills = 0; BattleState.BlueKills = 0;
                BattleState.BattleTime = 0;
                BattleState.TimeScale = 1.0f;
                BattleState.SlowMoTimer = 0;
                BattleState.ShakeIntensity = 0; BattleState.ShakeTimer = 0;
                BattleState.ResetScoreSummary();
                BattleState.ClearRecon();
                BattleState.ClearIntel();
                CommsLog.Clear();

                // Reset instance state on systems
                battleOutcomeSys.ResetBattleState();

                CreateMaritimeEnvironment(engine);
                Console.WriteLine("[RESET] 🔄 Naval theater reset — new battle starting!");
            };

            try 
            {
                engine.Initialize();
                
                // ⚓ MARITIME MODE: Disable RPG auto-respawn (ships have their own spawning logic)
                engine.DisableAutoRespawn = true;
                
                // Configure UI for Naval Ops (Hide RPG elements) 🛳️
                var uiSys = engine.Systems.OfType<UISystem>().FirstOrDefault();
                if (uiSys != null) uiSys.IsTacticalMode = true;

                // Register Naval Systems (Post-Initialize because they need Physics)
                var combatSys = new NavalCombatSystem(engine.World);
                var moveSys = new ShipMovementSystem(engine.World, engine.PhysicsSystem);
                var wakeSys = new WakeTrailSystem(engine.World, engine.PhysicsSystem);

                engine.Systems.Add(fleetSys); 
                engine.Systems.Add(combatSys);
                engine.Systems.Add(moveSys);
                engine.Systems.Add(wakeSys);
                engine.Systems.Add(new ShipDetailSystem(engine.World));
                engine.Systems.Add(new AircraftSystem(engine.World)); // ✈️ Bomber launch & control
                engine.Systems.Add(new ShipVFXSystem(engine.World)); // 🔥 Damage smoke/fire + wakes
                engine.Systems.Add(new AntiAircraftSystem(engine.World)); // 🔫 AA defense vs aircraft
                engine.Systems.Add(new SubmarineSystem(engine.World)); // 🐋 Submarine dive/surface/torpedo
                
                // 🧠 BRAIN INTEGRATION
                var brainSys = new MaritimeBrainSystem(engine.World);
                engine.Systems.Add(brainSys);

                // 🏆 BATTLE OUTCOME — sinking, win conditions, kill feed, fleet HUD
                battleOutcomeSys = new BattleOutcomeSystem(engine.World);
                engine.Systems.Add(battleOutcomeSys);

                Console.WriteLine("[MaritimeGame] Naval Combat & Physics Systems Active ⚔️🌊");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CRITICAL STARTUP ERROR] {ex.Message}");
                return;
            }


            // Manual Main Loop
            var watch = System.Diagnostics.Stopwatch.StartNew();
            double lastTime = watch.Elapsed.TotalSeconds;

            while (!engine.IsClosing)
            {
                double currentTime = watch.Elapsed.TotalSeconds;
                double dt = currentTime - lastTime;
                lastTime = currentTime;

                engine.ProcessEvents();
                engine.Update(dt);
                engine.Render();
            }
        }

        private static void CreateMaritimeEnvironment(GameEngine engine)
        {
            Console.WriteLine("[SCENE] ⚓ Generating Naval Arena...");
            // Map: 4000x4000 (Tile: 50.0) = 200000x200000 units (10x scale for WW2 naval)
            MaritimeMapCreator.Generate(engine, 4000, 4000, 50.0f); 
            
            // Spawn Fleets
            // Spawn Fleets (Manual Override for Engagement Testing ⚔️)
            // Center is ~ (100000, 0, 100000) — map is 200k x 200k
            Console.WriteLine($"[SCENE] Spawning Red Fleet at Z=96000...");
            Entity redFlagship = SpawnFleet(engine, 1, new Vector3(100000, 2, 96000), FactionType.Red);
            
            Console.WriteLine($"[SCENE] Spawning Blue Fleet at Z=104000...");
            Entity blueFlagship = SpawnFleet(engine, 3, new Vector3(100000, 2, 104000), FactionType.Blue);
            Console.WriteLine($"[SCENE] Both fleets spawned! (8km gap — scouts must detect enemy first)");
            
            // Fix Camera Target (Follow the Red Flagship) 🛰️
            _world.Query(new QueryDescription().WithAll<Camera, CameraFollow>(), (Entity e, ref CameraFollow follow) =>
            {
                follow.Target = redFlagship;
                follow.PivotOffset = Vector3.Zero; // Reset pivot
            });

            // ☀️ SUN — Large unlit golden sphere + glow ring
            _world.Create(
                new Transform(new Vector3(120000, 30000, 80000)) { Scale = new Vector3(3000) },
                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.95f, 0.6f, 1.0f), ShaderId = "unlit" }
            );
            // Sun glow (larger, faint)
            _world.Create(
                new Transform(new Vector3(120000, 30000, 80000)) { Scale = new Vector3(6000) },
                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.9f, 0.5f, 0.15f), ShaderId = "unlit" }
            );


            // (Clouds and haze removed — clean ocean view)

            // ✈️ Aircraft now launched ONLY from carriers (gated behind fog of war detection)

            // 🏝️ ATOLLS WITH AIRFIELDS — Behind each fleet (~5km back)
            Vector3 redAtollPos = new Vector3(98000, 0, 90000);   // Behind Red fleet
            Vector3 blueAtollPos = new Vector3(102000, 0, 110000); // Behind Blue fleet

            // Red Atoll (bottom-left) — added to fleet cycling via ShipComponent
            engine.World.Create(
                new Transform(redAtollPos) { Scale = new Vector3(1.0f) },
                new MeshRenderer("Assets/Models/atoll_airfield.glb") { Color = new Vector4(0.85f, 0.75f, 0.55f, 1.0f) },
                new ShipComponent { FleetId = 1, Type = ShipType.Carrier, Role = ShipRole.Atoll },
                new Health(99999.0f), // Atolls are indestructible
                new Faction(FactionType.Red)
            );
            Console.WriteLine($"[SCENE] 🏖️ Red Atoll spawned at {redAtollPos}");

            // Blue Atoll (top-right)
            engine.World.Create(
                new Transform(blueAtollPos) { Scale = new Vector3(1.0f) },
                new MeshRenderer("Assets/Models/atoll_airfield.glb") { Color = new Vector4(0.55f, 0.70f, 0.85f, 1.0f) },
                new ShipComponent { FleetId = 3, Type = ShipType.Carrier, Role = ShipRole.Atoll },
                new Health(99999.0f),
                new Faction(FactionType.Blue)
            );
            Console.WriteLine($"[SCENE] 🏖️ Blue Atoll spawned at {blueAtollPos}");

            // 🛩️ CORSAIR FIGHTERS — 4 per atoll, CAP orbit
            SpawnCorsairWing(engine, 1, FactionType.Red, redAtollPos);
            SpawnCorsairWing(engine, 3, FactionType.Blue, blueAtollPos);

            // 🔭 PBY CATALINA SCOUTS — 2 per fleet, launched from fleet positions
            SpawnCatalinaScouts(engine, 1, FactionType.Red, new Vector3(100000, 2, 96000));
            SpawnCatalinaScouts(engine, 3, FactionType.Blue, new Vector3(100000, 2, 104000));

            Console.WriteLine("[SCENE] ⚓ Maritime scene complete: Sun, clouds, haze, aircraft, atolls spawned.");
        }

        /// <summary>
        /// Force-spawn a wing of aircraft for a fleet
        /// </summary>
        private static void SpawnAircraftWing(GameEngine engine, int fleetId, FactionType faction, Vector3 basePos)
        {
            var rnd = new Random(fleetId);
            Vector4 color = faction == FactionType.Red
                ? new Vector4(1.0f, 0.5f, 0.4f, 1.0f)
                : new Vector4(0.4f, 0.5f, 1.0f, 1.0f);

            for (int i = 0; i < 3; i++) // 3 aircraft per carrier
            {
                Vector3 offset = new Vector3(rnd.Next(-200, 200), rnd.Next(60, 100), rnd.Next(-200, 200));
                // Use aircraft fleet: Red=2, Blue=4
                int aircraftFleetId = (faction == FactionType.Red) ? 2 : 4;
                engine.World.Create(
                    new Transform(basePos + offset) { Scale = new Vector3(3.0f) }, // Match carrier-launched size
                    new MeshRenderer("Assets/Models/aircraft_bomber_v7.glb") { Color = color, ShaderId = "lit" },
                    new AircraftComponent(0, aircraftFleetId, faction, basePos),
                    new Health(30.0f)
                );
            }
            Console.WriteLine($"[AIRCRAFT] ✈️ Force-spawned 3 aircraft for Fleet {fleetId}");
        }

        /// <summary>
        /// Spawn a wing of F4U Corsair fighters from an atoll airfield
        /// </summary>
        private static void SpawnCorsairWing(GameEngine engine, int fleetId, FactionType faction, Vector3 atollPos)
        {
            var rnd = new Random(fleetId * 7 + 42);
            // F4U Corsair — Bright faction colors for visibility against ocean
            Vector4 color = faction == FactionType.Red
                ? new Vector4(0.75f, 0.65f, 0.50f, 1.0f)   // Light tan/khaki (Red fighters)
                : new Vector4(0.70f, 0.72f, 0.75f, 1.0f);  // Light grey (Blue fighters)

            int aircraftFleetId = (faction == FactionType.Red) ? 2 : 4;

            for (int i = 0; i < 4; i++)
            {
                // Stagger around atoll at patrol altitude in a wide circle
                float angle = i * MathF.PI / 2.0f; // 90° apart
                float orbitR = 1500.0f;             // 1.5km orbit radius
                Vector3 patrolPos = atollPos + new Vector3(
                    MathF.Cos(angle) * orbitR,
                    500.0f + rnd.Next(-20, 20),     // ~500m altitude with jitter
                    MathF.Sin(angle) * orbitR
                );

                engine.World.Create(
                    new Transform(patrolPos) { Scale = new Vector3(2.0f) },
                    new MeshRenderer("Assets/Models/aircraft_corsair_v2.glb") { Color = color, ShaderId = "lit" },
                    AircraftComponent.CreateFighter(aircraftFleetId, faction, atollPos),
                    new Health(40.0f) // Fighters are tougher than bombers
                );
            }
            Console.WriteLine($"[AIRCRAFT] 🛩️ Spawned 4 Corsair fighters for Fleet {fleetId} at atoll {atollPos}");
        }

        /// <summary>
        /// Spawn PBY Catalina scout planes — long-range patrol for fleet detection
        /// </summary>
        private static void SpawnCatalinaScouts(GameEngine engine, int fleetId, FactionType faction, Vector3 launchPos)
        {
            // Catalina colors — distinctive grey/olive for scout planes
            // Catalina colors — bright and distinctive so you can see them!
            Vector4 color = faction == FactionType.Red
                ? new Vector4(0.9f, 0.85f, 0.6f, 1.0f)   // Bright sand/yellow (Red scouts)
                : new Vector4(0.7f, 0.85f, 1.0f, 1.0f);  // Bright sky blue (Blue scouts)

            int aircraftFleetId = (faction == FactionType.Red) ? 2 : 4;
            Vector3 searchDir = faction == FactionType.Red ? Vector3.UnitZ : -Vector3.UnitZ;

            for (int i = 0; i < 2; i++)
            {
                // Spawn close to fleet so they're visible departing
                float lateralOffset = (i == 0) ? -500f : 500f;
                Vector3 scoutPos = launchPos + searchDir * 500f + new Vector3(lateralOffset, 200f, 0);

                engine.World.Create(
                    new Transform(scoutPos) { Scale = new Vector3(3.0f) }, // Visible scout plane
                    new MeshRenderer("Assets/Models/aircraft_bomber_v7.glb") { Color = color, ShaderId = "lit" },
                    AircraftComponent.CreateScout(aircraftFleetId, faction, launchPos),
                    new Health(50.0f),
                    new Faction(faction) // Required for system queries!
                );
            }
            Console.WriteLine($"[AIRCRAFT] 🔭 Spawned 2 Catalina scouts for Fleet {fleetId} at {launchPos}");
        }

        private static Entity SpawnFleet(GameEngine engine, int fleetId, Vector3 origin, FactionType faction)
        {
            Entity flagship = Entity.Null;
            Vector3 fwd = FleetHelper.IsRedSide(fleetId) ? Vector3.UnitZ : -Vector3.UnitZ;
            Vector3 right = Vector3.Cross(fwd, Vector3.UnitY);

            // === TACTICAL FORMATION SPAWN ===
            // Ships spawn already in their tactical positions, not a column.
            // 'origin' = center of the battleship line (the front)
            // 'fwd' = direction toward enemy
            // 'right' = perpendicular (broadside direction)
            float shipGap = 2500.0f; // Lateral spacing between ships (prevent overlap, was 1000)

            int totalShips = 0;

            // 1. BATTLESHIPS: Front broadside line (2 ships, 50% of original 3)
            flagship = SpawnShip(engine, fleetId, origin + right * (-0.5f * shipGap), ShipType.Battleship, faction, true);
            SpawnShip(engine, fleetId, origin + right * (0.5f * shipGap), ShipType.Battleship, faction);
            totalShips += 2;

            // 2. CARRIERS: Protected rear, 800u behind (1 ship, 50% of original 2)
            float carrierBack = -800.0f;
            SpawnShip(engine, fleetId, origin + fwd * carrierBack, ShipType.Carrier, faction);
            totalShips += 1;

            // 3. CRUISERS: Escort screen, 400u behind (2 ships, 50% of original 4)
            float cruiserBack = -400.0f;
            for (int i = 0; i < 2; i++)
            {
                float lateralOffset = (i - 0.5f) * shipGap * 1.5f;
                SpawnShip(engine, fleetId, origin + fwd * cruiserBack + right * lateralOffset, ShipType.Cruiser, faction);
                totalShips++;
            }

            // 4. DESTROYERS: Forward ASW screen, 800u ahead (3 ships, 50% of original 6)
            float ddForward = 800.0f;
            for (int i = 0; i < 3; i++)
            {
                float lateralOffset = (i - 1.0f) * shipGap * 1.5f;
                SpawnShip(engine, fleetId, origin + fwd * ddForward + right * lateralOffset, ShipType.Destroyer, faction);
                totalShips++;
            }

            // 5. TORPEDO BOATS: Flanking wing (1 ship, ~33% of original 3)
            float tbForward = 600.0f;
            float tbFlank = 1000.0f;
            SpawnShip(engine, fleetId, origin + fwd * tbForward + right * tbFlank, ShipType.TorpedoBoat, faction);
            totalShips++;

            // 6. SUBMARINES: Stealth vanguard (2 ships, 50% of original 4)
            for (int i = 0; i < 2; i++)
            {
                float lateralOffset = (i - 0.5f) * 600.0f;
                SpawnShip(engine, fleetId, origin + fwd * 500.0f + right * lateralOffset, ShipType.Submarine, faction);
                totalShips++;
            }

            Console.WriteLine($"[FLEET] ⚓ Fleet {fleetId} ({faction}) TACTICAL FORMATION at {origin}, {totalShips} ships");
            return flagship;
        }

        private static Entity SpawnShip(GameEngine engine, int fleetId, Vector3 pos, ShipType type, FactionType faction, bool isFlagship = false)
        {
             ShipRole role = isFlagship ? ShipRole.Flagship : ShipRole.Escort;
             if (type == ShipType.Destroyer) role = ShipRole.Screening;

             Vector3 scale;
             float health;
             float mass;
             Weapon weapon;

             switch (type)
             {
                 case ShipType.Battleship:
                     scale = new Vector3(36.0f, 45.0f, 251.0f); // Match generated GLB size (Beam, Height, Length)
                     health = isFlagship ? 2000.0f : 1200.0f;
                     mass = isFlagship ? 45000.0f : 35000.0f;
                     weapon = new Weapon(WeaponType.HeavyCannon, 3000.0f, isFlagship ? 1200.0f : 800.0f, 2.0f, 1200.0f);
                     break;
                 case ShipType.Cruiser:
                     scale = new Vector3(24.0f, 35.0f, 205.0f);
                     health = 800.0f;
                     mass = 15000.0f;
                     weapon = new Weapon(WeaponType.LightCannon, 2700.0f, 300.0f, 0.6f, 1500.0f); // Near-BB range, less damage
                     break;
                 case ShipType.Destroyer:
                     scale = new Vector3(14.0f, 25.0f, 115.0f);
                     health = 400.0f;
                     mass = 2500.0f;
                     weapon = new Weapon(WeaponType.LightCannon, 1200.0f, 120.0f, 0.2f, 1400.0f);
                     break;
                 case ShipType.TorpedoBoat:
                     scale = new Vector3(7.0f, 8.0f, 35.0f);
                     health = 150.0f;
                     mass = 100.0f;
                     weapon = new Weapon(WeaponType.Torpedo, 1000.0f, 1600.0f, 10.0f, 400.0f);
                     break;
                 case ShipType.Submarine:
                     scale = new Vector3(8.0f, 12.0f, 67.0f);
                     health = 300.0f;
                     mass = 800.0f;
                     weapon = new Weapon(WeaponType.Torpedo, 1500.0f, 1600.0f, 8.0f, 400.0f);
                     break;
                 case ShipType.Carrier:
                     scale = new Vector3(38.0f, 40.0f, 265.0f);
                     health = 3000.0f;
                     mass = 35000.0f;
                     weapon = new Weapon(WeaponType.AntiAir, 800.0f, 2.0f, 1.5f, 1800.0f); // Light AA only — no offensive weapons
                     break;
                 default:
                     scale = new Vector3(10.0f, 10.0f, 50.0f); health = 100f; mass = 100f; weapon = new Weapon();
                     break;
             }

             // Scale might need adjustment for GLB models. 
             // Blender models were exported with size roughly matching, but let's test.
             // If GLB is 20 units long, and we scale by 8,5,20... it might be huge.
             // Reset scale to 1.0 initially or adjust for model size.
             // Let's assume models are Unit Size or close to dimensions.
             // Actually, created hull was Length/Width dimensions.
             // So Scale should be Vector3.One implies using the baked size.
             // But we used variables in Blender script to set size.
             // So Scale=1 is correct if we want that size.
             
             // Collider uses original dimensions
             Vector3 colliderSize = scale; 
             // 3x original dims for visibility, flatten Y for hull shape
             Vector3 shipScale = new Vector3(1.0f); // UNIFORM scale for GLB models

             // FLEET HULL COLORS — WW2 realistic naval greys
             Vector4 hullColor;
             if (faction == FactionType.Red)
             {
                 // IJN medium grey (Kure arsenal grey) — warm midtone 
                 hullColor = new Vector4(0.55f, 0.52f, 0.48f, 1.0f);
             }
             else
             {
                 // USN Measure 21 navy blue-grey — cool dark tone
                 hullColor = new Vector4(0.35f, 0.38f, 0.42f, 1.0f);
             }

             // Flagship: Slightly distinct variant
             if (role == ShipRole.Flagship) 
             {
                 hullColor = faction == FactionType.Red 
                     ? new Vector4(0.60f, 0.55f, 0.50f, 1.0f)  // Warmer grey flagship
                     : new Vector4(0.30f, 0.34f, 0.40f, 1.0f); // Darker navy flagship
             }

             // Per-type mesh — ALL ships now use real 3D GLB models! 🚢
             string meshId = type switch
             {
                 ShipType.Battleship  => "Assets/Models/ship_battleship_v24.glb",
                 ShipType.Cruiser     => "Assets/Models/ship_cruiser_v24.glb",
                 ShipType.Destroyer   => "Assets/Models/ship_destroyer_v24.glb",
                 ShipType.TorpedoBoat => "Assets/Models/ship_torpedo_boat_v24.glb",
                 ShipType.Submarine   => "Assets/Models/ship_submarine_v24.glb",
                 ShipType.Carrier     => "Assets/Models/ship_carrier_v24.glb",
                 _                    => "Assets/Models/ship_destroyer_v24.glb"
             };

             var entity = engine.World.Create(
                new Transform(pos) { Scale = shipScale, Rotation = Quaternion.CreateFromYawPitchRoll(FleetHelper.IsRedSide(fleetId) ? 0 : MathF.PI, 0, 0) },
                new MeshRenderer(meshId) { Color = hullColor }, // 🚢 Per-type model
                new RigidBody(BodyType.Dynamic) { Mass = mass },
                new Collider(ColliderType.Box, colliderSize),
                new Health(health),
                new ShipComponent { FleetId = fleetId, Role = role, TargetShipEntity = Entity.Null, Type = type },
                new Faction(faction),
                new AIBehavior { 
                    IsInFormation = true, 
                    HasFormationTarget = false,
                    FormationTarget = pos
                },
                weapon
             );

             // 🏴 FACTION MARKER — colored diamond floating above each ship
             {
                 Vector4 markerColor = faction == FactionType.Red
                     ? new Vector4(0.9f, 0.2f, 0.15f, 0.9f)   // Red diamond
                     : new Vector4(0.15f, 0.4f, 0.9f, 0.9f);  // Blue diamond
                 float markerHeight = type switch {
                     ShipType.Battleship => 55f,
                     ShipType.Carrier => 50f,
                     ShipType.Cruiser => 45f,
                     _ => 30f
                 };
                 engine.World.Create(
                     new Transform(pos + new Vector3(0, markerHeight, 0)) { Scale = new Vector3(4.0f, 6.0f, 4.0f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f) },
                     new MeshRenderer("cube") { Color = markerColor, ShaderId = "unlit" },
                     new ShipDetail { ParentShip = entity, LocalOffset = new Vector3(0, markerHeight, 0), IsTurret = false }
                 );
             }
              // ── Spawn independent turret entities that rotate toward targets ──
             // Offsets in game space: +Z = bow (after 180° model rotation)
             // Blender Y→Game -Z (then rotated 180° → +Z), Blender Z→Game Y
             var turretPositions = type switch
             {
                 ShipType.Battleship => new (Vector3 offset, int barrels, float barrelLen)[] {
                     (new Vector3(0, 12f, 95f),   2, 18f),   // Anton (bow, deck level)
                     (new Vector3(0, 15f, 70f),   2, 18f),   // Bruno (bow, superfiring)
                     (new Vector3(0, 15f, -70f),  2, 18f),   // Caesar (stern, superfiring)
                     (new Vector3(0, 12f, -95f),  2, 18f),   // Dora (stern, deck level)
                 },
                 ShipType.Cruiser => new (Vector3 offset, int barrels, float barrelLen)[] {
                     (new Vector3(0, 10f, 55f),   2, 12f),
                     (new Vector3(0, 13f, 40f),  2, 12f),
                     (new Vector3(0, 13f, -40f), 2, 12f),
                     (new Vector3(0, 10f, -55f),  2, 12f),
                 },
                 ShipType.Destroyer => new (Vector3 offset, int barrels, float barrelLen)[] {
                     (new Vector3(0, 5f, 35f),   1, 8f),    // Fwd A
                     (new Vector3(0, 6.5f, 25f), 1, 8f),    // Fwd B (superfiring)
                     (new Vector3(0, 6.5f, -25f),1, 8f),    // Aft X (superfiring)
                     (new Vector3(0, 5f, -35f),  1, 8f),    // Aft Y
                 },
                 ShipType.TorpedoBoat => new (Vector3 offset, int barrels, float barrelLen)[] {
                     (new Vector3(2.5f, 2f, 0f),  1, 4f),    // Starboard torpedo tube
                     (new Vector3(-2.5f, 2f, 0f), 1, 4f),    // Port torpedo tube
                 },
                 ShipType.Submarine => new (Vector3 offset, int barrels, float barrelLen)[] {
                     (new Vector3(1.5f, 1f, 30f),  1, 3f),   // Starboard bow tube
                     (new Vector3(-1.5f, 1f, 30f), 1, 3f),   // Port bow tube
                 },
                 _ => Array.Empty<(Vector3, int, float)>()
             };

             // Turret visual — dark steel to match hull
             Vector4 turretColor = new Vector4(0.35f, 0.35f, 0.38f, 1.0f);

             foreach (var (offset, barrels, barrelLen) in turretPositions)
             {
                 // Turret housing scale: width × height × depth
                 Vector3 turretSize = type switch {
                     ShipType.Battleship => new Vector3(14f, 6f, 12f),
                     ShipType.Cruiser    => new Vector3(10f, 5f, 9f),
                     ShipType.Destroyer  => new Vector3(4f, 3f, 4f),
                     _ => new Vector3(5f, 3f, 4f)
                 };

                 // AGGRESSIVE gap: turret bottom = offset.Y + 2 (clear of hull deck geometry)
                 Vector3 turretOffset = offset + new Vector3(0, turretSize.Y / 2f + 2f, 0);

                 var turretEntity = engine.World.Create(
                     new Transform(pos + turretOffset) { Scale = turretSize },
                     new MeshRenderer("cube") { Color = turretColor, ShaderId = "unlit" },
                     new ShipDetail { 
                         ParentShip = entity, 
                         LocalOffset = turretOffset, 
                         IsTurret = true,
                         TurretYaw = 0,
                         BarrelCount = barrels,
                         BarrelLength = barrelLen
                     }
                 );

                 // Spawn gun barrels as children of the turret entity
                 Vector4 barrelColor = new Vector4(0.2f, 0.2f, 0.22f, 1.0f); // Dark steel
                 float barrelRadius = type switch {
                     ShipType.Battleship => 1.2f,
                     ShipType.Cruiser    => 0.8f,
                     _ => 0.5f
                 };
                 // Barrel sits ON TOP of turret housing
                 float barrelY = turretSize.Y / 2f + barrelRadius / 2f;

                 if (barrels == 1)
                 {
                     // Single barrel — centered
                     engine.World.Create(
                         new Transform(pos + turretOffset + new Vector3(0, barrelY, barrelLen / 2f)) 
                             { Scale = new Vector3(barrelRadius, barrelRadius, barrelLen) },
                         new MeshRenderer("cube") { Color = barrelColor, ShaderId = "unlit" },
                         new ShipDetail { 
                             ParentShip = turretEntity, 
                             LocalOffset = new Vector3(0, barrelY, barrelLen / 2f),
                             IsTurret = false
                         }
                     );
                 }
                 else
                 {
                     // Dual barrels — offset ±spacing on X axis
                     float spacing = type switch {
                         ShipType.Battleship => 3.5f,
                         ShipType.Cruiser    => 2.5f,
                         _ => 1.5f
                     };
                     for (int b = 0; b < 2; b++)
                     {
                         float xOff = (b == 0) ? -spacing : spacing;
                         engine.World.Create(
                             new Transform(pos + turretOffset + new Vector3(xOff, barrelY, barrelLen / 2f))
                                 { Scale = new Vector3(barrelRadius, barrelRadius, barrelLen) },
                             new MeshRenderer("cube") { Color = barrelColor, ShaderId = "unlit" },
                             new ShipDetail { 
                                 ParentShip = turretEntity, 
                                 LocalOffset = new Vector3(xOff, barrelY, barrelLen / 2f),
                                 IsTurret = false
                             }
                         );
                     }
                 }
             }

             if (role == ShipRole.Flagship)
             {
                 string pName = FleetHelper.IsRedSide(fleetId) ? "RED" : "BLUE"; // Match "RED"/"BLUE" for RetargetCamera
                 // NOTE: Do NOT add Player component — it causes dungeon crawler systems (GameLogicSystem HUNTER AI,
                 // UISystem HUNTER text, CombatSystem role assignment) to pollute maritime entities.
                 // Camera targeting works via RegisterPlayerEntity() → _playerEntities dictionary.
                 int playerIndex = FleetHelper.IsRedSide(fleetId) ? 0 : 1; // Red=0, Blue=1
                 engine.RegisterPlayerEntity(playerIndex, entity); // Enable 1-2 selection 🎯
                 Console.WriteLine($"[FLEET] Flagship {pName} registered for camera targeting 🎯");
             }

             return entity;
        }
    }
}
