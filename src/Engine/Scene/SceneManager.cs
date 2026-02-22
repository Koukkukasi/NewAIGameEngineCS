// ═══════════════════════════════════════════════════════════════
// Scene Manager — Phase 55
// Scene lifecycle, transitions, and loading screens
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using Arch.Core;

namespace Engine.Scene;

// ─────────────────────────────────────────────────
// Scene State
// ─────────────────────────────────────────────────

public enum SceneState
{
    Unloaded,
    Loading,
    Active,
    Paused,
    Unloading,
}

// ─────────────────────────────────────────────────
// Transition Effect
// ─────────────────────────────────────────────────

public enum TransitionType
{
    None,
    FadeToBlack,
    Crossfade,
    SlideLeft,
    SlideRight,
    SlideUp,
}

public class TransitionConfig
{
    public TransitionType Type { get; set; } = TransitionType.FadeToBlack;
    public float Duration { get; set; } = 0.5f;
    public Vector4 FadeColor { get; set; } = new(0, 0, 0, 1);
}

// ─────────────────────────────────────────────────
// GameScene Base Class
// ─────────────────────────────────────────────────

public abstract class GameScene
{
    public string Name { get; set; } = "";
    public SceneState State { get; set; } = SceneState.Unloaded;
    public World? World { get; set; }
    public float LoadProgress { get; set; } = 0f;

    /// <summary>Called when scene starts loading. Set up world, entities, resources.</summary>
    public virtual Task OnLoad() { return Task.CompletedTask; }

    /// <summary>Called when scene becomes active (after load + transition).</summary>
    public virtual void OnActivate() { }

    /// <summary>Called every frame while scene is active.</summary>
    public virtual void OnUpdate(float dt) { }

    /// <summary>Called every frame for rendering.</summary>
    public virtual void OnRender() { }

    /// <summary>Called when scene is being unloaded. Clean up resources.</summary>
    public virtual void OnUnload() { }

    /// <summary>Called when scene is paused (pushed behind another scene).</summary>
    public virtual void OnPause() { }

    /// <summary>Called when scene resumes from pause.</summary>
    public virtual void OnResume() { }
}

// ─────────────────────────────────────────────────
// Scene Manager
// ─────────────────────────────────────────────────

public class SceneManager
{
    private readonly Dictionary<string, Func<GameScene>> _registry = new();
    private readonly Stack<GameScene> _sceneStack = new();
    private GameScene? _activeScene;
    private GameScene? _nextScene;
    private TransitionConfig _transition = new();
    private float _transitionTimer = 0f;
    private bool _isTransitioning = false;
    private TransitionPhase _transitionPhase = TransitionPhase.None;

    // Loading screen
    private Action<float, string>? _loadingScreenCallback;
    private string _loadingMessage = "Loading...";

    // DontDestroyOnLoad entities
    private readonly List<Entity> _persistentEntities = new();

    public static SceneManager Instance { get; } = new();

    public GameScene? ActiveScene => _activeScene;
    public bool IsTransitioning => _isTransitioning;
    public float TransitionProgress => _transition.Duration > 0 ? _transitionTimer / _transition.Duration : 0;
    public int StackDepth => _sceneStack.Count;

    private enum TransitionPhase { None, FadeOut, Loading, FadeIn }

    // ─── Scene Registration ───

    /// <summary>Register a scene by name.</summary>
    public void RegisterScene<T>(string name) where T : GameScene, new()
    {
        _registry[name] = () => new T();
        Console.WriteLine($"[SCENE] Registered scene: {name}");
    }

    /// <summary>Register a scene with a factory function.</summary>
    public void RegisterScene(string name, Func<GameScene> factory)
    {
        _registry[name] = factory;
    }

    // ─── Scene Loading ───

    /// <summary>Load a scene by name with optional transition.</summary>
    public async Task LoadScene(string name, TransitionConfig? transition = null)
    {
        if (!_registry.TryGetValue(name, out var factory))
        {
            Console.WriteLine($"[SCENE] Scene '{name}' not found in registry");
            return;
        }

        _transition = transition ?? new TransitionConfig();
        _nextScene = factory();
        _nextScene.Name = name;

        if (_transition.Type != TransitionType.None)
        {
            // Start fade-out
            _isTransitioning = true;
            _transitionPhase = TransitionPhase.FadeOut;
            _transitionTimer = 0;
        }
        else
        {
            // Immediate load
            await SwitchScene();
        }
    }

    /// <summary>Load a scene immediately without transition.</summary>
    public async Task LoadSceneImmediate(string name)
    {
        await LoadScene(name, new TransitionConfig { Type = TransitionType.None });
    }

    private async Task SwitchScene()
    {
        // Unload current
        if (_activeScene != null)
        {
            _activeScene.State = SceneState.Unloading;
            _activeScene.OnUnload();
            _activeScene.State = SceneState.Unloaded;
            Console.WriteLine($"[SCENE] Unloaded: {_activeScene.Name}");
        }

        // Load next
        if (_nextScene != null)
        {
            _nextScene.State = SceneState.Loading;
            _loadingMessage = $"Loading {_nextScene.Name}...";
            await _nextScene.OnLoad();
            _nextScene.State = SceneState.Active;
            _activeScene = _nextScene;
            _activeScene.OnActivate();
            _nextScene = null;
            Console.WriteLine($"[SCENE] Loaded: {_activeScene.Name}");
        }
    }

