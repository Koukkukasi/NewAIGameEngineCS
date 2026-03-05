using Silk.NET.Windowing;
using Silk.NET.Input;
using Silk.NET.Maths;
using Engine.Rendering;
using Engine.Networking;
using Engine.Core;
using Arch.Core;

namespace Engine;

using System.Numerics;
using Shared.Components;
using System.Linq;
using System.Collections.Concurrent;
using System.Collections.Generic;

public class GameEngine : IDisposable
{
    private IWindow _window;
    public IWindow Window => _window;

    public static GameEngine? Instance { get; private set; }

    private IRenderer? _renderer;
    public IRenderer? Renderer => _renderer;

    // ECS
    private Arch.Core.World _world;
    public Arch.Core.World World => _world;
    private Engine.ECS.Systems.PhysicsSystem _physicsSystem = null!;
    private Engine.ECS.Systems.CameraSystem _cameraSystem = null!;
    private Engine.ECS.Systems.RenderSystem _renderSystem = null!;
    private Engine.ECS.Systems.CombatSystem _combatSystem = null!;
    private Engine.ECS.Systems.ProjectileSystem _projectileSystem = null!;
    private Engine.ECS.Systems.UISystem _uiSystem = null!;
    private Engine.ECS.Systems.VFXSystem _vfxSystem = null!;
    private Engine.ECS.Systems.NavigationSystem _navigationSystem = null!;
    private Engine.ECS.Systems.DebugSystem _debugSystem = null!;
    private Engine.Services.GeminiLiveService _geminiLive = null!;
    private Engine.Services.AudioService _audio = null!;
    private Engine.ECS.Systems.TrainingSystem _trainingSystem = null!;
    private Engine.ECS.Systems.PickupSystem _pickupSystem;
    private Engine.ECS.Systems.ProgressionSystem _progressionSystem; // NEW 🧪
    private Engine.ECS.Systems.LootSystem _lootSystem;               // NEW 🔫
    private Engine.ECS.Systems.DoorSystem _doorSystem;               // 🚪
    private Engine.ECS.Systems.PressurePlateSystem _pressurePlateSystem; // 🔘
    private Engine.ECS.Systems.GameLogicSystem _gameLogicSystem = null!;
    private Engine.ECS.Systems.EnemySpawnSystem _enemySpawnSystem = null!;
    private Engine.ECS.Systems.GameStateSystem _gameStateSystem = null!;
    private Engine.ECS.Systems.PickupSpawnSystem _pickupSpawnSystem = null!;
    private Engine.ECS.Systems.QuestSystem _questSystem = null!;
// Maritime systems removed (moved to MaritimeGame project) 
    


    
    public Engine.Services.AudioService Audio => _audio;
    
    // --- SCORING & ROUNDS ---
    private int _playerWins = 0;
    private int _enemyWins = 0;
    private int _roundCount = 1;
    private int _score = 0; // Cumulative Arcade Score 🛡️
    private float _resetTimer = -1f; // -1 means no reset pending
    
    public event Action? WorldReset;
    public long FrameCount { get; private set; }
    private Engine.Core.AntigravityCore _brainCore = null!;
    
    // Multiplayer Mapping
    private ConcurrentDictionary<int, Entity> _playerEntities = new();
    private List<Entity> _diamonds = new(); // The Hoard 💎💎💎
    private Vector3 _p1Start, _p2Start;    // Tracking for Debug visualization
    private Random _rnd = new Random();

    public Engine.Services.GeminiLiveService GeminiLive => _geminiLive;
    public Engine.ECS.Systems.CameraSystem CameraSystem => _cameraSystem;
    public Engine.ECS.Systems.RenderSystem RenderSystem => _renderSystem;
    public Engine.ECS.Systems.PhysicsSystem PhysicsSystem => _physicsSystem;
    public Engine.ECS.Systems.LootSystem? LootSystem { get; set; } // EXPOSED & INJECTABLE 🔫
    public Engine.ECS.Systems.TrainingSystem TrainingSystem => _trainingSystem; // EXPOSED for UI 📊
    private Engine.ECS.Systems.PlayerSystem _playerSystem;
    
    public Vector3 P1Start => _p1Start;
    public Vector3 P2Start => _p2Start;
    public int CurriculumLevel => _trainingSystem?.CurriculumLevel ?? 0;
    public int RoundCount => _roundCount;
    public float RoundTime => _gameLogicTime; 

    private List<Engine.ECS.Systems.ISystem> _systems = new();
    public List<Engine.ECS.Systems.ISystem> Systems => _systems;
    private bool _fastTraining = false;
    public bool FastTraining => _fastTraining;
    public bool DisableAutoRespawn { get; set; } = false; // 🛑 Prevents Engine from auto-spawning RPG chars
    public bool IsMaritimeMode { get; set; } = false; // ⚓ Disables dungeon crawler systems in maritime scenes
    private double _stateTimer = 0;
    private long _frameCount = 0;
    private float _gameLogicTime = 0; // Cumulative time in current round 🛡️

    public event Action<double>? OnUpdate;
    public event Action<double>? OnRender;
    public event Action? OnLoad;

    // Movement State (Phase 15: First Person Flight)
    private IKeyboard? _primaryKeyboard;
    private System.Numerics.Vector3 _cameraPos = new System.Numerics.Vector3(0.0f, 0.0f, 5.0f);
    private System.Numerics.Vector3 _cameraFront = new System.Numerics.Vector3(0.0f, 0.0f, -1.0f);
    private System.Numerics.Vector3 _cameraUp = System.Numerics.Vector3.UnitY;
    private float _cameraSpeed = 5.0f;

    public GameEngine(string title, int width, int height, bool fastTraining = false)
    {
        Instance = this;
        _fastTraining = fastTraining;

        _world = World.Create();

        // Immediate Networking Bind
        _brainCore = new Engine.Core.AntigravityCore();
        Engine.Networking.NetworkManager.StartServer(5005);

        var options = WindowOptions.Default;
        options.Size = new Vector2D<int>(width, height);
        options.Title = title;
        options.VSync = false;
        options.WindowState = WindowState.Normal; // Start windowed so they can resize it 'if they want' 🪟
        options.API = GraphicsAPI.Default;
        options.UpdatesPerSecond = 0; // Unlimited for High-Refresh (>144 FPS) ⚡
        options.FramesPerSecond = 0;  // Unlimited
        
        FrameCount = 0;
        
        if (_fastTraining)
        {
            options.VSync = false;
            Console.WriteLine("[Engine] HYPER-TRAINING ACTIVE: Framerate Unlocked (Time Dilation Enabled)");
        }

        _window = Silk.NET.Windowing.Window.Create(options);
        
        // No automatic window event registration. 
        // We drive the engine manually in Program.cs to support Hyper-Training.
        
        // _window.Initialize(); // Initialize to get Input Context
    }

