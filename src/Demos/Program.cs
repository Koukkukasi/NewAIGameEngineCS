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
        
        using var engine = new GameEngine("Gemini Engine Demos", 1280, 720);
        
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
                new Transform(new Vector3(0, 5, 0)),
                new MeshRenderer("test") { Color = new Vector4(0, 0, 1, 1) }, // Blue
                new RigidBody(BodyType.Dynamic, 1f),
                new Collider(ColliderType.Capsule, new Vector3(0.5f, 1f, 0.5f)),
                new Player() { Speed = 8.0f } // Tag as Player
            );

            // Create Main Camera with Follow (Top-Down)
            engine.World.Create(
                new Transform(new Vector3(0, 15, 0)) { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2.0f + 0.1f) }, 
                new Camera(60f, 0.1f, 100f),
                new CameraFollow() { Target = player, Offset = new Vector3(0, 20, 1), SmoothSpeed = 5f }
            );

            // Environment
            CreateEnvironment(engine);
        };

        engine.OnUpdate += (delta) => 
        {
            // Run Systems
            playerSystem?.Update((float)delta);
            gameLogicSystem?.Update(engine.Window.Time);
            cameraSystem?.Update((float)delta);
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

        CreateStaticBox(new(0, -2, 0), new(20, 1, 20), new(0.2f, 0.2f, 0.2f, 1)); // Floor
        CreateStaticBox(new(-10, 0, 0), new(1, 4, 20), new(0.4f, 0.2f, 0.2f, 1)); // Wall
        CreateStaticBox(new(10, 0, 0), new(1, 4, 20), new(0.4f, 0.2f, 0.2f, 1)); // Wall
        CreateStaticBox(new(0, 0, -10), new(20, 4, 1), new(0.4f, 0.2f, 0.2f, 1)); // Wall
        CreateStaticBox(new(0, 0, 10), new(20, 4, 1), new(0.4f, 0.2f, 0.2f, 1)); // Wall
    }
}
