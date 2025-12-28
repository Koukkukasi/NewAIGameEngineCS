using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using Engine.Physics;
using System.Numerics;

namespace Engine.ECS.Systems;

public class LivePromptSystem : ISystem
{
    private World _world;
    private IInputContext _input;
    private AntigravityFactory _factory;
    private RenderSystem _renderSystem;
    private bool _isPrompting = false;

    public LivePromptSystem(World world, IInputContext input, RenderSystem renderSystem)
    {
        _world = world;
        _input = input;
        _renderSystem = renderSystem;
        _factory = new AntigravityFactory();
    }

    public void Update(float dt)
    {
        if (_input.Keyboards.Count == 0) return;
        var keyboard = _input.Keyboards[0];

        if (keyboard.IsKeyPressed(Key.P) && !_isPrompting)
        {
            _isPrompting = true;
            Task.Run(async () => await HandlePromptAsync());
        }
    }

    private async Task HandlePromptAsync()
    {
        Console.Beep();
        Console.WriteLine("\n[!!!] PROMPT MODE ACTIVE - SWITCH TO CONSOLE WINDOW [!!!]");
        Console.WriteLine("Type your asset request (e.g. 'sharp spike', 'pillar'):");
        string? prompt = Console.ReadLine();

        if (!string.IsNullOrEmpty(prompt))
        {
            string? assetPath = await _factory.GenerateAssetAsync(prompt);
            if (assetPath != null)
            {
                // Hot-Reload the "live" mesh slot
                _renderSystem.ReloadMesh("live", assetPath);

                // Determine color from prompt
                Vector4 color = new Vector4(0.8f, 0.2f, 0.8f, 1.0f); // default purple
                if (prompt.ToLower().Contains("red")) color = new Vector4(1, 0, 0, 1);
                if (prompt.ToLower().Contains("blue")) color = new Vector4(0, 0, 1, 1);
                if (prompt.ToLower().Contains("green")) color = new Vector4(0, 1, 0, 1);

                // Spawn a new physical entity with this mesh
                _world.Create(
                    new Transform(new Vector3(0, 15, 0)) { Scale = Vector3.One },
                    new MeshRenderer("live") { Color = color },
                    new RigidBody(BodyType.Dynamic, 2.0f),
                    new Collider(ColliderType.ConvexHull, Vector3.One, "live_output.glb")
                );
            }
        }
        
        _isPrompting = false;
    }
}
