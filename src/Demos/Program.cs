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
        Console.WriteLine("[BUILD CHECK] v.ORANGE.FIX - IF YOU SEE THIS, IT UPDATED (ORANGE)");
        
        using var engine = new GameEngine("NewAIGameEngine C# Demos", 1600, 900);
        
        // Systems
        PlayerSystem? playerSystem = null;
        CameraSystem? cameraSystem = null;
        GameLogicSystem? gameLogicSystem = null;
        
        engine.WorldReset += () => 
        {
            Console.WriteLine("[Demos] Recreating training arena...");
            engine.PhysicsSystem.Clear(); // 🛡️ CLEAR PHYSICS STATE to prevent phantom walls!
            int size = 60 + (engine.CurriculumLevel * 20); // DYNAMIC SCALING 📈
            Engine.Services.MapCreator.InitializeEmptyMap(size, size);
            CreateTrainingSession(engine, ref playerSystem);
            engine.SpawnTreasure(1);
            engine.SpawnHealthPack(2);
        };

        engine.OnLoad += () => 
        {
            Console.WriteLine("Initializing Systems & Scene...");

            // Initialize Systems
            playerSystem = new PlayerSystem(engine.World, engine.InputContext, engine.PhysicsSystem);
            cameraSystem = engine.CameraSystem; // Use shared instance
            // gameLogicSystem = new GameLogicSystem(engine.World, engine.InputContext, engine.PhysicsSystem);

            // Start the first session
            int size = 60 + (engine.CurriculumLevel * 20); // DYNAMIC SCALING 📈
            Engine.Services.MapCreator.InitializeEmptyMap(size, size);
            CreateTrainingSession(engine, ref playerSystem);
            
            // Explicitly Spawn Collectibles to ensure Blue isn't idle 💎💊
            engine.SpawnTreasure(1); 
            engine.SpawnHealthPack(2);
            
            // --- RPG STARTER PACK ---
            // Spawn 3 Weapon Crates near P1 to let them test "Better Armament" immediately.
            var p1Pos = Engine.Services.MapCreator.P1Start;
            engine.LootSystem.SpawnLootCrate(p1Pos + new Vector3(5, 0, 5), LootType.WeaponUpgrade, 60.0f);
            engine.LootSystem.SpawnLootCrate(p1Pos + new Vector3(-5, 0, 5), LootType.WeaponUpgrade, 60.0f);
            engine.LootSystem.SpawnLootCrate(p1Pos + new Vector3(0, 0, 10), LootType.ExperienceBoost, 60.0f);
        };

        engine.OnUpdate += (delta) => 
        {
            // Scene-specific logic can go here
        };

        engine.Initialize();

        // Manual Game Loop (Supports Hyper-Training / Time-Dilation)
        double lastTime = engine.Window.Time;
        while (!engine.IsClosing)
        {
            double currentTime = engine.Window.Time;
            double delta = currentTime - lastTime;
            lastTime = currentTime;

            engine.ProcessEvents();
            engine.Update(delta); 
            engine.Render();
            
            if (!engine.FastTraining) System.Threading.Thread.Sleep(1);
        }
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
        // Massive Arena Visuals (Centered at 100, 100 to match MapCreator grid)
        float s = 200.0f;
        float h = 100.0f;
        CreateStaticBox(new(h, -2, h), new(s, 1, s), new(0.3f, 0.35f, 0.4f, 1)); // Floor
        CreateStaticBox(new(0, 5, h), new(1, 10, s), new(0.6f, 0.3f, 0.3f, 1)); // West Wall
        CreateStaticBox(new(s, 5, h), new(1, 10, s), new(0.6f, 0.3f, 0.3f, 1)); // East Wall
        CreateStaticBox(new(h, 5, 0), new(s, 10, 1), new(0.6f, 0.3f, 0.3f, 1)); // North Wall
        CreateStaticBox(new(h, 5, s), new(s, 10, 1), new(0.6f, 0.3f, 0.3f, 1)); // South Wall

        // --- COMBATANTS ---

        if (engine.CurriculumLevel < 3)
        {
            CreateEnemy(new Vector3(80, 5, 120), engine.CurriculumLevel);
            CreateEnemy(new Vector3(120, 5, 120), engine.CurriculumLevel);
        }
        else
        {
            // LEVEL 3: THE GAUNTLET 🥊
            CreateEnemy(new Vector3(80, 5, 120), engine.CurriculumLevel);
            CreateEnemy(new Vector3(120, 5, 120), engine.CurriculumLevel);
            CreateEnemy(new Vector3(100, 5, 150), engine.CurriculumLevel); // Third one behind
            
            // Randomly scatter some obstacles
            for (int i = 0; i < 5; i++)
            {
                float rx = 50 + (float)new Random().NextDouble() * 100;
                float rz = 50 + (float)new Random().NextDouble() * 100;
                CreateStaticBox(new(rx, 5, rz), new(2, 10, 2), new(0.5f, 0.5f, 0.5f, 1));
            }
        }
    }

    private static void CreateEnemy(Vector3 pos, int curriculumLevel)
    {
        var engine = GameEngine.Instance!;
        var behavior = (curriculumLevel == 0) ? AIState.Searching : (curriculumLevel == 1) ? AIState.Searching : AIState.Searching; // Searching is fine
        
        // Level 0: Pure Stationary (Disable logic)
        // Level 1: Random Move
        // Level 2: Tactical
        
        var e = engine.World.Create(
            new Transform(pos) { Scale = new Vector3(2.0f) }, // Standard Size 2.0f
            new MeshRenderer("cube") { Color = new Vector4(1.0f, 0.5f, 0.0f, 1.0f) }, // ORANGE 🍊
            new RigidBody(BodyType.Dynamic, 1.5f),
            new Collider(ColliderType.Box, new Vector3(2.0f)), // Standard Hitbox
            new Enemy(EnemyType.Stalker) { AttackRange = (curriculumLevel > 0) ? 15.0f : 0.0f, MoveSpeed = (curriculumLevel > 0) ? 4.0f : 0.0f, FireRate = 1.0f },
            new Health(100f), // BUFFED: 100HP to allow for actual combat 🩸💪
            new Faction(FactionType.Enemy),
            new VFXComponent(new Vector4(1.0f, 0.5f, 0.0f, 1.0f)), // ORANGE VFX
            new AIBehavior(behavior),
            new AIPath(Vector3.Zero)
        );
        
        if (curriculumLevel == 0)
        {
            // Lock position for stationary targets
            engine.PhysicsSystem.SetLinearVelocity(engine.World.Get<RigidBody>(e).Handle, Vector3.Zero);
        }
    }

    private static void CreateTrainingSession(GameEngine engine, ref PlayerSystem? playerSystem)
    {
        // 1. Create Environment (Phase 8: High-Fidelity Terrain) 🏔️⏹️
        int size = 60 + (engine.CurriculumLevel * 20); // DYNAMIC SCALING 📈
        Engine.Services.MapCreator.InitializeEmptyMap(size, size);
        Engine.Services.MapCreator.SetStartPoints(
            new Vector3(8 * 3.0f, 2, 8 * 3.0f), 
            new Vector3((size - 9) * 3.0f, 2, (size - 9) * 3.0f)
        );

        // 1.5 Restore Enemies (Restored combat logic) 🛡️🔫
        // Use random safe spots to ensure they stay within the dynamic arena 🛰️
        for (int i = 0; i < 2 + engine.CurriculumLevel; i++)
        {
            Vector3 enemyPos = Engine.Services.MapCreator.FindRandomEmptyWorldSpot(1, size - 1);
            CreateEnemy(enemyPos, engine.CurriculumLevel);
        }

        // 2. Create Local Player (RED Agent - Client 0)
        var p1Pos = Engine.Services.MapCreator.P1Start;
        var player1 = engine.World.Create(
            new Transform(p1Pos) { Scale = new Vector3(2f) },
            new MeshRenderer("cube") { Color = new Vector4(1, 0, 0, 1) }, 
            new RigidBody(BodyType.Dynamic, 2f),
            new Collider(ColliderType.Box, new Vector3(2f)),
            new Player() { Name = "RED", PlayerId = 1, Speed = 15.0f, ShootCooldown = 0.5f },
            new Health(100f),
            new Faction(FactionType.Player), // CO-OP ALLY 🤝
            new AIBehavior() { Aggressiveness = 1.0f }, // HYBRID MODE: Auto-Shoot + AI Move 🧠🤖
            new AIPath(), // RESTORED: Red moves by AI now! 🤖
            new VFXComponent(new Vector4(1, 0, 0, 1)),
            new Shared.Components.Experience(), // RPG Leveling 🧪
            new Shared.Components.WeaponTier(Shared.Components.WeaponType.Standard, 1)  // Armament 🔫
        );
        engine.RegisterPlayerEntity(0, player1);

        // 3. Create Rival Player (BLUE Agent - Client 1)
        var p2Pos = Engine.Services.MapCreator.P2Start;
        var player2 = engine.World.Create(
            new Transform(p2Pos) { Scale = new Vector3(2f) }, 
            new MeshRenderer("cube") { Color = new Vector4(0, 0.4f, 1, 1) }, 
            new RigidBody(BodyType.Dynamic, 2f),
            new Collider(ColliderType.Box, new Vector3(2f)),
            new Player() { Name = "BLUE", PlayerId = 2, Speed = 15.0f, ShootCooldown = 0.5f },
            new Health(100f),
            new Faction(FactionType.Player), // CO-OP ALLY 🤝
            new AIBehavior() { Aggressiveness = 1.0f }, // AI BRAIN ENABLED 🧠
            new AIPath(), // LEGS ENABLED 🦵
            new VFXComponent(new Vector4(0, 0.4f, 1, 1)),
            new Shared.Components.Experience(), // RPG Leveling 🧪
            new Shared.Components.WeaponTier(Shared.Components.WeaponType.Standard, 1)  // Armament 🔫
        );
        engine.RegisterPlayerEntity(1, player2);

        // 4. Create Camera (Watching P1)
        engine.World.Create(
            new Transform(new Vector3(0, 40, 5)), 
            new Camera(60f, 0.1f, 1000f) { Yaw = 90f, Pitch = -45f },
            new CameraFollow() { Target = player1, Offset = new Vector3(0, 40, -40), SmoothSpeed = 8f }
        );

        // Ensure PlayerSystem is updated with new world state
        if (playerSystem == null) 
        {
            playerSystem = new PlayerSystem(engine.World, engine.InputContext, engine.PhysicsSystem);
            engine.Systems.Add(playerSystem);
        }

        // 5. Add GameLogicSystem for enemies (Already added to engine.Systems globally, but we can ensure it here)
        var gameLogicSystem = new GameLogicSystem(engine.World, engine.InputContext, engine.PhysicsSystem, engine.Audio);
        if (!engine.Systems.Any(s => s is GameLogicSystem)) engine.Systems.Add(gameLogicSystem);
        
        // 6. Add TrainingSystem for RL 🧠 (Enables Resets & Rewards)
        var trainingSystem = new TrainingSystem(engine.World);
        if (!engine.Systems.Any(s => s is TrainingSystem)) engine.Systems.Add(trainingSystem);
    }
}
