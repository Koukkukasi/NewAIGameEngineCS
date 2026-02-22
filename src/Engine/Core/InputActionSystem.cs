// ═══════════════════════════════════════════════════════════════
// Input Action System — Phase 44
// Rebindable input actions decoupled from raw key/mouse codes
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Silk.NET.Input;

namespace Engine.Core;

// ─────────────────────────────────────────────────
// Input Action Definition
// ─────────────────────────────────────────────────

public class InputAction
{
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public InputActionType Type { get; set; } = InputActionType.Button;
    public List<InputBinding> Bindings { get; set; } = new();
}

public enum InputActionType { Button, Axis, Vector2D }

// ─────────────────────────────────────────────────
// Input Binding
// ─────────────────────────────────────────────────

public class InputBinding
{
    public InputSource Source { get; set; } = InputSource.Keyboard;
    public Key Key { get; set; } = Key.Unknown;
    public MouseButton MouseButton { get; set; } = MouseButton.Left;
    public int GamepadButton { get; set; } = 0;
    public int GamepadAxis { get; set; } = 0;
    public float AxisScale { get; set; } = 1f;     // For inverting or scaling
    public bool RequireShift { get; set; } = false;
    public bool RequireCtrl { get; set; } = false;
    public bool RequireAlt { get; set; } = false;

    public InputBinding() { }
    public InputBinding(Key key) { Source = InputSource.Keyboard; Key = key; }
    public InputBinding(MouseButton button) { Source = InputSource.Mouse; MouseButton = button; }
}

public enum InputSource { Keyboard, Mouse, MouseAxis, Gamepad, GamepadAxis }

// ─────────────────────────────────────────────────
// Input Map — Context-based binding set
// ─────────────────────────────────────────────────

public class InputMap
{
    public string Name { get; set; } = "";
    public Dictionary<string, InputAction> Actions { get; set; } = new();
    public bool IsActive { get; set; } = true;
    public int Priority { get; set; } = 0;  // Higher = checked first

    public InputAction? GetAction(string name)
    {
        return Actions.TryGetValue(name, out var action) ? action : null;
    }

    public void AddAction(InputAction action)
    {
        Actions[action.Name] = action;
    }
}

// ─────────────────────────────────────────────────
// Input Action System
// ─────────────────────────────────────────────────

public class InputActionSystem
{
    private readonly List<InputMap> _maps = new();
    private readonly Dictionary<string, bool> _currentState = new();
    private readonly Dictionary<string, bool> _previousState = new();
    private readonly Dictionary<string, float> _axisValues = new();
    private IKeyboard? _keyboard;
    private IMouse? _mouse;

    public static InputActionSystem Instance { get; } = new();

    public void Initialize(IKeyboard keyboard, IMouse mouse)
    {
        _keyboard = keyboard;
        _mouse = mouse;
        RegisterDefaultMaps();
        Console.WriteLine($"[INPUT] Action system initialized — {_maps.Sum(m => m.Actions.Count)} actions across {_maps.Count} maps");
    }

