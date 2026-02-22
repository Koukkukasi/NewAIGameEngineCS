using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using Engine.Rendering;
using System.Numerics;

namespace Engine.ECS.Systems;

public class InputVisualizerSystem : ISystem
{
    private World _world;
    private IInputContext _input;
    private IRenderer _renderer;
    
    public InputVisualizerSystem(World world, IInputContext input, IRenderer renderer)
    {
        _world = world;
        _input = input;
        _renderer = renderer;
    }

    public void Update(float dt)
    {
        // No logic needed in Update for now
    }

    public void Render() // Call this after Scene Render
    {
        if (_input.Keyboards.Count == 0) return;
        var kb = _input.Keyboards[0];

        // UI Configuration
        float padding = 10f;
        float keySize = 50f;
        Vector2 startPos = new Vector2(20, _renderer.WindowSize.Y - 150); // Bottom Left

        // Colors
        Vector4 colorReleased = new Vector4(0.2f, 0.2f, 0.2f, 0.8f);
        Vector4 colorPressed = new Vector4(0.0f, 1.0f, 0.0f, 0.9f);
        
        // Helper to draw key
        void DrawKey(Key key, Vector2 offset, string label)
        {
            bool isPressed = kb.IsKeyPressed(key);
            Vector4 color = isPressed ? colorPressed : colorReleased;
            _renderer.DrawUI(startPos + offset, new Vector2(keySize), color);
        }

        // Layout: WASD
        DrawKey(Key.W, new Vector2(keySize + padding, 0), "W");
        DrawKey(Key.A, new Vector2(0, keySize + padding), "A");
        DrawKey(Key.S, new Vector2(keySize + padding, keySize + padding), "S");
        DrawKey(Key.D, new Vector2((keySize + padding) * 2, keySize + padding), "D");

        // Layout: Space (Bigger)
        bool spacePressed = kb.IsKeyPressed(Key.Space);
        _renderer.DrawUI(
            startPos + new Vector2(0, (keySize + padding) * 2 + 10), 
            new Vector2((keySize + padding) * 3, keySize / 2), 
            spacePressed ? colorPressed : colorReleased
        );

         // Layout: P (Antigravity Trigger)
         DrawKey(Key.P, new Vector2((keySize + padding) * 4, 0), "P");
    }
}
