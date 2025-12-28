using Engine;
using Engine.ECS.Systems;
using Shared.Components;
using System.Numerics;

namespace Game;

internal class Program
{
    private static void Main(string[] args)
    {
        // Force Console
        AllocConsole();
        Console.Title = "[BRAIN] NewAIGameEngine Terminal";
        Console.WriteLine("Starting NewAIGameEngine C#...");

        using var engine = new GameEngine("NewAIGameEngine C#", 1600, 900);
        
        // Systems
        PlayerSystem? playerSystem = null;
        CameraSystem? cameraSystem = null;
        GameLogicSystem? gameLogicSystem = null;

        engine.OnLoad += () => 
        {
            Console.WriteLine("Initializing Game Scene...");

            // Initialize Systems
            playerSystem = new PlayerSystem(engine.World, engine.InputContext, engine.PhysicsSystem);
            cameraSystem = engine.CameraSystem;
            gameLogicSystem = new GameLogicSystem(engine.World, engine.InputContext, engine.PhysicsSystem);

            // Create Local Player
            var player = engine.World.Create(
                new Transform(new Vector3(0, 5, 0)) { Scale = new Vector3(2f) }, // Start higher
                new MeshRenderer("test") { Color = new Vector4(0, 0, 1, 1) }, // Blue Player
                new RigidBody(BodyType.Dynamic, 5f), // Heavier to ram things!
                new Collider(ColliderType.ConvexHull, Vector3.One, "output.glb"), 
                new Player() { Speed = 20.0f }
            );

            // Create Main Camera (Top-Down Shooter Style)
            // Steeper angle (85 degrees down) to see the arena clearly
            engine.World.Create(
                new Transform(new Vector3(0, 40, 5)) { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.48f) }, 
                new Camera(60f, 0.1f, 1000f),
                new CameraFollow() { Target = player, Offset = new Vector3(0, 50, -25), SmoothSpeed = 8f }
            );

            // Create Environment
            CreateEnvironment(engine);

            // Create Physics-based Suzanne heads (Suzanne Proof)
            for (int i = 0; i < 5; i++)
            {
                engine.World.Create(
                    new Transform(new Vector3(i * 2 - 4, 10 + i * 2, 0)) { Scale = Vector3.One },
                    new MeshRenderer("test") { Color = new Vector4(1, 0.5f, 0, 1) }, // Orange Suzanne
                    new RigidBody(BodyType.Dynamic, 2f),
                    new Collider(ColliderType.ConvexHull, Vector3.One, "output.glb") // Dynamic Mesh Physics!
                );
            }

            // Register all systems to the engine's internal update group
            if (playerSystem != null) engine.Systems.Add(playerSystem);
            if (gameLogicSystem != null) engine.Systems.Add(gameLogicSystem);
            // Note: CameraSystem, RenderSystem, PhysicsSystem are already added by GameEngine.OnWindowLoad
        };

        engine.OnUpdate += (delta) => 
        {
            // Delegates can still be used for scene-specific logic if needed
        };

        Console.WriteLine("\n[GAME START] Controls: WASD to Move, SPACE to Shoot, P for AI Generator\n");
        engine.Run();
    }

    private static void CreateEnvironment(GameEngine engine)
    {
        void CreateStaticBox(Vector3 pos, Vector3 size, Vector4 color)
        {
            engine.World.Create(
                new Transform(pos) { Scale = size },
                new MeshRenderer("cube") { Color = color }, 
                new RigidBody(BodyType.Static),
                new Collider(ColliderType.Box, size)
            );
        }

        // Massive Arena Visuals
        CreateStaticBox(new(0, -5, 0), new(200, 1, 200), new(0.3f, 0.35f, 0.4f, 1)); // Massive Brighter Slate Floor
        CreateStaticBox(new(-100, 0, 0), new(1, 4, 200), new(0.6f, 0.3f, 0.3f, 1)); 
        CreateStaticBox(new(100, 0, 0), new(1, 4, 200), new(0.6f, 0.3f, 0.3f, 1));
        CreateStaticBox(new(0, 0, -100), new(200, 4, 1), new(0.6f, 0.3f, 0.3f, 1));
        CreateStaticBox(new(0, 0, 100), new(200, 4, 1), new(0.6f, 0.3f, 0.3f, 1));
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AllocConsole();
}
