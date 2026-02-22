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

            // 6.1 SPAWN SIDE GOALS
            SpawnSideGoals(engine, width, height, 3, tileSize);

            // 6.3 SPAWN TREASURE CHESTS
            SpawnTreasureChests(engine, width, height, 20, tileSize);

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
            // Reset local map
             for (int x = 0; x < width; x++)
                for (int z = 0; z < height; z++)
                    _localMapData[x, z] = (x == 0 || x == width - 1 || z == 0 || z == height - 1) ? 3 : 0;

            // Architectural Pass
            ArchitecturalPass(width, height, rnd);

            // Rotational Symmetry
            for (int x = 0; x < width / 2; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    _localMapData[width - 1 - x, height - 1 - z] = _localMapData[x, z];
                }
            }

            // Spawn Zone Purge
            for (int x = 6; x <= 12; x++) 
                for (int z = 6; z <= 12; z++)
                {
                    if (_localMapData[x, z] != 3) _localMapData[x, z] = 0;
                    if (_localMapData[width - 1 - x, height - 1 - z] != 3) _localMapData[width - 1 - x, height - 1 - z] = 0;
                }

            // Central Hub Purge
            int midX = width / 2;
            int midZ = height / 2;
            for (int dx = -5; dx <= 5; dx++)
                for (int dz = -5; dz <= 5; dz++)
                    if (midX + dx >= 1 && midX + dx < width - 1 && midZ + dz >= 1 && midZ + dz < height - 1)
                        _localMapData[midX + dx, midZ + dz] = 0;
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
             Vector3 exitPos = global::Engine.Services.MapCreator.FindRandomEmptyWorldSpot(width, height); 
             // Note: using Engine's helper for random spot finding which reads from the STATIC map data we just pushed!
             // Wait, FindRandomEmptyWorldSpot uses _mapData. Since we pushed _localMapData to MapCreator, it should use that.
             // But FindRandomEmptyWorldSpot signature in MapCreator currently takes (map, w, h). 
             // We'll update Engine.MapCreator to just use its internal static data.
             
             // Base Platform
            engine.World.Create(
                new Transform(exitPos - Vector3.UnitY * 0.4f) { Scale = new Vector3(3.0f, 0.2f, 3.0f) },
                new MeshRenderer("cylinder") { Color = new Vector4(0.6f, 0.0f, 1.0f, 1.0f) }, 
                new RigidBody(BodyType.Static),
                new Collider(ColliderType.Box, new Vector3(3.0f, 0.2f, 3.0f))
            );
            // Ring
            engine.World.Create(
                new Transform(exitPos + Vector3.UnitY * 1.5f) { Scale = new Vector3(2.5f, 0.1f, 2.5f) },
                new MeshRenderer("cylinder") { Color = new Vector4(0.8f, 0.2f, 1.0f, 0.5f) },
                new Lifetime(9999f)
            );
            // Logic
            engine.World.Create(
                new Transform(exitPos),
                new ExitPoint(),
                new Particle(Vector3.UnitY * 2, new Vector4(0.5f, 0, 1, 1), 2.0f, 0)
            );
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
                ChestRewardType.XP, ChestRewardType.SpeedBoost, ChestRewardType.DamageBoost, ChestRewardType.Invulnerability
             };

             for (int i = 0; i < count; i++)
             {
                Vector3 pos = global::Engine.Services.MapCreator.FindRandomEmptyWorldSpot(width, height);
                Vector3 scale = new Vector3(2.0f, 1.5f, 2.0f);
                ChestRewardType reward = rewardTypes[rnd.Next(rewardTypes.Length)];
                float amount = 50.0f; 
                // Simplified amount logic for brevity, can expand later
                
                 Vector4 rewardColor = new Vector4(1, 1, 1, 1); // White default
                 engine.World.Create(
                    new Transform(pos) { Scale = scale },
                    new MeshRenderer("cube") { Color = rewardColor },
                    new Floating(pos.Y, 0.3f, 1.5f, 0.5f), 
                    new TreasureChest(reward, amount)
                );
             }
        }
    }
}
