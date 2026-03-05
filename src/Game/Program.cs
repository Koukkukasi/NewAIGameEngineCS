using Engine;
using Engine.ECS.Systems;
using Engine.Services;
using Shared.Components;
using System.Numerics;
using Arch.Core;
using System.Linq;
using System.Threading;

namespace Game;

internal class Program
{
    private static void Main(string[] args)
    {
        Console.Title = "[BRAIN] NewAIGameEngine Terminal";
        Console.WriteLine("Starting NewAIGameEngine C#...");

        bool isTurbo = args.Contains("-turbo");
        bool isTrainingMode = args.Contains("-DQN") || args.Contains("-turbo");

        using var engine = new GameEngine("NewAIGameEngine C#", 2560, 1440, isTurbo);
        
        engine.OnLoad += () => 
        {
            Console.WriteLine("Initializing Game Scene...");
            CreateEnvironment(engine);
            engine.WorldReset += () => CreateEnvironment(engine);
            Console.WriteLine("[SCENE] Procedural Planet Created.");
        };

        try 
        {
            engine.Initialize();

            var playerSys = new PlayerSystem(engine.World, engine.InputContext, engine.PhysicsSystem);
            var pickupSys = new PickupSystem(engine.World, engine.PhysicsSystem);
            var progressSys = new ProgressionSystem(engine.World);
            var lootSys = new LootSystem(engine.World, engine.Audio);
            var doorSys = new DoorSystem(engine.World, engine.PhysicsSystem);
            var plateSys = new PressurePlateSystem(engine.World, engine.Audio);

            engine.LootSystem = lootSys;

            engine.Systems.Add(playerSys);
            engine.Systems.Add(doorSys);
            engine.Systems.Add(plateSys);
            engine.Systems.Add(pickupSys);
            engine.Systems.Add(progressSys);
            engine.Systems.Add(lootSys);
            
            Console.WriteLine("[Game] RPG Systems Restored & Registered (Player, Loot, Doors, etc.) 🛡️");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CRITICAL STARTUP ERROR] {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            return;
        }

        if (isTrainingMode)
        {
            try
            {
                string brainFile = "train_dqn.py";
                string brainDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\..\..\src\Brain"));
                string brainFullPath = System.IO.Path.Combine(brainDir, brainFile);

                if (!System.IO.File.Exists(brainFullPath))
                {
                    Console.WriteLine($"[CRITICAL ERROR] Brain script NOT FOUND at: {brainFullPath}");
                }

                string[] identities = { "RED", "BLUE" };
                
                foreach (var name in identities)
                {
                    Console.WriteLine($"[Engine] Launching Neural Brain ({name}) in {brainDir}...");
                    var startInfo = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "python",
                        Arguments = $"-u \"{brainFile}\" --name {name}",
                        WorkingDirectory = brainDir,
                        UseShellExecute = true, 
                        CreateNoWindow = false
                    };
                    System.Diagnostics.Process.Start(startInfo);
                    Thread.Sleep(2000); 
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[WARNING] Could not auto-launch brains: {ex.Message}");
            }
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        double timeSinceLastNetworkSync = 0;
        const double BRAIN_TICK_RATE = 1.0 / 60.0;
        double lastTime = watch.Elapsed.TotalSeconds;

        while (!engine.IsClosing)
        {
            double currentTime = watch.Elapsed.TotalSeconds;
            double realDt = currentTime - lastTime;
            lastTime = currentTime;

            engine.ProcessEvents();

            if (!isTrainingMode)
            {
                 engine.Update(realDt);
                 engine.Render(); 
            }
            else
            {
                 engine.PhysicsStep(0.016f);
                 timeSinceLastNetworkSync += realDt;
                 if (timeSinceLastNetworkSync >= BRAIN_TICK_RATE)
                 {
                     engine.NetworkUpdate();
                     timeSinceLastNetworkSync = 0;
                 }
                 engine.Render(); 
            }
        }
    }

    private static void CreateEnvironment(GameEngine engine)
    {
        int depth = Engine.ECS.Systems.GameStateSystem.DungeonDepth;
        int mapSize = Math.Min(80 + depth * 10, 200);
        float tileSize = 4f;
        
        Game.Services.DungeonMapCreator.Generate(engine, depth, mapSize, mapSize, tileSize);
        engine.SpawnTreasure(1 + depth / 3);
        engine.SpawnHealthPack(2 + depth / 2);
        engine.SpawnAmmoPack(2 + depth / 2);
        
        Console.WriteLine($"[DUNGEON] 🏰 Floor {depth} — Map: {mapSize}x{mapSize}, Depth scaling active");
        
        engine.World.Create(
            new Transform(new Vector3(0, 40, 5)), 
            new Camera(60f, 0.1f, 1000f) { Yaw = 90f, Pitch = -45f },
            new CameraFollow() { Target = Entity.Null, Offset = new Vector3(0, 40, -40), SmoothSpeed = 8f }
        );

        var rnd = new Random();
        var roles = Enum.GetValues<Shared.Components.AIRole>();
        
        var r1 = roles[rnd.Next(roles.Length)];
        var r2 = roles[rnd.Next(roles.Length)];
        while (r2 == r1) r2 = roles[rnd.Next(roles.Length)];

        engine.SpawnAIAgent(0, r1);
        engine.SpawnAIAgent(1, r2);
        engine.RetargetCamera(0);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AllocConsole();
}
