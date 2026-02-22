using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using Engine.Physics;
using Engine.Core; // For AntigravityCore
using System.Numerics;

namespace Engine.ECS.Systems;

public class LivePromptSystem : ISystem
{
    private World _world;
    private IInputContext _input;
    private AntigravityFactory _factory;
    private AntigravityCore _brain;
    private RenderSystem _renderSystem;
    private bool _isPrompting = false;

    public LivePromptSystem(World world, IInputContext input, RenderSystem renderSystem)
    {
        _world = world;
        _input = input;
        _renderSystem = renderSystem;
        _factory = new AntigravityFactory();
        _brain = new AntigravityCore();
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
        Console.WriteLine("\n[ANTIGRAVITY] Live Link Active. Please type your intent in the terminal...");
        
        // Simulating the "User types" step
        Console.Write("> ");
        string? prompt = Console.ReadLine();

        if (!string.IsNullOrEmpty(prompt))
        {
            // 1. The Brain Thinks
            var intent = _brain.ProcessIntent(prompt);

            if (intent.Action == "CREATE_OBJECT")
            {
                // 2. The Factory Manufactures
                string? assetPath = await _factory.ManufactureAssetAsync(intent);
                
                if (assetPath != null)
                {
                    // 3. The Delivery
                    Console.WriteLine("[System] Reloading Render Engine Assets...");
                    _renderSystem.ReloadMesh("live", assetPath);

                    // Determine color for the Engine's Renderer (Tint)
                    Vector4 color = new Vector4(1, 1, 1, 1); // Default to white (let texture/material show)
                    string c = intent.Parameters.GetValueOrDefault("Color", "Gray");
                    
                    if (c == "Red") color = new Vector4(1, 0, 0, 1);
                    if (c == "Blue") color = new Vector4(0, 0, 1, 1);
                    if (c == "Green") color = new Vector4(0, 1, 0, 1);
                    if (c == "Gold") color = new Vector4(1, 0.8f, 0.2f, 1);

                    // Parse Count
                    int count = 1;
                    if (int.TryParse(intent.Parameters.GetValueOrDefault("Count", "1"), out int parsedCount))
                        count = parsedCount;

                    Console.WriteLine($"[System] Initiating Mass Production: {count} Units.");

                    var random = new Random();

                    lock (_world)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            // Random Scatter (Cluster Drop)
                            float offsetX = (float)(random.NextDouble() * 10 - 5); // -5 to 5
                            float offsetZ = (float)(random.NextDouble() * 10 - 5); // -5 to 5
                            float offsetY = i * 2.5f; // Vertical stack spacing

                            // Spawn entity
                            _world.Create(
                                new Transform(new Vector3(offsetX, 15 + offsetY, offsetZ)) { Scale = Vector3.One },
                                new MeshRenderer("live") { Color = color },
                                new RigidBody(BodyType.Dynamic, 2.0f),
                                new Collider(ColliderType.ConvexHull, Vector3.One, "live_output.glb")
                            );
                        }
                    }
                     
                    Console.WriteLine($"[System] Batch Complete. {count} Entities Spawned in Simulation.");
                }
            }
        }
        
        Console.WriteLine("\n[System] Protocol Complete. Returning to Flight Control.");
        _isPrompting = false;
    }
}
