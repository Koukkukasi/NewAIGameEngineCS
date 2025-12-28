using Silk.NET.Windowing;
using Silk.NET.Input;
using Silk.NET.Maths;
using Engine.Rendering;
using Engine.Networking;

namespace Engine;

public class GameEngine : IDisposable
{
    private IWindow _window;
    public IWindow Window => _window;

    private IRenderer? _renderer;
    public NetworkManager? ClientNetwork { get; private set; }

    // ECS
    private Arch.Core.World _world;
    public Arch.Core.World World => _world;
    private Engine.ECS.Systems.PhysicsSystem _physicsSystem = null!;
    private Engine.ECS.Systems.CameraSystem _cameraSystem = null!;
    private Engine.ECS.Systems.RenderSystem _renderSystem = null!;
    private Engine.Services.GeminiLiveService _geminiLive = null!;

    public Engine.Services.GeminiLiveService GeminiLive => _geminiLive;
    public Engine.ECS.Systems.CameraSystem CameraSystem => _cameraSystem;
    public Engine.ECS.Systems.RenderSystem RenderSystem => _renderSystem;
    public Engine.ECS.Systems.PhysicsSystem PhysicsSystem => _physicsSystem;
    
    private List<Engine.ECS.Systems.ISystem> _systems = new();
    public List<Engine.ECS.Systems.ISystem> Systems => _systems;

    public event Action<double>? OnUpdate;
    public event Action<double>? OnRender;
    public event Action? OnLoad;

    public GameEngine(string title, int width, int height)
    {
        var options = WindowOptions.Default;
        options.Size = new Vector2D<int>(width, height);
        options.Title = title;
        _window = Silk.NET.Windowing.Window.Create(options);
        
        _window.Load += OnWindowLoad;
        _window.Update += OnWindowUpdate;
        _window.Render += OnWindowRender;
        _window.Resize += OnWindowResize;
        _window.Closing += OnWindowClosing;
        
        _window.Closing += OnWindowClosing;
        
        // _window.Initialize(); // Initialize to get Input Context
    }

    private IInputContext? _input;
    public IInputContext InputContext => _input ?? throw new InvalidOperationException("Input not initialized");

    public void Run()
    {
        _window.Run();
    }

    private void OnWindowLoad()
    {
        _input = _window.CreateInput();
        
        // Initialize Renderer
        _renderer = new OpenGLRenderer(_window);
        _renderer.Initialize();
        
        // Initialize ECS
        _world = Arch.Core.World.Create();
        _cameraSystem = new Engine.ECS.Systems.CameraSystem(_world);
        _renderSystem = new Engine.ECS.Systems.RenderSystem(_world, _renderer);
        _physicsSystem = new Engine.ECS.Systems.PhysicsSystem(_world);
        
        // Note: Systems will be added to _systems list in Program.cs/OnLoad for better visibility
        _systems.Clear();
        _systems.Add(_physicsSystem);
        _systems.Add(_cameraSystem); 
        
        // Initialize AI Service
        _geminiLive = new Engine.Services.GeminiLiveService(_world);
        
        // Initialize Network (Client Mode)
        ClientNetwork = new Engine.Networking.NetworkManager(isServer: false); 
        
        OnLoad?.Invoke();
    }

    private void OnWindowUpdate(double delta)
    {
        float dt = (float)delta;
        ClientNetwork?.Poll();
        
        // Process AI Generation Queue
        lock (Engine.Services.GeminiLiveService.MainThreadActions)
        {
            while (Engine.Services.GeminiLiveService.MainThreadActions.Count > 0)
            {
                Engine.Services.GeminiLiveService.MainThreadActions.Dequeue().Invoke();
            }
        }

        // Quick Spawn Shortcuts (No Console Required!)
        if (_input != null && _input.Keyboards.Count > 0)
        {
            var keyboard = _input.Keyboards[0];
            
            // 1 = RED HEXAGONAL PILLAR
            if (keyboard.IsKeyPressed(Key.Number1))
            {
                Console.WriteLine("\n[Brain] INTENT DETECTED: CREATE_OBJECT");
                Console.WriteLine("[Brain] Parameters: \"tall, red, hexagonal pillar\"");
                Console.WriteLine("[Brain] Dispatching Order to Factory...");
                _geminiLive.GenerateFromPrompt("tall red hexagonal pillar");
            }
            
            // 2 = BLUE SPIKE
            if (keyboard.IsKeyPressed(Key.Number2))
            {
                Console.WriteLine("\n[Brain] INTENT DETECTED: CREATE_OBJECT");
                Console.WriteLine("[Brain] Parameters: \"sharp blue spike\"");
                Console.WriteLine("[Brain] Dispatching Order to Factory...");
                _geminiLive.GenerateFromPrompt("sharp blue spike");
            }
            
            // 3 = GREEN SPHERE
            if (keyboard.IsKeyPressed(Key.Number3))
            {
                Console.WriteLine("\n[Brain] INTENT DETECTED: CREATE_OBJECT");
                Console.WriteLine("[Brain] Parameters: \"green sphere\"");
                Console.WriteLine("[Brain] Dispatching Order to Factory...");
                _geminiLive.GenerateFromPrompt("green sphere");
            }
        }

        // Update all registered systems
        foreach (var system in _systems)
        {
            if (system is Engine.ECS.Systems.RenderSystem) continue;
            system.Update(dt);
        }
        
        OnUpdate?.Invoke(delta);
        
        // Camera Update (NOW AFTER LOGIC)
        float aspectRatio = (float)_window.Size.X / _window.Size.Y;
        _cameraSystem.UpdateMatrices(aspectRatio);
    }

    private void OnWindowRender(double delta)
    {
        // Clear
        _renderer?.Clear(new System.Numerics.Vector4(0.1f, 0.12f, 0.15f, 1.0f));
        
        if (_renderer != null)
        {
            // Render ECS
            _renderSystem.Update((float)delta);
            
            OnRender?.Invoke(delta);
            
            _renderer.End();
        }
    }

    private void OnWindowResize(Vector2D<int> size)
    {
        _renderer?.OnResize(size);
    }

    private void OnWindowClosing()
    {
        _renderer?.Dispose();
    }

    public void Dispose()
    {
        _window?.Dispose();
    }
}
