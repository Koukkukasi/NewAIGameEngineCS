using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using Engine.Rendering;
using System.Numerics;
using System;

namespace Engine.ECS.Systems;

public class DebugSystem : ISystem
{
    private World _world;
    private IRenderer _renderer;
    private IInputContext _input;
    private GameEngine _engine;

    public bool ShowOverlay { get; set; } = true;
    public bool ShowMapGrid { get; set; } = true;
    public bool Enabled { get; set; } = true;

    private Vector4 floorGridColor = new Vector4(0.0f, 1.0f, 1.0f, 0.2f);

    public DebugSystem(World world, IRenderer renderer, IInputContext input, GameEngine engine)
    {
        _world = world;
        _renderer = renderer;
        _input = input;
        _engine = engine;
    }

    private float _currentFps = 0f;
    private float _totalTime = 0f;

    public void Update(float dt)
    {
        if (!Enabled) return;
        _totalTime += dt;
        if (dt > 0) _currentFps = 1.0f / dt;
        
        // Performance Monitoring 📊
        if ((int)_totalTime > (int)(_totalTime - dt))
        {
            if ((int)_totalTime % 5 == 0) 
            {
                 Console.WriteLine($"[PERF] FPS: {_currentFps:F1} | Time: {_totalTime:F1}s");
            }
        }

        if (_engine == null) return;
        
        // 1. Scene Debug
        if (ShowMapGrid && !_engine.IsMaritimeMode)
        {
             Vector3 camPos = Vector3.Zero;
             if (_engine.CameraSystem != null)
             {
                 if (Matrix4x4.Invert(_engine.CameraSystem.ViewMatrix, out var inv))
                     camPos = inv.Translation;
             }
             
             // Ground grid overlay
             _renderer.DrawGrid(camPos);
        }

        // 2. HUD (HUD logic moved to UISystem)
        if (ShowOverlay)
        {
            DrawOverlay();
        }
    }

    private void DrawOverlay()
    {
        // FPS Meter Only
        float margin = 20;
        float displayFps = Math.Min(_currentFps, 144.0f);
        Vector4 fpsColor = (displayFps > 55) ? new Vector4(0, 1, 0, 1) : new Vector4(1, 0, 0, 1);
        _renderer.DrawUI(new Vector2(margin, margin), new Vector2(200 * (displayFps / 144.0f), 4), fpsColor);
    }
}
