using System;
using System.Numerics;
using System.Collections.Generic;
using Arch.Core;
using Shared.Components;
using Engine;
using Engine.Services;

namespace Game.Services
{
    public static class DungeonMapCreator
    {
        private static int[,] _localMapData; // Temporary local storage used during generation

        public static void Generate(GameEngine engine, int curriculum, int width = 100, int height = 100, float tileSize = 3.0f)
        {
            // Initialize Engine State
            MapCreator.InitializeEmptyMap(width, height);
            MapCreator.SetTileSize(tileSize);

            _localMapData = new int[width, height];
            
            Random rnd = new Random();

            // 1. BLACK VOID & BORDERS
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    bool isBorder = (x == 0 || x == width - 1 || z == 0 || z == height - 1);
                    _localMapData[x, z] = isBorder ? 1 : 0;
                }
            }

            // 2. CORNER SPAWNS (Competitive Parity)
            MapCreator.SetStartPoints(
                 new Vector3(8 * tileSize, 2, 8 * tileSize),
                 new Vector3((width - 9) * tileSize, 2, (height - 9) * tileSize)
            );

            // 3. STRUCTURED MAZE GENERATION (Recursive Backtracker) 🏰
            GenerateComplexMaze(width, height, rnd);
            
            // 3.0 FORCE CLEAR SPAWN ZONES (Prevent spawning inside walls) 🛡️
            // P1 Area
            Vector3 p1Stats = MapCreator.P1Start;
            int p1x = (int)(p1Stats.X / tileSize);
            int p1z = (int)(p1Stats.Z / tileSize);
            for(int x=p1x-1; x<=p1x+1; x++) for(int z=p1z-1; z<=p1z+1; z++) _localMapData[x,z] = 0;

            // P2 Area  
            Vector3 p2Stats = MapCreator.P2Start;
            int p2x = (int)(p2Stats.X / tileSize);
            int p2z = (int)(p2Stats.Z / tileSize);
            for(int x=p2x-1; x<=p2x+1; x++) for(int z=p2z-1; z<=p2z+1; z++) _localMapData[x,z] = 0;

            // 3.1. MAZE CLEANUP
            CleanMaze(width, height);

            // 4. CENTRAL HUB
            int hubSize = 4;
            for (int x = width/2 - hubSize/2; x < width/2 + hubSize/2; x++)
                for (int z = height/2 - hubSize/2; z < height/2 + hubSize/2; z++)
                    _localMapData[x, z] = 0;

            // PUSH DATA TO ENGINE
            for(int x=0; x<width; x++)
                for(int z=0; z<height; z++)
                    MapCreator.SetMapData(x, z, _localMapData[x, z]);

            // 5. ECS SPAWNING
            SpawnArenaGeometry(engine, width, height, tileSize);

            // 6. SPAWN EXIT POINT
            SpawnExitPoint(engine, width, height, tileSize);

            // 6.1 SPAWN SIDE GOALS — more goals on deeper floors
            int sideGoalCount = 2 + curriculum / 2; // 2→7 over 10 floors
            SpawnSideGoals(engine, width, height, sideGoalCount, tileSize);

            // 6.2 BOSS spawns AFTER QUEST COMPLETION (handled by QuestSystem)
            // SpawnFloorBoss moved to post-quest trigger

            // 6.3 SPAWN TREASURE CHESTS — more loot on deeper floors
            int chestCount = 10 + curriculum * 3; // 13→40 over 10 floors
            SpawnTreasureChests(engine, width, height, chestCount, tileSize);

            // 7. Setup Diablo-View Camera
            engine.World.Create(
                new Transform(new Vector3(width * tileSize / 2.0f, 40, height * tileSize / 2.0f)),
                new Camera() { 
                    FieldOfView = 60, 
                    NearPlane = 0.1f, 
                    FarPlane = 2000f,
                    Yaw = 90f,
                    Pitch = -45f
                },
                new CameraFollow() { 
                    Offset = new Vector3(0, 60, -60), 
                    SmoothSpeed = 8f 
                }
            );
            