    private IInputContext? _input;
    public IInputContext InputContext => _input ?? throw new InvalidOperationException("Input not initialized");
    public bool IsClosing => _window.IsClosing;

    public void Run()
    {
        _window.Run();
    }



    public void Initialize()
    {
        _window.Initialize();
        OnWindowLoad();
    }

    public void OnWindowLoad()
    {
        _input = _window.CreateInput();
        _primaryKeyboard = _input.Keyboards.FirstOrDefault();
        
        // Initialize Renderer
        _renderer = new OpenGLRenderer(_window);
        _renderer.Initialize();

        // Hook Window Events 🪟⚡
        _window.Resize += OnWindowResize;
        _window.FramebufferResize += OnWindowResize;
        
        // Initialize Audio Early 🔊
        _audio = new Engine.Services.AudioService();
        _audio.LoadSound("fire", "assets/sounds/fire.wav");
        _audio.LoadSound("impact", "assets/sounds/impact.wav");
        _audio.LoadSound("death", "assets/sounds/death.wav");
        _audio.LoadSound("pickup", "assets/sounds/pickup.wav");
        _audio.LoadSound("click", "assets/sounds/click.wav");
        _audio.LoadSound("level_up", "assets/sounds/level_up.wav");

        // Initialize ECS
        _cameraSystem = new Engine.ECS.Systems.CameraSystem(_world, _input);
        _renderSystem = new Engine.ECS.Systems.RenderSystem(_world, _renderer);
        _physicsSystem = new Engine.ECS.Systems.PhysicsSystem(_world);
        // _playerSystem moved to Game.Program
        _combatSystem = new Engine.ECS.Systems.CombatSystem(_world, _physicsSystem);
        _projectileSystem = new Engine.ECS.Systems.ProjectileSystem(_world, _physicsSystem);
        _vfxSystem = new Engine.ECS.Systems.VFXSystem(_world);
        _navigationSystem = new Engine.ECS.Systems.NavigationSystem(_world);
        _uiSystem = new Engine.ECS.Systems.UISystem(_world, _renderer!);
        _debugSystem = new Engine.ECS.Systems.DebugSystem(_world, _renderer!, _input, this);
        _trainingSystem = new Engine.ECS.Systems.TrainingSystem(_world);
        // _pickupSystem moved to Game.Program
        // _progressionSystem moved to Game.Program
        // _lootSystem moved to Game.Program
        if (!IsMaritimeMode)
        {
            _gameLogicSystem = new Engine.ECS.Systems.GameLogicSystem(_world, _input, _physicsSystem, _audio);
            _enemySpawnSystem = new Engine.ECS.Systems.EnemySpawnSystem(_world);
            _gameStateSystem = new Engine.ECS.Systems.GameStateSystem(_world);
            _pickupSpawnSystem = new Engine.ECS.Systems.PickupSpawnSystem(_world);
            _questSystem = new Engine.ECS.Systems.QuestSystem(_world);
        }
        // _doorSystem moved to Game.Program
        // _pressurePlateSystem moved to Game.Program

        // Note: Systems will be added to _systems list in Program.cs/OnLoad for better visibility
        _systems.Clear();
        _systems.Add(_projectileSystem); // PRE-PHYSICS ⚡ (shared: maritime uses projectiles too)
        
        if (!IsMaritimeMode)
        {
            // RPG-only systems — maritime has its own systems registered in Program.cs
            _systems.Add(_combatSystem);     // PRE-PHYSICS 🛡️
            _systems.Add(_gameStateSystem);  // Round management & objectives 🏆
            _systems.Add(_enemySpawnSystem); // Enemy spawning 👾
            _systems.Add(_pickupSpawnSystem); // Pickup spawning 🎁
            _systems.Add(_questSystem);      // Quest tracking (LOCKED portals) 📜
            _systems.Add(_gameLogicSystem);  // AI & remaining logic 🧠
        }
        
        _systems.Add(_physicsSystem);
        _systems.Add(new Engine.ECS.Systems.LifetimeSystem(_world)); // 🧹 Always clean up expired entities
        // _systems.Add(_playerSystem); // Restore WASD 🛡️
        _systems.Add(_cameraSystem); 
        
        if (!IsMaritimeMode)
        {
            _systems.Add(_navigationSystem); // Add Navigation 🗺️
            _systems.Add(_vfxSystem);
        }
        
        _systems.Add(_uiSystem); // UI System 📊

        if (!IsMaritimeMode)
        {
            _systems.Add(new Engine.ECS.Systems.LivePromptSystem(_world, _input, _renderSystem)); 
        }
        
        _systems.Add(_debugSystem); // Debug overlay

        // Register Input Toggles
        if (_input != null)
        {
            foreach (var keyboard in _input.Keyboards)
            {
                keyboard.KeyDown += (k, key, i) => 
                {
                    if (key == Key.F3) _debugSystem.ShowOverlay = !_debugSystem.ShowOverlay;
                    if (key == Key.F4) _cameraSystem.IsFreeCam = !_cameraSystem.IsFreeCam;
                    if (key == Key.F5) _debugSystem.ShowMapGrid = !_debugSystem.ShowMapGrid;
                    if (key == Key.F6) Engine.DevTools.AIVisualization.Instance.IsEnabled = !Engine.DevTools.AIVisualization.Instance.IsEnabled;
                    
                    if (key == Key.F11)
                    {
                        var nextState = (_window.WindowState == WindowState.Fullscreen) 
                            ? WindowState.Maximized 
                            : WindowState.Fullscreen;
                        
                        _window.WindowState = nextState;
                        
                        // Ensure borderless behavior in fullscreen
                        _window.WindowBorder = (nextState == WindowState.Fullscreen)
                            ? WindowBorder.Hidden
                            : WindowBorder.Resizable;

                        Console.WriteLine($"[Engine] Window State Transition: {nextState} (Border: {_window.WindowBorder})");
                    }
                };
            }

            // FORCE DEBUG/HUD ON BY DEFAULT 🕵️‍♀️
            _debugSystem.ShowOverlay = true;
            _debugSystem.ShowMapGrid = true; 
            _uiSystem.Enabled = true; // Phase 89 Stability 🛡️
        }
        // _renderSystem intentionally excluded from _systems (updated in Render loop)
        
        // Initialize AI Service
        _geminiLive = new Engine.Services.GeminiLiveService(_world);
        
        OnLoad?.Invoke();
        
        // Initial Matrix Update
        _cameraSystem.UpdateMatrices(_window.Size.X, _window.Size.Y);

        // AI Agent (Client 0) will now be spawned dynamically in CreateEnvironment/GenerateArena
        // to handle round-resets correctly. 🕵️‍♀️🧠
    }

