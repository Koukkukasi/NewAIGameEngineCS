using Engine;
using Engine.ECS.Systems;
using Shared.Components;
using System.Numerics;

namespace Demos;

internal class Program
{
    private static void Main(string[] args)
    {
        Console.WriteLine("Starting Gemini Engine Demos (Systems Version)...");
        
        using var engine = new GameEngine("NewAIGameEngine C# Demos", 1600, 900);
        
        // Systems
        PlayerSystem? playerSystem = null;
        CameraSystem? cameraSystem = null;
        GameLogicSystem? gameLogicSystem = null;

        engine.OnLoad += () => 
        {
            Console.WriteLine("Initializing Systems & Scene...");

            // Initialize Systems
            playerSystem = new PlayerSystem(engine.World, engine.InputContext, engine.PhysicsSystem);
            cameraSystem = engine.CameraSystem; // Use shared instance
            // gameLogicSystem = new GameLogicSystem(engine.World, engine.InputContext, engine.PhysicsSystem);

            // Create Local Player
            var player = engine.World.Create(
                new Transform(new Vector3(0, 5, 0)) { Scale = new Vector3(2f) }, 
                new MeshRenderer("cube") { Color = new Vector4(0, 0, 1, 1) }, // Blue Cube for stability
                new RigidBody(BodyType.Dynamic, 2f),
                new Collider(ColliderType.Box, new Vector3(2f)),
                new Player() { Speed = 20.0f }
            );
 
            // Create Main Camera with Follow (Top-Down Shooter Angle)
            engine.World.Create(
                new Transform(new Vector3(0, 40, 5)) { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.48f) }, 
                new Camera(60f, 0.1f, 1000f),
                new CameraFollow() { Target = player, Offset = new Vector3(0, 50, -25), SmoothSpeed = 8f }
            );

            // Register systems to engine for automatic updates
            if (playerSystem != null) engine.Systems.Add(playerSystem);
            
            // Environment
            CreateEnvironment(engine);
        };

        engine.OnUpdate += (delta) => 
        {
            // Scene-specific logic can go here
        };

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
        CreateStaticBox(new(0, -2, 0), new(200, 1, 200), new(0.3f, 0.35f, 0.4f, 1)); // Brighter Slate Floor
        CreateStaticBox(new(-100, 0, 0), new(1, 4, 200), new(0.6f, 0.3f, 0.3f, 1)); // Reddish Walls
        CreateStaticBox(new(100, 0, 0), new(1, 4, 200), new(0.6f, 0.3f, 0.3f, 1));
        CreateStaticBox(new(0, 0, -100), new(200, 4, 1), new(0.6f, 0.3f, 0.3f, 1));
        CreateStaticBox(new(0, 0, 100), new(200, 4, 1), new(0.6f, 0.3f, 0.3f, 1));
    }
}