            Console.WriteLine($"[DungeonMapCreator] MAZE MODE: Intact Symmetrical Labyrinth Generated ({width}x{height}).");
        }

        private static void GenerateComplexMaze(int width, int height, Random rnd)
        {
            // Reset local map — everything starts as FLOOR (thin walls only!)
             for (int x = 0; x < width; x++)
                for (int z = 0; z < height; z++)
                    _localMapData[x, z] = (x == 0 || x == width - 1 || z == 0 || z == height - 1) ? 3 : 0;

            // === ROOMS WITH THIN PERIMETER WALLS ===
            List<Rect> rooms = new List<Rect>();
            int maxRooms = 20;
            int minRoomSize = 6;
            int maxRoomSize = 14;

            for (int attempt = 0; attempt < 200 && rooms.Count < maxRooms; attempt++)
            {
                int rw = rnd.Next(minRoomSize, maxRoomSize + 1);
                int rh = rnd.Next(minRoomSize, maxRoomSize + 1);
                int rx = rnd.Next(2, width - rw - 2);
                int rz = rnd.Next(2, height - rh - 2);

                Rect newRoom = new Rect { X = rx, Z = rz, W = rw, H = rh };

                // Check for overlap (with 2-tile margin to prevent wall merging into thick blocks)
                bool overlap = false;
                foreach (var r in rooms)
                {
                    if (rx < r.X + r.W + 2 && rx + rw + 2 > r.X &&
                        rz < r.Z + r.H + 2 && rz + rh + 2 > r.Z)
                    {
                        overlap = true;
                        break;
                    }
                }

                if (!overlap)
                {
                    rooms.Add(newRoom);

                    // Place 1-TILE THICK perimeter walls 🧱
                    for (int x = newRoom.X; x < newRoom.X + newRoom.W; x++)
                    {
                        if (_localMapData[x, newRoom.Z] == 0) _localMapData[x, newRoom.Z] = 1;             // Top wall
                        if (_localMapData[x, newRoom.Z + newRoom.H - 1] == 0) _localMapData[x, newRoom.Z + newRoom.H - 1] = 1; // Bottom wall
                    }
                    for (int z = newRoom.Z; z < newRoom.Z + newRoom.H; z++)
                    {
                        if (_localMapData[newRoom.X, z] == 0) _localMapData[newRoom.X, z] = 1;             // Left wall
                        if (_localMapData[newRoom.X + newRoom.W - 1, z] == 0) _localMapData[newRoom.X + newRoom.W - 1, z] = 1; // Right wall
                    }

                    // Punch openings in each wall (2-tile wide — FLOOR type for pathfinding!)
                    int midX = newRoom.X + newRoom.W / 2;
                    int midZ = newRoom.Z + newRoom.H / 2;
                    _localMapData[midX, newRoom.Z] = 0; _localMapData[midX + 1, newRoom.Z] = 0;                     // Top opening
                    _localMapData[midX, newRoom.Z + newRoom.H - 1] = 0; _localMapData[midX + 1, newRoom.Z + newRoom.H - 1] = 0; // Bottom opening
                    _localMapData[newRoom.X, midZ] = 0; _localMapData[newRoom.X, midZ + 1] = 0;                     // Left opening
                    _localMapData[newRoom.X + newRoom.W - 1, midZ] = 0; _localMapData[newRoom.X + newRoom.W - 1, midZ + 1] = 0; // Right opening

                    // Register room data for enemy spawning 🏠
                    MapCreator.RoomBounds.Add((newRoom.X, newRoom.Z, newRoom.W, newRoom.H));
                    float centerX = (newRoom.X + newRoom.W / 2.0f) * MapCreator.TileSize;
                    float centerZ = (newRoom.Z + newRoom.H / 2.0f) * MapCreator.TileSize;
                    MapCreator.RoomCenters.Add(new Vector3(centerX, 2.0f, centerZ));

                    // Mark interior as room tiles (skip perimeter)
                    for (int ix = newRoom.X + 1; ix < newRoom.X + newRoom.W - 1; ix++)
                        for (int iz = newRoom.Z + 1; iz < newRoom.Z + newRoom.H - 1; iz++)
                            MapCreator.MarkRoomTile(ix, iz);
                }
            }

            // Ensure spawn zones are clear
            for (int x = 6; x <= 10; x++)
                for (int z = 6; z <= 10; z++)
                {
                    _localMapData[x, z] = 0;
                    if (width - 1 - x >= 0 && height - 1 - z >= 0)
                        _localMapData[width - 1 - x, height - 1 - z] = 0;
                }

            Console.WriteLine($"[Dungeon] 🏠 {rooms.Count} rooms with thin perimeter walls (no corridors needed — open floor!)");
        }

        private struct Rect { public int X, Z, W, H; }

        private static void ArchitecturalPass(int width, int height, Random rnd)
        {
             int wallsPlaced = 0;
             List<Rect> rooms = new List<Rect>();

             // Rooms
             for (int i = 0; i < 80 && rooms.Count < 12; i++)
             {
                int rw = rnd.Next(8, 15);
                int rh = rnd.Next(8, 15);
                int rx = rnd.Next(4, width / 2 - rw - 6); 
                int rz = rnd.Next(4, height - rh - 4);

                Rect newRoom = new Rect { X = rx, Z = rz, W = rw, H = rh };

                bool overlap = false;
                foreach (var r in rooms)
                {
                    if (rx < r.X + r.W + 2 && rx + rw + 2 > r.X &&
                        rz < r.Z + r.H + 2 && rz + rh + 2 > r.Z)
                    {
                        overlap = true; 
                        break;
                    }
                }

                if (!overlap)
                {
                    rooms.Add(newRoom);
                    wallsPlaced += _placePerimeterProtected(newRoom);
                    
                    // Store room data for enemy spawning 🏠
                    MapCreator.RoomBounds.Add((newRoom.X, newRoom.Z, newRoom.W, newRoom.H));
                    float centerX = (newRoom.X + newRoom.W / 2.0f) * MapCreator.TileSize;
                    float centerZ = (newRoom.Z + newRoom.H / 2.0f) * MapCreator.TileSize;
                    MapCreator.RoomCenters.Add(new Vector3(centerX, 2.0f, centerZ));
                    
                    // Mark INTERIOR tiles as room tiles (skip perimeter walls)
                    for (int ix = newRoom.X + 1; ix < newRoom.X + newRoom.W - 1; ix++)
                        for (int iz = newRoom.Z + 1; iz < newRoom.Z + newRoom.H - 1; iz++)
                            MapCreator.MarkRoomTile(ix, iz);
                }
             }

             // Punch-through
            for (int x = 2; x < width / 2 - 2; x++)
                for (int z = 2; z < height - 2; z++)
                {
                    if (_localMapData[x, z] == 1 && rnd.Next(8) == 0)
                    {
                        if (_localMapData[x-1, z] != 2 && _localMapData[x, z-1] != 2)
                        {
                            _localMapData[x, z] = 2;
                            if (_localMapData[x+1, z] == 1) _localMapData[x+1, z] = 2;
                            else if (_localMapData[x, z+1] == 1) _localMapData[x, z+1] = 2;
                        }
                    }
                }

            // Transform Protected (4) -> Standard (1)
            for (int x = 0; x < width; x++)
                for (int z = 0; z < height; z++)
                    if (_localMapData[x, z] == 4) _localMapData[x, z] = 1;
        }

        private static int _placePerimeterProtected(Rect r)
        {
            int count = 0;
            for (int x = r.X; x < r.X + r.W; x++)
            {
                _tryPlaceProtectedWall(x, r.Z, ref count);
                _tryPlaceProtectedWall(x, r.Z + r.H - 1, ref count);
            }
            for (int z = r.Z; z < r.Z + r.H; z++)
            {
                _tryPlaceProtectedWall(r.X, z, ref count);
                _tryPlaceProtectedWall(r.X + r.W - 1, z, ref count);
            }
            
            // Doors
            int midX = r.X + r.W / 2;
            int midZ = r.Z + r.H / 2;
            _localMapData[midX, r.Z] = 2; _localMapData[midX+1, r.Z] = 2;
            _localMapData[midX, r.Z+r.H-1] = 2; _localMapData[midX+1, r.Z+r.H-1] = 2;
            _localMapData[r.X, midZ] = 2; _localMapData[r.X, midZ+1] = 2;
            _localMapData[r.X+r.W-1, midZ] = 2; _localMapData[r.X+r.W-1, midZ+1] = 2;

            return count - 8;
        }

        private static void _tryPlaceProtectedWall(int x, int z, ref int count)
        {
            if (x >= 1 && x < _localMapData.GetLength(0) - 1 && z >= 1 && z < _localMapData.GetLength(1) - 1)
            {
                if (_localMapData[x, z] == 0) { _localMapData[x, z] = 4; count++; }
            }
        }

        private static void CleanMaze(int width, int height)
        {
            for (int x = 1; x < width - 1; x++)
            {
                for (int z = 1; z < height - 1; z++)
                {
                    if (_localMapData[x, z] == 1) 
                    {
                        bool n = _localMapData[x, z - 1] == 0;
                        bool s = _localMapData[x, z + 1] == 0;
                        bool w = _localMapData[x - 1, z] == 0;
                        bool e = _localMapData[x + 1, z] == 0;
                        if (n && s && w && e) _localMapData[x, z] = 0; 
                    }
                }
            }
        }

        private static int GetMapDataValue(int x, int z)
        {
             int w = _localMapData.GetLength(0);
             int h = _localMapData.GetLength(1);
             if (x < 0 || x >= w || z < 0 || z >= h) return 3;
             return _localMapData[x, z];
        }

        private static void SpawnArenaGeometry(GameEngine engine, int width, int height, float tileSize)
        {
             // FLOOR
            Vector3 worldScale = new Vector3(width * tileSize, 1.0f, height * tileSize);
            Vector3 worldPos = new Vector3((width * tileSize / 2f) - (tileSize / 2f), -0.5f, (height * tileSize / 2f) - (tileSize / 2f));
            Vector4 floorColor = new Vector4(0.01f, 0.01f, 0.03f, 1.0f);

            engine.World.Create(
                new Transform(worldPos) { Scale = worldScale },
                new MeshRenderer("cube") { Color = floorColor },
                new RigidBody(BodyType.Static),
                new Collider(ColliderType.Box, worldScale)
            );

            // 🏠 ROOM FLOOR TILES — clearly visible so rooms stand out from corridors
            Vector4 roomFloorColor = new Vector4(0.06f, 0.12f, 0.15f, 1.0f); // Visible dark teal — clearly different!
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    if (MapCreator.IsRoomTile(x, z) && _localMapData[x, z] == 0)
                    {
                        engine.World.Create(
                            new Transform(new Vector3(x * tileSize, 0.01f, z * tileSize)) 
                                { Scale = new Vector3(tileSize, 0.02f, tileSize) },
                            new MeshRenderer("cube") { Color = roomFloorColor }
                        );
                    }
                }
            }

            // 🔥 ROOM BEACONS — glowing spheres at room centers marking enemy spawn points
            foreach (var center in MapCreator.RoomCenters)
            {
                // Beacon pillar (tall thin cylinder)
                engine.World.Create(
                    new Transform(center + new Vector3(0, 3f, 0)) { Scale = new Vector3(0.5f, 6f, 0.5f) },
                    new MeshRenderer("cylinder") { Color = new Vector4(0.8f, 0.2f, 0.0f, 1.0f), ShaderId = "unlit" }
                );
                // Beacon orb (glowing sphere on top)
                engine.World.Create(
                    new Transform(center + new Vector3(0, 7f, 0)) { Scale = new Vector3(1.5f) },
                    new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.4f, 0.0f, 1.0f), ShaderId = "unlit" },
                    new Floating(center.Y + 7f, 0.5f, 2.0f, 0.5f)
                );
                // Label
                engine.World.Create(
                    new Transform(center + new Vector3(0, 9f, 0)),
                    new FloatingText("SPAWN", center + new Vector3(0, 9f, 0), new Vector4(1f, 0.4f, 0f, 1f), 9999f),
                    new Floating(center.Y + 9f, 0.3f, 2.0f, 0.5f)
                );
            }
            Console.WriteLine($"[Dungeon] 🔥 {MapCreator.RoomCenters.Count} room beacons placed");

            // GEOMETRY
             for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    int val = _localMapData[x, z];
                    if (val == 0) continue;

                    bool isDoor = (val == 2);
                    bool isBorder = (val == 3);
                    float h = isBorder ? 12.0f : 4.0f;
                    bool isLava = (val == 4);
                    
                    Vector4 color;
                    if (isDoor) color = new Vector4(0.5f, 0.0f, 1.0f, 1.0f);
                    else if (isBorder) color = new Vector4(0.0f, 0.8f, 1.0f, 1.0f);
                    else if (isLava) color = new Vector4(1.0f, 0.2f, 0.0f, 1.0f);
                    else color = new Vector4(1.0f, 0.0f, 0.6f, 1.0f);

                    Vector3 scale;
                    if (isLava) { scale = new Vector3(tileSize, 0.1f, tileSize); h = 0.1f; }
                    else if (isDoor)
                    {
                        bool neighborsX = (GetMapDataValue(x - 1, z) != 0) || (GetMapDataValue(x + 1, z) != 0);
                        bool neighborsZ = (GetMapDataValue(x, z - 1) != 0) || (GetMapDataValue(x, z + 1) != 0);
                        if (neighborsX) scale = new Vector3(tileSize * 0.98f, h, tileSize * 0.20f);
                        else if (neighborsZ) scale = new Vector3(tileSize * 0.20f, h, tileSize * 0.98f);
                        else scale = new Vector3(tileSize * 0.35f, h, tileSize * 0.35f);
                    }
                    else scale = new Vector3(tileSize * 0.98f, h, tileSize * 0.98f);

                    Vector3 pos = new Vector3(x * tileSize, h / 2.0f, z * tileSize);
                    if (isLava) pos.Y = -0.4f;

                    Entity entity;
                    if (isDoor || isLava)
                    {
                        entity = engine.World.Create(
                            new Transform(pos) { Scale = scale },
                            new MeshRenderer("cube") { Color = color }
                        );
                    }
                    else
                    {
                        entity = engine.World.Create(
                            new Transform(pos) { Scale = scale },
                            new MeshRenderer("cube") { Color = color },
                            new RigidBody(BodyType.Static),
                            new Collider(ColliderType.Box, scale)
                        );
                    }

                    if (isDoor)
                    {
                        var doorComp = new Door(pos.Y);
                        engine.World.Add(entity, doorComp);
                    }
                }
            }
        }

          private static void SpawnExitPoint(GameEngine engine, int width, int height, float tileSize)
          {
               // 🏰 Pick the room center FARTHEST from player spawn (center of map) for best gameplay
               Vector3 exitPos;
               Vector3 spawnCenter = new Vector3(9 * tileSize, 2.0f, 9 * tileSize); // Approx player spawn area
               
               if (MapCreator.RoomCenters.Count > 0)
               {
                    // Find room center farthest from spawn — ensures exit is deep in the dungeon
                    float bestDist = 0;
                    exitPos = MapCreator.RoomCenters[0];
                    foreach (var rc in MapCreator.RoomCenters)
                    {
                        float dist = Vector3.Distance(rc, spawnCenter);
                        // Also verify the tile is actually a floor tile (not a wall)
                        int gx = (int)(rc.X / tileSize);
                        int gz = (int)(rc.Z / tileSize);
                        bool isFloor = gx >= 0 && gx < width && gz >= 0 && gz < height && 
                                       MapCreator.MapData[gx, gz] == 0;
                        if (isFloor && dist > bestDist)
                        {
                            bestDist = dist;
                            exitPos = rc;
                        }
                    }
                    Console.WriteLine($"[EXIT] Chose room center at {exitPos} (dist={bestDist:F0} from spawn)");
               }
               else
               {
                    exitPos = global::Engine.Services.MapCreator.FindRandomEmptyWorldSpot(width, height);
               }
              
              // 🏰 EXIT PORTAL — Large, bright, unmissable!
              // Base Platform (big glowing disc)
            engine.World.Create(
                new Transform(exitPos - Vector3.UnitY * 0.4f) { Scale = new Vector3(6.0f, 0.3f, 6.0f) },
                new MeshRenderer("cylinder") { Color = new Vector4(1.0f, 0.8f, 0.0f, 1.0f), ShaderId = "unlit" }, // Gold! Unlit = always bright
                new RigidBody(BodyType.Static),
                new Collider(ColliderType.Box, new Vector3(6.0f, 0.3f, 6.0f))
            );
            // Glowing Pillar (tall beam of light)
            engine.World.Create(
                new Transform(exitPos + Vector3.UnitY * 10f) { Scale = new Vector3(2.0f, 25.0f, 2.0f) },
                new MeshRenderer("cylinder") { Color = new Vector4(0.2f, 1.0f, 1.0f, 0.8f), ShaderId = "unlit" },
                new Lifetime(9999f)
            );
            // Outer Ring (floating)
            engine.World.Create(
                new Transform(exitPos + Vector3.UnitY * 1.5f) { Scale = new Vector3(5.0f, 0.15f, 5.0f) },
                new MeshRenderer("cylinder") { Color = new Vector4(0.0f, 1.0f, 0.8f, 0.8f), ShaderId = "unlit" },
                new Floating(exitPos.Y + 1.5f, 1.0f, 2.0f, 1.0f),
                new Lifetime(9999f)
            );
            // 📜 6.2 SPAWN MAIN QUEST (Mandatory to unlock exit) — VARIED per floor!
            int depth = engine.CurriculumLevel;
            var questRng = new Random(depth * 7 + 13); // Deterministic per floor for consistency
            int questRoll = questRng.Next(3); // 0 = kill, 1 = kill (variant), 2 = diamonds
            
            QuestType questType;
            int questTarget;
            string questDesc;
            float questXP;

            if (questRoll <= 1) // 66% chance: Kill quest (but with varied targets)
            {
                questType = QuestType.KillEnemies;
                questTarget = 20 + depth * 8; // Floor 1: 28, Floor 5: 60, Floor 10: 100
                string[] enemyNames = { "Void Husks", "Shadow Walkers", "Nether Fiends", "Abyssal Horrors", "Phantom Sentinels" };
                string enemyName = enemyNames[depth % enemyNames.Length];
                questDesc = $"Exterminate {questTarget} {enemyName}";
                questXP = 500f + depth * 200f;
            }
            else // 33% chance: Diamond collection quest
            {
                questType = QuestType.CollectDiamonds;
                questTarget = 5 + depth * 3; // Floor 1: 8, Floor 5: 20, Floor 10: 35
                questDesc = $"Collect {questTarget} Void Crystals";
                questXP = 400f + depth * 150f;
            }
            
            engine.World.Create(
                new Miniquest(questType, questDesc, questTarget, questXP, isMain: true)
            );

            // Logic entity — Starts INACTIVE because of the QuestSystem exit-lock!
            engine.World.Create(
                new Transform(exitPos) { Scale = new Vector3(3.0f) },
                new ExitPoint(requiredGoals: 0, isActive: false), // Locked until quest is done!
                new MeshRenderer("sphere") { Color = new Vector4(0.5f, 0.5f, 0.5f, 1.0f), ShaderId = "unlit" }, // Grey while locked
                new Floating(exitPos.Y + 3.0f, 1.5f, 3.0f, 1.0f)
            );
            Console.WriteLine($"[EXIT] Portal spawned at {exitPos} — LOCKED by Quest: '{questDesc}'");
         }

        private static void SpawnSideGoals(GameEngine engine, int width, int height, int count, float tileSize)
        {
            Vector4 sideGoalColor = new Vector4(0.0f, 1.0f, 0.4f, 1.0f);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = global::Engine.Services.MapCreator.FindRandomEmptyWorldSpot(width, height);
                Vector3 scale = new Vector3(2.5f, 2.5f, 2.5f);
                engine.World.Create(
                    new Transform(pos) { Scale = scale },
                    new MeshRenderer("cube") { Color = sideGoalColor },
                    new Floating(pos.Y, 0.5f, 2.0f, 1.0f),
                    new SideGoal()
                );
            }
        }

        private static void SpawnTreasureChests(GameEngine engine, int width, int height, int count, float tileSize)
        {
             Random rnd = new Random();
             ChestRewardType[] rewardTypes = { 
                ChestRewardType.Health, ChestRewardType.XP, 
                ChestRewardType.SpeedBoost, ChestRewardType.DamageBoost, ChestRewardType.Invulnerability
             };

             for (int i = 0; i < count; i++)
             {
                Vector3 pos = global::Engine.Services.MapCreator.FindRandomEmptyWorldSpot(width, height);
                Vector3 scale = new Vector3(2.0f, 1.5f, 2.0f);
                ChestRewardType reward = rewardTypes[rnd.Next(rewardTypes.Length)];
                
                // Reward amount depends on type — buffs get DURATION (10-30s), resources get VALUE
                float amount = reward switch
                {
                    ChestRewardType.Health => 30.0f + rnd.Next(50),         // 30-80 HP
                    ChestRewardType.XP => 50.0f + rnd.Next(150),            // 50-200 XP
                    ChestRewardType.SpeedBoost => 10.0f + rnd.Next(20),     // 10-30s ⚡
                    ChestRewardType.DamageBoost => 10.0f + rnd.Next(20),    // 10-30s ⚔️
                    ChestRewardType.Invulnerability => 8.0f + rnd.Next(12), // 8-20s 🛡️
                    _ => 50.0f
                };

                // Color-code chests so players can identify them at a glance 🎨
                Vector4 rewardColor = reward switch
                {
                    ChestRewardType.Health => new Vector4(0.2f, 1, 0.3f, 1),         // Green
                    ChestRewardType.XP => new Vector4(0.3f, 0.5f, 1, 1),             // Blue
                    ChestRewardType.SpeedBoost => new Vector4(1, 1, 0.2f, 1),        // Yellow ⚡
                    ChestRewardType.DamageBoost => new Vector4(1, 0.2f, 0.2f, 1),    // Red ⚔️
                    ChestRewardType.Invulnerability => new Vector4(0.9f, 0.9f, 1, 1), // White/Silver 🛡️
                    _ => new Vector4(1, 1, 1, 1)
                };
                
                 engine.World.Create(
                    new Transform(pos) { Scale = scale },
                    new MeshRenderer("cube") { Color = rewardColor },
                    new Floating(pos.Y, 0.3f, 1.5f, 0.5f), 
                    new TreasureChest(reward, amount)
                );
             }
        }

        public static void SpawnFloorBoss(GameEngine engine, int width, int height, int depth, float tileSize)
        {
            if (MapCreator.RoomCenters.Count < 2) return;

            // Pick 2nd-farthest room from spawn for a mid-dungeon boss encounter
            Vector3 spawnCenter = new Vector3(9 * tileSize, 2.0f, 9 * tileSize);
            var sorted = new List<Vector3>(MapCreator.RoomCenters);
            sorted.Sort((a, b) => Vector3.Distance(b, spawnCenter).CompareTo(Vector3.Distance(a, spawnCenter)));
            Vector3 bossPos = sorted.Count > 1 ? sorted[1] : sorted[0]; // 2nd farthest
            bossPos.Y = 2.0f;

            float bossHealth = 300.0f + depth * 150.0f;  // More HP: Floor 1: 450, Floor 5: 1050, Floor 10: 1800
            float bossScale = 6.0f + depth * 0.5f;      // MUCH bigger: 6x+ scale!
            float bossSpeed = 2.5f + depth * 0.2f;
            int weaponTier = Math.Min(5, 2 + depth / 2);

            string[] bossNames = { "Void Overlord", "Abyssal Titan", "Shadow Monarch", "Nether Colossus", "Phantom Warlord" };
            string bossName = bossNames[depth % bossNames.Length];

            engine.World.Create(
                new Transform(bossPos) { Scale = new Vector3(bossScale) },
                new MeshRenderer("sphere") { Color = new Vector4(1.0f, 0.05f, 0.05f, 1) }, // Bright crimson!
                new RigidBody(BodyType.Dynamic, 15.0f),
                new Collider(ColliderType.Sphere, new Vector3(bossScale)),
                new Enemy(EnemyType.Tank) { MoveSpeed = bossSpeed, IsBoss = true, Tier = depth + 1 },
                new Faction(FactionType.Enemy),
                new Health(bossHealth),
                new WeaponTier(WeaponType.Heavy, weaponTier) { DamageMultiplier = 3.0f + depth * 0.5f },
                new AIBehavior(),
                new AIPath(bossPos),
                new VFXComponent(new Vector4(1, 0.3f, 0, 1))
            );

            // Floating boss name label above 👑
            engine.World.Create(
                new Transform(bossPos + Vector3.UnitY * (bossScale + 3.0f)),
                new FloatingText($"👑 {bossName}", bossPos + Vector3.UnitY * (bossScale + 3.0f), new Vector4(1, 0.2f, 0.2f, 1), 999f)
            );

            Console.WriteLine($"[BOSS] 👑 {bossName} spawned at {bossPos} — HP={bossHealth:F0}, Scale={bossScale:F1}, Floor {depth}");
        }
    }
}
