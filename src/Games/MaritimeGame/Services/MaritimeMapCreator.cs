using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine;
using Engine.Services; // For MapCreator state

namespace MaritimeGame.Services
{
    public static class MaritimeMapCreator
    {
        public static void Generate(GameEngine engine, int width = 150, int height = 150, float tileSize = 5.0f)
        {
            // Calculate dimensions first
            int[,] mapData = new int[width, height];
            float[,] heightData = new float[width, height];
            Random rnd = new Random();

            // 1. OPEN WATER (0) & BORDERS (3)
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    bool isBorder = (x == 0 || x == width - 1 || z == 0 || z == height - 1);
                    mapData[x, z] = isBorder ? 3 : 0; // 0 = Water, 3 = Heavy Coast/Border
                }
            }

            // 2. FLEET START POINTS (Local calculation, will push to Engine MapCreator later if needed)
            // But wait, Engine.MapCreator needs P1Start/P2Start.
            // We will push directly to Engine.MapCreator state.
            
            // INITIALIZE ENGINE STATE
            MapCreator.InitializeEmptyMap(width, height);
            MapCreator.SetTileSize(tileSize);

            // 2. FLEET START POINTS
            // 2. FLEET START POINTS (North vs South) ⚔️
            // Width: 4000, Height: 4000, Tile: 5.0
            // Need ~5000 units buffer for fleet tail (16 ships * 300 spacing = 4800)
            // 1000 tiles * 5 = 5000 units
            
            float midX = (width * tileSize) / 2.0f;
            MapCreator.SetStartPoints(
                new Vector3(midX, 2, 1000 * tileSize),   // P1 (Red): Z=5000 (Tail near 0)
                new Vector3(midX, 2, (height - 1000) * tileSize) // P2 (Blue): Z=15000 (Tail near 20000)
            );

            // 3. NO ISLANDS (Open Sea)
            // User requested "Open blue sea" 🌊

            // 4. NO MINES
            // Clean battlefield.

            // PUSH DATA TO ENGINE
            for(int x=0; x<width; x++)
                for(int z=0; z<height; z++)
                    MapCreator.SetMapData(x, z, mapData[x, z]);

            // 5. ECS SPAWNING
            SpawnMaritimeGeometry(engine, width, height, tileSize, mapData);

            // 7. Naval Camera (Lower, more horizontal for naval battle view)
            engine.World.Create(
                new Transform(new Vector3(width * tileSize / 2.0f, 40, height * tileSize / 2.0f)),
                new Camera() { FieldOfView = 50, NearPlane = 10.0f, FarPlane = 250000f, Yaw = 90f, Pitch = -25f },
                new CameraFollow() { Offset = new Vector3(0, 600, -500), PivotOffset = Vector3.Zero, SmoothSpeed = 6f }
            );

            Console.WriteLine($"[MaritimeMapCreator] Naval Battle Arena Generated ({width}x{height}).");
        }

        private static void SpawnMaritimeGeometry(GameEngine engine, int width, int height, float tileSize, int[,] mapData)
        {
            // OCEAN SURFACE - Flat plane with proper normals (no diagonal seam)
            float oceanSize = 600000f;
            Vector3 oceanCenter = new Vector3((width * tileSize / 2f), 0.0f, (height * tileSize / 2f));
            Vector4 waterColor = new Vector4(0.04f, 0.12f, 0.28f, 1.0f); // Deep Navy — distinct from sky

            engine.World.Create(
                new Transform(oceanCenter) { Scale = new Vector3(oceanSize, 1.0f, oceanSize) },
                new MeshRenderer("ocean_plane") { Color = waterColor, ShaderId = "ocean" },
                new MaritimeMap(true) 
            );

            // Open sea — no border walls, islands, or mines needed 🌊

            // SUBTLE GRID ON WATER SURFACE - scale reference lines
            float mapW = width * tileSize;
            float mapH = height * tileSize;
            float gridSpacing = 1000.0f;      // Grid every 1km
            float gridY = 8.0f;               // Above max wave peaks (Gerstner waves reach ~5u)
            Vector4 gridColor = new Vector4(0.05f, 0.35f, 0.45f, 1.0f); // Dark teal - contrasts with ocean
            float lineThickness = 2.0f;       // Thin

            // Horizontal lines (along X axis)
            for (float z = 0; z <= mapH; z += gridSpacing)
            {
                engine.World.Create(
                    new Transform(new Vector3(mapW / 2f, gridY, z)) { Scale = new Vector3(mapW, 0.5f, lineThickness) },
                    new MeshRenderer("cube") { Color = gridColor, ShaderId = "unlit" }
                );
            }
            // Vertical lines (along Z axis) 
            for (float x = 0; x <= mapW; x += gridSpacing)
            {
                engine.World.Create(
                    new Transform(new Vector3(x, gridY, mapH / 2f)) { Scale = new Vector3(lineThickness, 0.5f, mapH) },
                    new MeshRenderer("cube") { Color = gridColor, ShaderId = "unlit" }
                );
            }
        }


    }
}