    public void NetworkUpdate()
    {
        float dt = 1.0f / 60.0f; // Standard heartbeat dt
        
        var clients = Engine.Networking.NetworkManager.GetConnectedClientIds().ToList();
        if (_frameCount % 60 == 0 && clients.Count > 0)
            Console.WriteLine($"[Engine] Network Update: {clients.Count} clients connected (IDs: {string.Join(", ", clients)})");

        foreach (var clientId in clients)
        {
            var clientState = CaptureStateForClient(clientId, dt);
            Engine.Networking.NetworkManager.SendStateToClient(clientId, clientState);
        }
    }

    public void ProcessEvents()
    {
        _window.DoEvents();
    }

    public void Update(double delta)
    {
        FrameCount++;
        lock (_world)
        {
            float dt = (float)delta;
            if (float.IsNaN(dt) || dt <= 0) dt = 1.0f / 60.0f;
            dt = Math.Min(dt, 0.033f); // Max 33ms per step (30fps equivalent) to prevent physics explosions 🛡️💣

            Step(dt);

            // Sync with AI (60Hz for Arcade Feel) ⚡
            _stateTimer += dt;
            if (_stateTimer >= (1.0f / 60.0f))
            {
                NetworkUpdate();
                _stateTimer = 0;
            }
            
            OnUpdate?.Invoke(delta);
        }
    }

    public void PhysicsStep(float dt)
    {
        Step(dt); // Drive the unified simulation
    }

