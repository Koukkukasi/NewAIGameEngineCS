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
        // Force Console
        // AllocConsole(); // DISABLED: Capturing logs via stdout/stderr for Agent verification 🤖
        Console.Title = "[BRAIN] NewAIGameEngine Terminal";
        Console.WriteLine("Starting NewAIGameEngine C#...");

        bool isTurbo = args.Contains("-turbo");
        bool isTrainingMode = args.Contains("-DQN") || args.Contains("-turbo");

        using var engine = new GameEngine("NewAIGameEngine C#", 2560, 1440, isTurbo); // BUMPED TO 2.5K 🖥️🚀
        
        // Systems
        // (Systems are managed by GameEngine internal constructor for stability)

        engine.OnLoad += () => 
        {
            Console.WriteLine("Initializing Game Scene...");
            CreateEnvironment(engine);
            
            // Subscribe to Reset
            engine.WorldReset += () => CreateEnvironment(engine);

            Console.WriteLine("[SCENE] Procedural Planet Created.");
        };

        Console.WriteLine($"\n[AI ARCHITECT] Mode: {(isTrainingMode ? "HYPER-TRAINING (VSync OFF)" : "STANDARD (60 FPS)")}\n");
        
        try 
        {
            engine.Initialize();

            // --- RPG SYSTEMS RESTORATION (Moved from Engine Core) ---
            // Must be initialized AFTER Engine.Initialize() so Input/Audio/Physics are ready!
            var playerSys = new Engine.ECS.Systems.PlayerSystem(engine.World, engine.InputContext, engine.PhysicsSystem);
            var pickupSys = new Engine.ECS.Systems.PickupSystem(engine.World, engine.PhysicsSystem);
            var progressSys = new Engine.ECS.Systems.ProgressionSystem(engine.World);
            var lootSys = new Engine.ECS.Systems.LootSystem(engine.World, engine.Audio);
            var doorSys = new Engine.ECS.Systems.DoorSystem(engine.World, engine.PhysicsSystem);
            var plateSys = new Engine.ECS.Systems.PressurePlateSystem(engine.World, engine.Audio);

            engine.LootSystem = lootSys; // Inject back into Engine property 💉

            // Register Systems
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
            return; // Exit gracefuly
        }

        // --- AUTO-LAUNCH BRAIN ---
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
        const double BRAIN_TICK_RATE = 1.0 / 60.0; // 60Hz real-time limit
        double lastTime = watch.Elapsed.TotalSeconds;

        // MAIN LOOP
        while (!engine.IsClosing)
        {
            double currentTime = watch.Elapsed.TotalSeconds;
            double realDt = currentTime - lastTime;
            lastTime = currentTime;

            engine.ProcessEvents();

            if (!isTrainingMode)
            {
                 // HIGH-REFRESH MODE: Uncapped (Goal > 144 FPS) 🚀
                 // Silenced for performance 🔇
                 engine.Update(realDt);
                 engine.Render(); 
            }
            else
            {
                 // HYPER-MODE: Run as fast as possible (No Sleep)
                 // 1. Physics: 16ms of simulated progress per loop iteration
                 engine.PhysicsStep(0.016f);
                 
                 // 2. Network Heartbeat: Sync with AI only at 60Hz REAL-TIME
                 timeSinceLastNetworkSync += realDt;
                 if (timeSinceLastNetworkSync >= BRAIN_TICK_RATE)
                 {
                     engine.NetworkUpdate();
                     timeSinceLastNetworkSync = 0;
                 }

                 // 3. Keep Window Alive
                 engine.Render(); 
            }
        }
    }

    private static void CreateEnvironment(GameEngine engine)
    {
        Game.Services.DungeonMapCreator.Generate(engine, engine.CurriculumLevel, 120, 120, 4f);
        engine.SpawnTreasure(1); // Single Massive objective 💎
        engine.SpawnHealthPack(2); // Reduced density 💚
        engine.SpawnAmmoPack(2);   // Reduced density ⚡
        
        // --- CAMERA RESCUE 📸 ---
        engine.World.Create(
            new Transform(new Vector3(0, 40, 5)), 
            new Camera(60f, 0.1f, 1000f) { Yaw = 90f, Pitch = -45f },
            new CameraFollow() { Target = Entity.Null, Offset = new Vector3(0, 40, -40), SmoothSpeed = 8f }
        );

        // NEW RANDOMIZED ROLES 🎲
        var rnd = new Random();
        var roles = Enum.GetValues<Shared.Components.AIRole>();
        
        var r1 = roles[rnd.Next(roles.Length)];
        var r2 = roles[rnd.Next(roles.Length)];
        
        while (r2 == r1) r2 = roles[rnd.Next(roles.Length)]; // Ensure distinct roles for variety

        engine.SpawnAIAgent(0, r1); // Player 1 (RED) 🟥
        engine.SpawnAIAgent(1, r2); // Player 2 (PURPLE) 🟪
        engine.RetargetCamera(0); // Default follow Red 🎥
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AllocConsole();
}