    // ─── Scene Stack (Overlay Scenes) ───

    /// <summary>Push a scene on top of the current (for menus, pause, dialogs).</summary>
    public async Task PushScene(string name, TransitionConfig? transition = null)
    {
        if (!_registry.TryGetValue(name, out var factory))
        {
            Console.WriteLine($"[SCENE] Scene '{name}' not found in registry");
            return;
        }

        // Pause current
        if (_activeScene != null)
        {
            _activeScene.OnPause();
            _activeScene.State = SceneState.Paused;
            _sceneStack.Push(_activeScene);
        }

        // Load overlay scene
        var overlayScene = factory();
        overlayScene.Name = name;
        overlayScene.State = SceneState.Loading;
        await overlayScene.OnLoad();
        overlayScene.State = SceneState.Active;
        overlayScene.OnActivate();
        _activeScene = overlayScene;
        Console.WriteLine($"[SCENE] Pushed scene: {name} (stack depth: {_sceneStack.Count})");
    }

    /// <summary>Pop the top scene, resuming the one beneath.</summary>
    public void PopScene()
    {
        if (_sceneStack.Count == 0)
        {
            Console.WriteLine("[SCENE] Cannot pop, stack is empty");
            return;
        }

        // Unload top
        _activeScene?.OnUnload();

        // Resume previous
        _activeScene = _sceneStack.Pop();
        _activeScene.OnResume();
        _activeScene.State = SceneState.Active;
        Console.WriteLine($"[SCENE] Popped to: {_activeScene.Name} (stack depth: {_sceneStack.Count})");
    }

    // ─── DontDestroyOnLoad ───

    /// <summary>Mark an entity to persist across scene loads.</summary>
    public void MarkPersistent(Entity entity)
    {
        if (!_persistentEntities.Contains(entity))
            _persistentEntities.Add(entity);
    }

    /// <summary>Unmark a persistent entity.</summary>
    public void UnmarkPersistent(Entity entity)
    {
        _persistentEntities.Remove(entity);
    }

    public IReadOnlyList<Entity> PersistentEntities => _persistentEntities;

    // ─── Loading Screen ───

    /// <summary>Set a callback for rendering the loading screen.</summary>
    public void SetLoadingScreen(Action<float, string> callback)
    {
        _loadingScreenCallback = callback;
    }

    // ─── Update (handles transitions) ───

    public void Update(float dt)
    {
        if (_isTransitioning)
        {
            _transitionTimer += dt;

            switch (_transitionPhase)
            {
                case TransitionPhase.FadeOut:
                    if (_transitionTimer >= _transition.Duration)
                    {
                        _transitionPhase = TransitionPhase.Loading;
                        _transitionTimer = 0;
                        _ = SwitchSceneAsync();
                    }
                    break;

                case TransitionPhase.Loading:
                    _loadingScreenCallback?.Invoke(_nextScene?.LoadProgress ?? 1f, _loadingMessage);
                    break;

                case TransitionPhase.FadeIn:
                    if (_transitionTimer >= _transition.Duration)
                    {
                        _isTransitioning = false;
                        _transitionPhase = TransitionPhase.None;
                        _transitionTimer = 0;
                    }
                    break;
            }
        }

        _activeScene?.OnUpdate(dt);
    }

    private async Task SwitchSceneAsync()
    {
        await SwitchScene();
        _transitionPhase = TransitionPhase.FadeIn;
        _transitionTimer = 0;
    }

    // ─── Render (handles transition overlay) ───

    public void Render(Action<Vector2, Vector2, Vector4>? drawRect = null, float screenWidth = 0, float screenHeight = 0)
    {
        _activeScene?.OnRender();

        // Transition overlay
        if (_isTransitioning && drawRect != null && _transition.Type != TransitionType.None)
        {
            float t = _transition.Duration > 0 ? Math.Clamp(_transitionTimer / _transition.Duration, 0, 1) : 1;
            float alpha;

            switch (_transitionPhase)
            {
                case TransitionPhase.FadeOut:
                    alpha = t; // 0 → 1
                    break;
                case TransitionPhase.FadeIn:
                    alpha = 1f - t; // 1 → 0
                    break;
                default:
                    alpha = 1f;
                    break;
            }

            switch (_transition.Type)
            {
                case TransitionType.FadeToBlack:
                    var col = _transition.FadeColor;
                    col.W = alpha;
                    drawRect(Vector2.Zero, new Vector2(screenWidth, screenHeight), col);
                    break;

                case TransitionType.SlideLeft:
                    float slideX = alpha * screenWidth;
                    drawRect(new Vector2(screenWidth - slideX, 0), new Vector2(slideX, screenHeight), _transition.FadeColor);
                    break;

                case TransitionType.SlideRight:
                    float slideXR = alpha * screenWidth;
                    drawRect(new Vector2(0, 0), new Vector2(slideXR, screenHeight), _transition.FadeColor);
                    break;

                case TransitionType.SlideUp:
                    float slideY = alpha * screenHeight;
                    drawRect(new Vector2(0, screenHeight - slideY), new Vector2(screenWidth, slideY), _transition.FadeColor);
                    break;
            }
        }
    }

    /// <summary>Get list of registered scene names.</summary>
    public IReadOnlyCollection<string> RegisteredScenes => _registry.Keys;
}