    public void Step(float dt)
    {
        // ⏱️ SLOW-MO KILL CAM — scale dt globally for dramatic effect
        float realDt = dt; // Save REAL frame time before scaling (for FPS display)
        dt *= Shared.Components.BattleState.TimeScale;
        _gameLogicTime += dt;
        try
        {
            // 0. RESET MANUAL MOVEMENT FLAG 🛡️✨
            // Ensure AI must provide continuous input to maintain control over heuristics
            if (!IsMaritimeMode)
            {
                var playerResetQuery = new QueryDescription().WithAll<Player>();
                _world.Query(in playerResetQuery, (ref Player p) => p.IsManualMoving = false);
            }

            // 1. Networking commands are now processed exclusively in GameLogicSystem.cs 🧠🛡️
            // This prevents double-application of commands and conflicting cooldown logic.
            
            // Process AI Generation Queue (Safe Dequeue)
            while (Engine.Services.GeminiLiveService.MainThreadActions.TryDequeue(out var action))
            {
                lock (_world)
                {
                    action.Invoke();
                }
            }
            
            // 2. Run ECS Systems
            if (_resetTimer > 0)
            {
                _resetTimer -= dt;
                if (_resetTimer <= 0)
                {
                    TriggerReset();
                    return; // SAFE EXIT
                }
            }

            foreach (var system in _systems)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                system.Update(dt);
                sw.Stop();
                
                // Log slow systems every 120 frames
                if (FrameCount % 120 == 0 && sw.ElapsedMilliseconds >= 1)
                {
                    Console.WriteLine($"[PERF] {system.GetType().Name}: {sw.ElapsedMilliseconds}ms");
                }
            }

            if (_resetTimer < 0) 
            {
                CheckGameOver();
            }

            // Fallback colors (RPG mode only)
            if (!IsMaritimeMode)
            {
                var pQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.Player, Shared.Components.MeshRenderer>();
                _world.Query(in pQuery, (Entity e, ref Shared.Components.Player p, ref Shared.Components.MeshRenderer mr) => {
                    if (mr.Color.X == 0 && mr.Color.Y == 0 && mr.Color.Z == 0)
                        mr.Color = (p.PlayerId == 0) ? new Vector4(1, 0, 0, 1) : new Vector4(0.5f, 0, 1, 1);
                });
            }

            // 3. Update Camera Matrices
            if (_renderer != null)
            {
                _renderer.SetViewMatrix(_cameraSystem.ViewMatrix);
            }

            // 4. Survival Reward (Unified Heartbeat) 💓 — RPG only
            if (!IsMaritimeMode)
            {
                var survivalQuery = new QueryDescription().WithAll<Player, Health>();
                _world.Query(in survivalQuery, (Entity e, ref Player p, ref Health h) =>
                {
                    if (h.Current > 0)
                    {
                        p.LastReward += 0.01f;
                        p.CumulativeReward += 0.01f;
                    }
                });
            }

            // 5. DOTA-Style Crystal Vulnerability Check 🏛️ — RPG only
            if (!IsMaritimeMode && _frameCount % 60 == 0)
            {
                int redOuterCount = 0;
                int blueOuterCount = 0;
                var crystalQuery = new QueryDescription().WithAll<VoidCrystal, Health>();
                _world.Query(in crystalQuery, (ref VoidCrystal vc, ref Health h) =>
                {
                    if (!h.IsDead && !vc.IsMainCrystal)
                    {
                        if (vc.TeamId == 0) redOuterCount++;
                        else blueOuterCount++;
                    }
                });

                _world.Query(in crystalQuery, (Entity e, ref VoidCrystal vc, ref Health h, ref MeshRenderer mr) =>
                {
                    if (vc.IsMainCrystal && !vc.IsVulnerable)
                    {
                        bool shouldUnlock = (vc.TeamId == 0 && redOuterCount == 0) || 
                                           (vc.TeamId == 1 && blueOuterCount == 0);
                        if (shouldUnlock)
                        {
                            vc.IsVulnerable = true;
                            mr.Color = new Vector4(mr.Color.X * 1.5f, mr.Color.Y * 1.5f, mr.Color.Z * 1.5f, 1.0f);
                            Console.WriteLine($"[OBJECTIVE] {vc.TeamName} ANCIENT IS NOW VULNERABLE! 🏛️⚠️");
                        }
                    }
                });

                _world.Query(in crystalQuery, (ref VoidCrystal vc, ref Health h) =>
                {
                    if (vc.IsMainCrystal && h.IsDead)
                    {
                        string losingTeam = vc.TeamName;
                        string winningTeam = vc.TeamId == 0 ? "BLUE" : "RED";
                        Console.WriteLine($"🏆🏆🏆 {winningTeam} TEAM WINS! 🏆🏆🏆");
                        if (winningTeam == "RED") _playerWins++;
                        else _enemyWins++;
                        _resetTimer = 3.0f;
                    }
                });
            }

            // 7. Automatic Respawn (RPG Mode Only)
            if (_frameCount % 120 == 0 && !DisableAutoRespawn)
            {
                for (int cid = 0; cid <= 1; cid++)
                {
                    bool exists = false;
                    var nameToFind = (cid == 0) ? "RED" : "BLUE";
                    var checkQuery = new QueryDescription().WithAll<Player>();
                    _world.Query(in checkQuery, (ref Player pCheck) => {
                        if (pCheck.Name == nameToFind) exists = true;
                    });
                    if (!exists) 
                    {
                        // RESTORED: Standard Agent Respawn 🤖
                        var role = (cid == 0) ? Shared.Components.AIRole.Berserker : Shared.Components.AIRole.Scout;
                        SpawnAIAgent(cid, role);
                    }
                }
            }

            _frameCount++; 
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CRITICAL ERROR] Engine Step Failed: {ex.Message}");
            throw;
        }
    }

    public void Render()
    {
        if (_renderer == null) return;
        
        var renderSw = System.Diagnostics.Stopwatch.StartNew();
        
        lock (_world)
        {
            OnRender?.Invoke(0.016); // Heartbeat Fix
            
            // --- SYNC AUDIO LISTENER 👂 ---
            _audio.SetListenerPosition(_cameraPos, _cameraFront, _cameraUp);

            // 1. CLEAR (Ocean Sky Blue ☀️)
            _renderer.Clear(new System.Numerics.Vector4(0.15f, 0.30f, 0.55f, 1.0f));

            // 2. ECS RENDERING (ocean, ships, grid — all inside HDR pass)
            _renderSystem.Update(0.016f);

            // 3. DEBUG LASER EYES (Silenced to unclutter view 🔇)
            /* 
            foreach (var kvp in _playerEntities)
            {
                // ... (Removed for performance and visual clarity)
            }
            */

            // 4. UI & DEBUG OVERLAY — drawn here (after 3D scene), not in Step() ☢️
            _debugSystem.Update(0.016f);
            _uiSystem.IsRenderPhase = true;
            _uiSystem.Update(0.016f);
            _uiSystem.IsRenderPhase = false;
        }
        
        long renderMs = renderSw.ElapsedMilliseconds;
        var swapSw = System.Diagnostics.Stopwatch.StartNew();

        _window.SwapBuffers();
        
        swapSw.Stop();
        renderSw.Stop();
        
        // Log full frame breakdown every 120 frames
        if (FrameCount % 120 == 0)
        {
            Console.WriteLine($"[PERF-FRAME] Render: {renderMs}ms | SwapBuffers: {swapSw.ElapsedMilliseconds}ms | Total: {renderSw.ElapsedMilliseconds}ms");
        }
    }

    private void OnWindowResize(Vector2D<int> size)
    {
        _renderer?.OnResize(size);
        _cameraSystem?.UpdateMatrices(size.X, size.Y);
    }

    private void OnWindowClosing()
    {
        _renderer?.Dispose();
    }

    public Shared.EngineState CaptureStateForClient(int clientId, float dt)
    {
        var state = new Shared.EngineState
        {
            FrameCount = _frameCount,
            DeltaTime = dt,
            Enemies = new List<Shared.AgentState>(),
            Projectiles = new List<Shared.ProjectileState>(),
            Structures = new List<Shared.StructureState>(),
            Round = new Shared.RoundInfo { RoundCount = _roundCount, PlayerWins = _playerWins, EnemyWins = _enemyWins },
            MyPlayerId = clientId + 1,
            LastReward = 0,
            CumulativeReward = 0
        };

        // 0. CAPTURE MAP - DISABLED (Brain overflow fix 🛡️)
        // The brain doesn't need raw map data for decision making
        // Pathfinding is done server-side in NavigationSystem
        /* 
        if (_frameCount % 300 == 0 || _frameCount < 10)
        {
            state.Map = new Shared.MapState
            {
                Width = Engine.Services.MapCreator.Width,
                Height = Engine.Services.MapCreator.Height,
                TileSize = Engine.Services.MapCreator.TileSize,
                Data = new byte[Engine.Services.MapCreator.Width * Engine.Services.MapCreator.Height]
            };
            
            for (int x = 0; x < state.Map.Width; x++)
                for (int z = 0; z < state.Map.Height; z++)
                    state.Map.Data[z * state.Map.Width + x] = (byte)Engine.Services.MapCreator.MapData[x, z];
        }
        */

        // 1. Capture All Agents (Exclude self from Enemies later)
        var agentQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.Player, Shared.Components.Transform, Shared.Components.RigidBody>();
        _world.Query(in agentQuery, (Entity e, ref Shared.Components.Player p, ref Shared.Components.Transform t, ref Shared.Components.RigidBody rb) =>
        {
            var pName = p.Name;
            var pos = t.Position;
            var rot = t.Rotation;

            if (_frameCount % 600 == 0)
                Console.WriteLine($"[Engine] Client {clientId} Scan: Entity {e.Id} has Name '{pName}' at {pos}");

            // NAMES-BASED PINNING: ID 0 is RED, ID 1 is BLUE 🛡️
            bool isMyClient = (clientId == 0 && pName == "RED") || (clientId == 1 && pName == "BLUE");
            
            if (isMyClient)
            {
                _playerEntities[clientId] = e;
            }

            // Sensing (Wall Collision)
            bool isColliding = false;
            if (Engine.Services.MapCreator.MapData != null)
            {
                float tileSize = Engine.Services.MapCreator.TileSize;
                int gx = (int)Math.Round(pos.X / tileSize);
                int gz = (int)Math.Round(pos.Z / tileSize);
                if (gx >= 0 && gx < Engine.Services.MapCreator.Width && gz >= 0 && gz < Engine.Services.MapCreator.Height)
                    if (Engine.Services.MapCreator.MapData[gx, gz] == 1) isColliding = true;
            }

            // Sensing (Laser Eyes) - REDUCED FOR PERFORMANCE ⚡
            List<float> laserDistances = new();
            bool seesDiamond = false;
            float[] angles = { 0, 90, 180, 270 }; // 4 directions instead of 8
            foreach (var angle in angles)
            {
                float rad = angle * (MathF.PI / 180.0f);
                Vector3 dir = new Vector3(MathF.Cos(rad), 0, MathF.Sin(rad));
                var (hitDist, isDiamond) = _physicsSystem.Raycast(pos + dir * 3.0f, dir, 30.0f);
                laserDistances.Add(hitDist);
                if (isDiamond) seesDiamond = true;
            }

            var agentState = new Shared.AgentState
            {
                Id = e.Id,
                Position = pos,
                Rotation = QuaternionToEuler(rot).ToString(),
                Health = _world.Has<Health>(e) ? _world.Get<Health>(e).Current : 100f,
                IsAlive = _world.Has<Health>(e) ? (_world.Get<Health>(e).Current > 0.01f) : true,
                IsCollidingWithWall = isColliding,
                SeesDiamond = seesDiamond,
                LaserEyes = laserDistances
            };

            if (isMyClient)
            {
                state.Player = agentState;
                state.LastReward = p.LastReward;
                state.CumulativeReward = p.CumulativeReward;
                p.LastReward = 0; // Clear after capture
            }
            else
            {
                state.Enemies.Add(agentState);
            }
        });

        if (state.Player == null && _frameCount % 60 == 0) Console.WriteLine($"[WARNING] Client {clientId} NO ENTITY MAPPED!");

        // 2. Capture (Static) Enemies if any (e.g. Spires)
        var enemyQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.Enemy, Shared.Components.Transform, Shared.Components.RigidBody>();
        _world.Query(in enemyQuery, (Entity e, ref Shared.Components.Enemy en, ref Shared.Components.Transform t, ref Shared.Components.RigidBody rb) =>
        {
            state.Enemies.Add(new Shared.AgentState
            {
                Id = e.Id,
                Position = t.Position,
                Rotation = QuaternionToEuler(t.Rotation).ToString(),
                Velocity = rb.IsCreated ? _physicsSystem.GetLinearVelocity(rb.Handle) : System.Numerics.Vector3.Zero,
                Health = _world.Has<Shared.Components.Health>(e) ? _world.Get<Shared.Components.Health>(e).Current : 100f,
                IsAlive = true
            });
        });

        // 3. Capture Structures
        /* PERSISTENT MAP OPTIMIZATION: Disabling per-frame static map capture for performance 🚀
        var structQuery = new Arch.Core.QueryDescription()
            .WithAll<Shared.Components.Transform, Shared.Components.MeshRenderer>()
            .WithNone<Shared.Components.Player, Shared.Components.Enemy, Shared.Components.Projectile, Shared.Components.Particle, Shared.Components.Lifetime>();
            
        _world.Query(in structQuery, (Entity e, ref Shared.Components.Transform t, ref Shared.Components.MeshRenderer mr) =>
        {
            state.Structures.Add(new Shared.StructureState
            {
                Id = e.Id,
                Position = t.Position,
                Scale = t.Scale
            });
        });
        */

        // 4. Capture Health Packs
        var hpQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.HealthPack, Shared.Components.Transform>();
        _world.Query(in hpQuery, (Entity e, ref Shared.Components.HealthPack hp, ref Shared.Components.Transform t) =>
        {
            state.HealthPacks.Add(new Shared.PickupState
            {
                Id = e.Id,
                Position = t.Position,
                IsAvailable = hp.IsAvailable
            });
        });

        // 5. Capture Ammo Packs
        var ammoQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.AmmoPack, Shared.Components.Transform>();
        _world.Query(in ammoQuery, (Entity e, ref Shared.Components.AmmoPack ammo, ref Shared.Components.Transform t) =>
        {
            state.AmmoPacks.Add(new Shared.PickupState
            {
                Id = e.Id,
                Position = t.Position,
                IsAvailable = ammo.IsAvailable
            });
        });

        // 6. Capture Projectiles
        var projQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.Projectile, Shared.Components.Transform, Shared.Components.RigidBody>();
        _world.Query(in projQuery, (Entity e, ref Shared.Components.Projectile p, ref Shared.Components.Transform t, ref Shared.Components.RigidBody rb) =>
        {
            state.Projectiles.Add(new Shared.ProjectileState
            {
                Id = e.Id,
                Position = t.Position,
                Velocity = rb.IsCreated ? _physicsSystem.GetLinearVelocity(rb.Handle) : System.Numerics.Vector3.Zero
            });
        });

        // 7. Capture Covers
        var coverQuery = new Arch.Core.QueryDescription().WithAll<Shared.Components.Cover, Shared.Components.Transform>();
        _world.Query(in coverQuery, (Entity e, ref Shared.Components.Cover c, ref Shared.Components.Transform t) =>
        {
            state.Covers.Add(new Shared.CoverState
            {
                Id = e.Id,
                Position = t.Position,
                Scale = t.Scale
            });
        });

        return state;
    }
    
    public void RegisterPlayerEntity(int clientId, Entity entity)
    {
        _playerEntities[clientId] = entity;
    }

    private void CheckGameOver()
    {
        Entity? p1 = null;
        Entity? p2 = null;

        var playerQuery = new QueryDescription().WithAll<Shared.Components.Player, Shared.Components.Health>();
        _world.Query(in playerQuery, (Entity e, ref Shared.Components.Player p) => {
            if (p.PlayerId == 1) p1 = e;
            if (p.PlayerId == 2) p2 = e;
        });

        bool p1Dead = p1.HasValue && _world.Get<Shared.Components.Health>(p1.Value).Current <= 0;
        bool p2Dead = p2.HasValue && _world.Get<Shared.Components.Health>(p2.Value).Current <= 0;

        if (p1Dead || p2Dead)
        {
            if (p1Dead) 
            {
                _enemyWins++; // BLUE (P2) wins
                Console.WriteLine($">>> [Game] BLUE (P2) VICTORY! RED (P1) DEFEATED (Health: {_world.Get<Health>(p1.Value).Current}) <<<");
            }
            else if (p2Dead) 
            {
                _playerWins++; // RED (P1) wins
                Console.WriteLine($">>> [Game] RED (P1) VICTORY! BLUE (P2) DEFEATED (Health: {_world.Get<Health>(p2.Value).Current}) <<<");
            }

            Console.WriteLine($"[Score] RED (P1): {_playerWins} | BLUE (P2): {_enemyWins}");
            _resetTimer = 3.0f; // Start the dramatic pause
        }
    }

    private void SpawnStructure(System.Numerics.Vector3 position)
    {
        _world.Create(
            new Shared.Components.Transform(position) { Scale = new System.Numerics.Vector3(2, 2, 2) },
            new Shared.Components.MeshRenderer { 
                MeshId = "Cube", 
                Color = new Vector4(0.5f, 0.5f, 0.5f, 1) // Gray neutral structure
            }, 
            new Shared.Components.VFXComponent(new Vector4(0.5f, 0.5f, 0.5f, 1)),
            new Shared.Components.RigidBody(Shared.Components.BodyType.Static),
            new Shared.Components.Collider(Shared.Components.ColliderType.Box, new System.Numerics.Vector3(2, 2, 2)),
            new Shared.Components.Health(100.0f), // Destructible!
            new Shared.Components.Faction(FactionType.Neutral)
        );
    }

        

    public void SpawnExplosion(Vector3 position, float radius, Vector4 color)
    {
        // Spawn Visual Explosion (Flash + Particles) 💥
        
        // 1. Flash Light — reduced scale (was radius * 2)
        _world.Create(
            new Transform(position) { Scale = new Vector3(radius) },
            new MeshRenderer("cube") { Color = new Vector4(color.X, color.Y, color.Z, 0.5f) },
            new Lifetime(0.08f) // Instant flash
        );

        // 2. Shockwave 🌊 — reduced scale (was radius * 3, caused giant white blobs)
        _world.Create(
            new Transform(position) { Scale = new Vector3(1.0f) },
            new MeshRenderer("cube") { Color = new Vector4(color.X, color.Y, color.Z, 0.2f) },
            new Construction(new Vector3(radius * 0.5f), 10.0f), // Much smaller expansion
            new Lifetime(0.15f) // Shorter lifetime
        );

        // 3. Debris / Particles 🎇 — CAPPED at 2 max for performance (was 5)
        int particleCount = Math.Min((int)(radius), 2);
        for (int i = 0; i < particleCount; i++)
        {
            Vector3 velocity = new Vector3(
                (float)(_rnd.NextDouble() * 2 - 1),
                (float)(_rnd.NextDouble() * 2 - 1),
                (float)(_rnd.NextDouble() * 2 - 1));
            velocity = Vector3.Normalize(velocity) * (5.0f + (float)_rnd.NextDouble() * 10f);

            _world.Create(
                new Transform(position),
                new MeshRenderer("cube") { Color = color },
                new Particle(velocity, new Vector4(0, -9.8f, 0, 0), 0.5f + (float)_rnd.NextDouble() * 0.5f, 0),
                new Lifetime(0.4f) // Shorter lifetime
            );
        }
    }

    public void SpawnProjectile(Vector3 spawnPos, Vector3 direction, int ownerId, int ownerEntityId, FactionType faction, WeaponTier wt, float damageMultiplier = 1.0f)
    {
        // (Variables defined below)

        // Debug spawning 🕵️‍♀️
        if (_roundCount % 10 == 0 && Random.Shared.Next(0, 50) == 0) 
            Console.WriteLine($"[Projectile] Spawned at {spawnPos} from {faction} (Type: {wt.Type})");

        Vector4 pColor;
        if (faction == FactionType.Enemy) 
        {
            pColor = new Vector4(1.0f, 0.4f, 0.0f, 1.0f); // Solid Orange
        }
        else 
        {
            pColor = wt.Tier switch
            {
                2 => new Vector4(1.0f, 1.0f, 0.0f, 1.0f), 
                3 => new Vector4(0.0f, 1.0f, 0.0f, 1.0f), 
                4 => new Vector4(0.0f, 1.0f, 1.0f, 1.0f), 
                5 => new Vector4(1.0f, 0.0f, 1.0f, 1.0f), 
                _ => (ownerId == 1) ? new Vector4(1, 0, 0, 1) : new Vector4(0, 0.4f, 1, 1)
            };
        }

        float baseSpeed = 100.0f; // FASTER (Was 50.0f) 🚀
        float baseDamage = (faction == FactionType.Enemy) ? 8.0f : 12.0f; 
        float actualSpeed = baseSpeed * wt.ProjectileSpeedMultiplier;
        float actualDamage = baseDamage * wt.DamageMultiplier * damageMultiplier; // ⚔️ Apply Boost!
        float actualScale = 1.5f + (wt.Tier - 1) * 0.25f; 
        float lifetime = 3.0f; // Shortened lifetime

        int projCount = 1;
        float spreadAngle = 0f;

        switch (wt.Type)
        {
            case WeaponType.Heavy:
                projCount = 3;
                spreadAngle = 0.2618f; // ~15°
                break;
            case WeaponType.Plasma:
                actualScale = 1.0f; // Plasma Orb 🔮
                break;
            case WeaponType.Sniper:
                actualScale = 0.3f; // Fast Bolt ⚡
                lifetime = 2.0f;
                break;
            case WeaponType.Shotgun:
                projCount = wt.ProjectileCount > 0 ? wt.ProjectileCount : 5; // 5 pellets 🔫
                spreadAngle = 0.5236f; // ~30° total cone spread
                actualScale = 0.35f;   // Small pellets
                break;
        }

        for (int i = 0; i < projCount; i++)
        {
            Vector3 finalDir = direction;
            if (projCount > 1)
            {
                float offset = (i - (projCount - 1) / 2.0f) * (spreadAngle / (projCount - 1));
                float s = MathF.Sin(offset);
                float c = MathF.Cos(offset);
                finalDir = new Vector3(direction.X * c - direction.Z * s, 0, direction.X * s + direction.Z * c);
                finalDir = Vector3.Normalize(finalDir);
            }

            var projRot = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateLookAt(Vector3.Zero, finalDir, Vector3.UnitY));

            // Reverted to Uniform Sphere (User feedback: "Ugly" bolt) ⚪
            // Safe bet for consistent visuals regardless of rotation.
            _world.Create(
                new Transform(spawnPos) { Scale = new Vector3(actualScale * 0.6f), Rotation = projRot }, 
                new MeshRenderer("sphere") { Color = pColor, ShaderId = "unlit" }, // Bright unlit projectile 🔴
                new RigidBody(BodyType.Kinematic) { InitialVelocity = finalDir * actualSpeed }, 
                new Collider(ColliderType.Sphere, new Vector3(actualScale)), 
                new Projectile(ownerId, ownerEntityId, faction, actualDamage) { Velocity = finalDir * actualSpeed }, 
                new Lifetime(lifetime) 
            );
        }

        if (_audio != null) _audio.PlaySound("fire", volume: 0.4f, position: spawnPos);
        
        // 🔥 MUZZLE FLASH VFX (Enhanced)
        float muzzleScale = actualScale * 2.0f + (projCount > 1 ? 0.5f : 0f); // Bigger flash for shotgun
        _world.Create(
            new Transform(spawnPos) { Scale = new Vector3(muzzleScale) },
            new MeshRenderer("sphere") { Color = new Vector4(1, 0.9f, 0.4f, 1), ShaderId = "unlit" }, // Bright unlit muzzle flash 🔥
            new Particle(Vector3.Zero, new Vector4(1, 0.5f, 0, 0), 0.12f, 0),
            new Lifetime(0.12f)
        );
    }



    public void TriggerManualReset()
    {
        _resetTimer = 0.1f; // Trigger almost immediately
    }

    // 🧬 PERSISTENT EXPERIENCE — Survives death/floor transitions (Roguelite!)
    private static Dictionary<int, Experience> _savedExperience = new();

    public void TriggerReset()
    {
        _roundCount++;
        _resetTimer = -1f;

        Console.WriteLine($"[Game] Resetting Arena for Round {_roundCount}... (Triggered via TriggerReset)");
        
        // 🧬 SAVE PLAYER EXPERIENCE before world clear (Roguelite persistence!)
        var expQuery = new QueryDescription().WithAll<Player, Experience>();
        _world.Query(in expQuery, (ref Player p, ref Experience exp) =>
        {
            _savedExperience[p.PlayerId] = exp;
            Console.WriteLine($"[Roguelite] Saved {p.Name} Level {exp.Level} ({exp.CurrentXP:F0}/{exp.RequiredXP:F0} XP)");
        });

        // Clear all entities in world (Arch specific)
        _world.Clear();
        _gameLogicTime = 0; // Reset Timer 🛡️🔄
        _diamonds.Clear(); // Clear the hoard reference on reset
        _physicsSystem.Clear(); // Reset Bepu Simulation
        _playerEntities.Clear(); // Clear mapping on reset
        
        // Invoke the reset action for the scene
        WorldReset?.Invoke();
        EventBus.Publish(new RoundResetEvent(_roundCount));

        // Refresh matrices for any new cameras created during reset 📸
        _cameraSystem.UpdateMatrices(_window.Size.X, _window.Size.Y);
    }

    public void SpawnAIAgent(int clientId, Shared.Components.AIRole role)
    {
        string name = (clientId == 0) ? "RED" : "BLUE";
        
        // --- 🛡️ HARD GUARD: PREVENT DUPLICATES ---
        bool exists = false;
        var checkQuery = new QueryDescription().WithAll<Player>();
        _world.Query(in checkQuery, (ref Player p) => {
            if (p.Name == name) exists = true;
        });
        
        if (exists) 
        {
            Console.WriteLine($"[Engine] SpawnAIAgent suppressed for {name}: Already exists in World!");
            return;
        }

        Console.WriteLine($"[Engine] REBORN: Spawning AI Agent {name} as {role}...");
        
        // 1. Create Base Entity
        var agent = _world.Create(
            new Shared.Components.Player { 
                Name = name, PlayerId = clientId + 1, Speed = 40.0f, ShootCooldown = 0.5f, LastHealth = 100f,
                // 🛡️ BORDERLANDS SHIELD — absorbs damage before health
                ShieldCurrent = 50f, ShieldMax = 50f, ShieldRechargeRate = 10f, 
                ShieldRechargeDelay = 3f, ShieldBrokenDelay = 5f 
            },
            new Shared.Components.Health(100f),
            new Shared.Components.Transform { 
                Position = new System.Numerics.Vector3(-1000, 2, -1000), // Off-screen initially
                Scale = new System.Numerics.Vector3(2f),
                Rotation = System.Numerics.Quaternion.Identity 
            },
            new Shared.Components.MeshRenderer { 
                MeshId = "cube", 
                ShaderId = "default",
                Color = (clientId == 0) ? new System.Numerics.Vector4(1, 0, 0, 1) : new System.Numerics.Vector4(0, 0.4f, 1, 1) // RED / BLUE
            },
            new Shared.Components.VFXComponent((clientId == 0) ? new System.Numerics.Vector4(1, 0, 0, 1) : new System.Numerics.Vector4(0, 0, 1, 1)),
            new Shared.Components.RigidBody(Shared.Components.BodyType.Dynamic, 2.0f),
            new Shared.Components.Collider(Shared.Components.ColliderType.Box, new System.Numerics.Vector3(2f)),
            new Shared.Components.Faction { Type = FactionType.Player }, // CO-OP: Both players same faction! 🤝
            new Shared.Components.AIBehavior { Aggressiveness = 1.0f, CurrentRole = role }, // ROLE ASSIGNED 🎭
            _savedExperience.TryGetValue(clientId + 1, out var savedExp) 
                ? savedExp : new Shared.Components.Experience(), // 🧬 Restore saved XP or start fresh
            new Shared.Components.WeaponTier(Shared.Components.WeaponType.Standard, 1) // Weapons ALWAYS reset 🔫
        );

        // 2. Add LEGS (AIPath) 🦵
        // This ensures both players can utilize the NavigationSystem for pathfinding.
        _world.Add(agent, new Shared.Components.AIPath(Vector3.Zero));


        RegisterPlayerEntity(clientId, agent);
        ApplySafeSpawn(clientId);

        // 3. Camera Rescue (If Client 0 / Red) 📸
        // Ensure the player can SEE their new body!
        if (clientId == 0)
        {
            var camQuery = new QueryDescription().WithAll<Shared.Components.CameraFollow>();
            Entity firstCam = Entity.Null;
            _world.Query(in camQuery, (Entity e) => {
                if (firstCam == Entity.Null) firstCam = e;
            });
            
            if (firstCam != Entity.Null) {
                ref var cf = ref _world.Get<Shared.Components.CameraFollow>(firstCam);
                cf.Target = agent;
                Console.WriteLine($"[Engine] Camera Retargeted to New Agent {agent.Id}");
            }
        }
    }

    public void SpawnTreasure(int count)
    {
        if (Engine.Services.MapCreator.MapData == null) return;

        float tileSize = Engine.Services.MapCreator.TileSize;
        var roomCenters = Engine.Services.MapCreator.RoomCenters;

        for (int i = 0; i < count; i++)
        {
            int tX = 0, tZ = 0;
            bool foundRoom = false;
            
            // Try to find a random room tile
            for (int attempts = 0; attempts < 300; attempts++)
            {
                tX = _rnd.Next(2, Engine.Services.MapCreator.Width - 2);
                tZ = _rnd.Next(2, Engine.Services.MapCreator.Height - 2);
                if (Engine.Services.MapCreator.MapData[tX, tZ] == 0 && 
                    Engine.Services.MapCreator.IsRoomTile(tX, tZ))
                {
                    foundRoom = true;
                    break;
                }
            }
            
            // Fallback: use a random room center directly
            if (!foundRoom && roomCenters.Count > 0)
            {
                var center = roomCenters[_rnd.Next(roomCenters.Count)];
                tX = (int)(center.X / tileSize);
                tZ = (int)(center.Z / tileSize);
                foundRoom = true;
                Console.WriteLine($"[Treasure] ⚠️ Fallback: using room center ({tX},{tZ})");
            }

            float terrainH = Engine.Services.MapCreator.Heights?[tX, tZ] ?? 0;
            Vector3 pos = new Vector3(tX * tileSize, terrainH + 1.5f, tZ * tileSize);
            
            // If there's only one, make it a MASSIVE objective
            Vector3 scale = new Vector3(tileSize * 0.75f);
            if (count == 1)
            {
                scale = new Vector3(3.0f);
                pos.Y = 5.0f;
            }

            var diamond = _world.Create(
                new Shared.Components.Transform(pos) { Scale = scale },
                new Shared.Components.MeshRenderer { 
                    MeshId = "cube", 
                    ShaderId = "default",
                    Color = new Vector4(0.0f, 1.0f, 1.0f, 1.0f) // Cyan 💎
                },
                new Shared.Components.Floating(pos.Y, 0.4f, 2.0f, 1.5f),
                new Shared.Components.Diamond { Value = count == 1 ? 100 : 10 }
            );

            _diamonds.Add(diamond);
            bool isRoom = Engine.Services.MapCreator.IsRoomTile(tX, tZ);
            Console.WriteLine($"[Treasure] 💎 Diamond at ({tX},{tZ}) Room={isRoom} RoomCenters={roomCenters.Count}");
        }
        Console.WriteLine($"[Game] Spawned {count} diamond(s)! 💎 Objective initialized.");
    }

    public void SpawnHealthPack(int count)
    {
        if (Engine.Services.MapCreator.MapData == null) return;
        float tileSize = Engine.Services.MapCreator.TileSize;

        for (int i = 0; i < count; i++)
        {
            Vector3 pos = Engine.Services.MapCreator.FindRandomEmptyWorldSpot(
                1, Engine.Services.MapCreator.Width - 1);
            
            // Height already handled by MapCreator.FindRandomEmptyWorldSpot 🏔️

            _world.Create(
                new Shared.Components.Transform(pos) { Scale = new Vector3(1.5f) },
                new Shared.Components.MeshRenderer { MeshId = "cube", Color = new Vector4(0.0f, 0.4f, 1.0f, 1.0f) }, // Blue 🩹
                new Shared.Components.HealthPack(25.0f, 15.0f),
                new Shared.Components.Floating(pos.Y, 0.3f, 2.5f, 1.2f)
            );
        }
        Console.WriteLine($"[Game] Spawned {count} Health Pack(s)!");
    }

    public void SpawnAmmoPack(int count)
    {
        if (Engine.Services.MapCreator.MapData == null) return;
        float tileSize = Engine.Services.MapCreator.TileSize;

        for (int i = 0; i < count; i++)
        {
            Vector3 pos = Engine.Services.MapCreator.FindRandomEmptyWorldSpot(
                1, Engine.Services.MapCreator.Width - 1);

            // Height already handled by MapCreator.FindRandomEmptyWorldSpot 🏔️

            _world.Create(
                new Shared.Components.Transform(pos) { Scale = new Vector3(1.5f) },
                new Shared.Components.MeshRenderer { MeshId = "cube", Color = new Vector4(1, 1, 0, 1) }, // Yellow ⚡ (SUPER AMMO)
                new Shared.Components.AmmoPack(20, 15.0f),
                new Shared.Components.Floating(pos.Y, 0.3f, 3.0f, 1.5f)
            );
        }
        Console.WriteLine($"[Game] Spawned {count} Ammo Pack(s)!");
    }


    public void ApplySafeSpawn(int clientId)
    {
        if (Engine.Services.MapCreator.MapData == null) return;
        if (!_playerEntities.TryGetValue(clientId, out var entity)) return;

        int w = Engine.Services.MapCreator.Width;
        int h = Engine.Services.MapCreator.Height;
        float tileSize = Engine.Services.MapCreator.TileSize;
        var map = Engine.Services.MapCreator.MapData;

        // Use Quadrants: Client 0 (Left), Client 1 (Right) + RANDOMIZED
        int startX = (clientId == 0) ? 1 : w / 2;
        int endX = (clientId == 0) ? w / 2 : w - 3;
        
        // Phase 6: Sync with MapCreator pre-calculated spots
        Vector3 safeSpawn = (clientId == 0) ? Engine.Services.MapCreator.P1Start : Engine.Services.MapCreator.P2Start;
        
        // If pre-calculated spot is zero, find a random empty spot
        if (safeSpawn == Vector3.Zero)
            safeSpawn = Engine.Services.MapCreator.FindRandomEmptyWorldSpot(startX, endX);

        // Emergency Fallback
        if (safeSpawn == Vector3.Zero)
        {
            Console.WriteLine($"[Engine] WARNING: Could not find safe spawn for Client {clientId}. dropping at (50,5,50)");
            safeSpawn = new Vector3(50, 5, 50);
        }
            
        // --- SPAWN JITTER 🎲✨ ---
        // Prevent agents from spawning exactly on the same spot, which causes physics explosions.
        float jitter = (Random.Shared.NextSingle() - 0.5f) * 1.5f;
        safeSpawn.X += jitter;
        safeSpawn.Z += jitter;
        safeSpawn.Y = 2.0f; // Floor level (Stay on 1 axis) 🛡️

        // Track for Debug
        if (clientId == 0) _p1Start = safeSpawn;
        else _p2Start = safeSpawn;

        ref var t = ref _world.Get<Shared.Components.Transform>(entity);
        t.Position = safeSpawn;
        
        if (_world.Has<Shared.Components.RigidBody>(entity))
        {
            var rb = _world.Get<Shared.Components.RigidBody>(entity);
            _physicsSystem.SetPose(rb.Handle, t.Position, t.Rotation);
            _physicsSystem.SetLinearVelocity(rb.Handle, Vector3.Zero);
            _physicsSystem.SetAngularVelocity(rb.Handle, Vector3.Zero);
        }
        
        Console.WriteLine($"[Game] RADAR-SCAN COMPLETE: Client {clientId} (AI) spawned safely at {safeSpawn} (Scan-Verified Clear Area)");
    }

    public void RetargetCamera(int clientId)
    {
        if (!_playerEntities.TryGetValue(clientId, out var targetEnt)) return;
        
        var query = new QueryDescription().WithAll<Camera, Transform, CameraFollow>();
        _world.Query(in query, (Entity e, ref CameraFollow follow) =>
        {
            follow.Target = targetEnt;
            Console.WriteLine($"[Engine] Camera Retargeted to Client {clientId} (Agent {targetEnt.Id})");
        });
    }

    private System.Numerics.Vector3 QuaternionToEuler(System.Numerics.Quaternion q)
    {
        // Simple conversion for AI perceived rotation
        float pitch = (float)Math.Atan2(2 * (q.Y * q.Z + q.W * q.X), q.W * q.W - q.X * q.X - q.Y * q.Y + q.Z * q.Z);
        float yaw = (float)Math.Asin(-2 * (q.X * q.Z - q.W * q.Y));
        float roll = (float)Math.Atan2(2 * (q.X * q.Y + q.W * q.Z), q.W * q.W + q.X * q.X - q.Y * q.Y - q.Z * q.Z);
        return new System.Numerics.Vector3(pitch, yaw, roll);
    }

    public void AddScore(int amount)
    {
        _score += amount;
    }

    public void Dispose()
    {
        _window?.Dispose();
    }







    public void RetargetCameraToEntity(Entity e)
    {
        var camQuery = new QueryDescription().WithAll<CameraFollow>();
        _world.Query(in camQuery, (ref CameraFollow cf) => { cf.Target = e; });
    }
}