    private void RegisterDefaultMaps()
    {
        // ─── Gameplay Map ───
        var gameplay = new InputMap { Name = "gameplay", Priority = 0 };

        // Movement
        gameplay.AddAction(new InputAction { Name = "move_forward", DisplayName = "Move Forward", Bindings = { new(Key.W), new(Key.Up) } });
        gameplay.AddAction(new InputAction { Name = "move_backward", DisplayName = "Move Backward", Bindings = { new(Key.S), new(Key.Down) } });
        gameplay.AddAction(new InputAction { Name = "turn_left", DisplayName = "Turn Left", Bindings = { new(Key.A), new(Key.Left) } });
        gameplay.AddAction(new InputAction { Name = "turn_right", DisplayName = "Turn Right", Bindings = { new(Key.D), new(Key.Right) } });
        gameplay.AddAction(new InputAction { Name = "sprint", DisplayName = "Sprint", Bindings = { new(Key.ShiftLeft) } });

        // Combat
        gameplay.AddAction(new InputAction { Name = "fire", DisplayName = "Fire", Bindings = { new(Key.Space), new(MouseButton.Left) } });
        gameplay.AddAction(new InputAction { Name = "alt_fire", DisplayName = "Alt Fire", Bindings = { new(MouseButton.Right) } });
        gameplay.AddAction(new InputAction { Name = "reload", DisplayName = "Reload", Bindings = { new(Key.R) } });
        gameplay.AddAction(new InputAction { Name = "next_weapon", DisplayName = "Next Weapon", Bindings = { new(Key.Q) } });

        // Camera
        gameplay.AddAction(new InputAction { Name = "zoom_in", DisplayName = "Zoom In", Bindings = { new(Key.Equal) } });
        gameplay.AddAction(new InputAction { Name = "zoom_out", DisplayName = "Zoom Out", Bindings = { new(Key.Minus) } });
        gameplay.AddAction(new InputAction { Name = "rotate_camera", DisplayName = "Rotate Camera", Bindings = { new(MouseButton.Middle) } });

        // Selection
        gameplay.AddAction(new InputAction { Name = "select", DisplayName = "Select", Bindings = { new(MouseButton.Left) } });
        gameplay.AddAction(new InputAction { Name = "cycle_unit", DisplayName = "Cycle Unit", Bindings = { new(Key.Tab) } });
        gameplay.AddAction(new InputAction { Name = "select_all", DisplayName = "Select All", Bindings = { new(Key.A) { RequireCtrl = true } } });

        RegisterMap(gameplay);

        // ─── Editor Map ───
        var editor = new InputMap { Name = "editor", Priority = 10, IsActive = false };

        editor.AddAction(new InputAction { Name = "place", DisplayName = "Place", Bindings = { new(MouseButton.Left) } });
        editor.AddAction(new InputAction { Name = "delete", DisplayName = "Delete", Bindings = { new(Key.Delete), new(Key.X) } });
        editor.AddAction(new InputAction { Name = "undo", DisplayName = "Undo", Bindings = { new(Key.Z) { RequireCtrl = true } } });
        editor.AddAction(new InputAction { Name = "redo", DisplayName = "Redo", Bindings = { new(Key.Y) { RequireCtrl = true } } });
        editor.AddAction(new InputAction { Name = "save", DisplayName = "Save", Bindings = { new(Key.S) { RequireCtrl = true } } });
        editor.AddAction(new InputAction { Name = "move_tool", DisplayName = "Move Tool", Bindings = { new(Key.G) } });
        editor.AddAction(new InputAction { Name = "rotate_tool", DisplayName = "Rotate Tool", Bindings = { new(Key.R) } });
        editor.AddAction(new InputAction { Name = "scale_tool", DisplayName = "Scale Tool", Bindings = { new(Key.S) } });
        editor.AddAction(new InputAction { Name = "duplicate", DisplayName = "Duplicate", Bindings = { new(Key.D) { RequireCtrl = true } } });

        RegisterMap(editor);

        // ─── Menu Map ───
        var menu = new InputMap { Name = "menu", Priority = 20, IsActive = false };

        menu.AddAction(new InputAction { Name = "confirm", DisplayName = "Confirm", Bindings = { new(Key.Enter), new(Key.Space) } });
        menu.AddAction(new InputAction { Name = "cancel", DisplayName = "Cancel", Bindings = { new(Key.Escape) } });
        menu.AddAction(new InputAction { Name = "navigate_up", DisplayName = "Up", Bindings = { new(Key.W), new(Key.Up) } });
        menu.AddAction(new InputAction { Name = "navigate_down", DisplayName = "Down", Bindings = { new(Key.S), new(Key.Down) } });

        RegisterMap(menu);

        // ─── Debug Map ───
        var debug = new InputMap { Name = "debug", Priority = 100 };

        debug.AddAction(new InputAction { Name = "toggle_debug", DisplayName = "Debug", Bindings = { new(Key.F1) } });
        debug.AddAction(new InputAction { Name = "toggle_wireframe", DisplayName = "Wireframe", Bindings = { new(Key.F2) } });
        debug.AddAction(new InputAction { Name = "toggle_inspector", DisplayName = "Inspector", Bindings = { new(Key.F3) } });
        debug.AddAction(new InputAction { Name = "toggle_console", DisplayName = "Console", Bindings = { new(Key.GraveAccent) } });
        debug.AddAction(new InputAction { Name = "toggle_editor", DisplayName = "Editor", Bindings = { new(Key.F5) } });
        debug.AddAction(new InputAction { Name = "screenshot", DisplayName = "Screenshot", Bindings = { new(Key.F12) } });
        debug.AddAction(new InputAction { Name = "pause", DisplayName = "Pause", Bindings = { new(Key.P) } });
        debug.AddAction(new InputAction { Name = "step_frame", DisplayName = "Step Frame", Bindings = { new(Key.Period) } });

        RegisterMap(debug);
    }

    // ─── Map Management ───

    public void RegisterMap(InputMap map) { _maps.Add(map); _maps.Sort((a, b) => b.Priority.CompareTo(a.Priority)); }
    public void ActivateMap(string name) { var m = _maps.Find(m => m.Name == name); if (m != null) m.IsActive = true; }
    public void DeactivateMap(string name) { var m = _maps.Find(m => m.Name == name); if (m != null) m.IsActive = false; }

    // ─── Query ───

    public bool IsPressed(string actionName)
    {
        return _currentState.TryGetValue(actionName, out var cur) && cur &&
               (!_previousState.TryGetValue(actionName, out var prev) || !prev);
    }

    public bool IsHeld(string actionName)
    {
        return _currentState.TryGetValue(actionName, out var v) && v;
    }

    public bool WasReleased(string actionName)
    {
        return (!_currentState.TryGetValue(actionName, out var cur) || !cur) &&
               _previousState.TryGetValue(actionName, out var prev) && prev;
    }

    public float GetAxis(string positiveAction, string negativeAction)
    {
        float val = 0;
        if (IsHeld(positiveAction)) val += 1f;
        if (IsHeld(negativeAction)) val -= 1f;
        return val;
    }

    public Vector2 GetVector2D(string upAction, string downAction, string leftAction, string rightAction)
    {
        return new Vector2(GetAxis(rightAction, leftAction), GetAxis(upAction, downAction));
    }

    // ─── Update ───

    public void Update()
    {
        if (_keyboard == null) return;

        // Save previous state
        foreach (var kvp in _currentState)
            _previousState[kvp.Key] = kvp.Value;

        // Check modifier keys
        bool shift = _keyboard.IsKeyPressed(Key.ShiftLeft) || _keyboard.IsKeyPressed(Key.ShiftRight);
        bool ctrl = _keyboard.IsKeyPressed(Key.ControlLeft) || _keyboard.IsKeyPressed(Key.ControlRight);
        bool alt = _keyboard.IsKeyPressed(Key.AltLeft) || _keyboard.IsKeyPressed(Key.AltRight);

        // Evaluate all active maps (highest priority first)
        foreach (var map in _maps)
        {
            if (!map.IsActive) continue;

            foreach (var (name, action) in map.Actions)
            {
                bool active = false;
                foreach (var binding in action.Bindings)
                {
                    // Check modifier requirements
                    if (binding.RequireShift && !shift) continue;
                    if (binding.RequireCtrl && !ctrl) continue;
                    if (binding.RequireAlt && !alt) continue;

                    active = binding.Source switch
                    {
                        InputSource.Keyboard => _keyboard.IsKeyPressed(binding.Key),
                        InputSource.Mouse => _mouse?.IsButtonPressed(binding.MouseButton) ?? false,
                        _ => false
                    };

                    if (active) break;
                }
                _currentState[name] = active;
            }
        }
    }

    // ─── Config Persistence ───

    public void SaveBindings(string path)
    {
        var data = new Dictionary<string, List<InputBindingData>>();
        foreach (var map in _maps)
        {
            foreach (var (name, action) in map.Actions)
            {
                data[$"{map.Name}.{name}"] = action.Bindings.Select(b => new InputBindingData
                {
                    Source = b.Source.ToString(),
                    Key = b.Key.ToString(),
                    MouseButton = b.MouseButton.ToString(),
                    RequireShift = b.RequireShift,
                    RequireCtrl = b.RequireCtrl,
                    RequireAlt = b.RequireAlt,
                }).ToList();
            }
        }
        File.WriteAllText(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void LoadBindings(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            var json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<Dictionary<string, List<InputBindingData>>>(json);
            if (data == null) return;

            foreach (var (fullName, bindings) in data)
            {
                var parts = fullName.Split('.');
                if (parts.Length != 2) continue;
                var map = _maps.Find(m => m.Name == parts[0]);
                var action = map?.GetAction(parts[1]);
                if (action == null) continue;

                action.Bindings.Clear();
                foreach (var b in bindings)
                {
                    var binding = new InputBinding
                    {
                        Source = Enum.TryParse<InputSource>(b.Source, out var src) ? src : InputSource.Keyboard,
                        Key = Enum.TryParse<Key>(b.Key, out var key) ? key : Key.Unknown,
                        MouseButton = Enum.TryParse<MouseButton>(b.MouseButton, out var mb) ? mb : Silk.NET.Input.MouseButton.Left,
                        RequireShift = b.RequireShift,
                        RequireCtrl = b.RequireCtrl,
                        RequireAlt = b.RequireAlt,
                    };
                    action.Bindings.Add(binding);
                }
            }
            Console.WriteLine($"[INPUT] Loaded bindings from {path}");
        }
        catch (Exception ex) { Console.WriteLine($"[INPUT] Binding load error: {ex.Message}"); }
    }

    public IReadOnlyList<InputMap> GetMaps() => _maps;
    public int ActionCount => _maps.Sum(m => m.Actions.Count);
}

public class InputBindingData
{
    public string Source { get; set; } = "";
    public string Key { get; set; } = "";
    public string MouseButton { get; set; } = "";
    public bool RequireShift { get; set; }
    public bool RequireCtrl { get; set; }
    public bool RequireAlt { get; set; }
}
