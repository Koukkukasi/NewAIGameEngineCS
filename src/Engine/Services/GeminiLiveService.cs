using System.Collections.Concurrent;
using Arch.Core;
using Shared.Components;
using Engine.Physics;
using System.Numerics;
using Engine.Rendering;

namespace Engine.Services;

public class GeminiLiveService
{
    private readonly World _world;
    private readonly AntigravityFactory _factory;

    public static ConcurrentQueue<Action> MainThreadActions = new ConcurrentQueue<Action>();

    public GeminiLiveService(World world)
    {
        _world = world;
        _factory = new AntigravityFactory();
    }

    public void GenerateFromPrompt(string prompt)
    {
        Console.WriteLine($"[Gemini Live] Sending AI Order: '{prompt}'...");

        Task.Run(async () =>
        {
            try
            {
                // Bridge to the Blender-based Factory
                var intent = new Engine.Core.AntigravityCore.BrainIntent 
                { 
                    Action = "CREATE_OBJECT",
                    Parameters = new Dictionary<string, string> { { "Description", prompt } }
                };

                string? path = await _factory.ManufactureAssetAsync(intent);
                
                if (path != null)
                {
                    ScheduleSpawn(path);
                }
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Gemini Live] Factory Error: {e.Message}");
            }
        });
    }

    private void ScheduleSpawn(string path)
    {
        MainThreadActions.Enqueue(() =>
        {
            SpawnGeneratedEntity(path);
        });
    }

    private void SpawnGeneratedEntity(string path)
    {
        try
        {
            Console.WriteLine($"[Gemini Live] Deploying: {Path.GetFileName(path)}");
            
            // Queue the mesh for loading on the Render thread
            if (GameEngine.Instance?.Renderer is OpenGLRenderer glRenderer)
            {
                // The factory returns the full path, which we use as both Id and Source
                glRenderer.QueueReload(path, path);
            }
            
            float centerX = (GameEngine.Instance?.Renderer?.WindowSize.X ?? 100) / 2f; // Fallback or use MapCreator center
            float mapCenterX = Engine.Services.MapCreator.Width * Engine.Services.MapCreator.TileSize / 2f;
            float mapCenterZ = Engine.Services.MapCreator.Height * Engine.Services.MapCreator.TileSize / 2f;

            var randomX = (float)(Random.Shared.NextDouble() - 0.5) * 40f;
            var randomZ = (float)(Random.Shared.NextDouble() - 0.5) * 40f;
            var spawnPos = new Vector3(mapCenterX + randomX, 20, mapCenterZ + randomZ); // Drop from sky at center

            // SMARTER COLLIDER: Match the Factory's Logic
            Vector3 colliderSize = Vector3.One;
            string name = Path.GetFileName(path).ToLower();
            
            if (name.Contains("spire")) colliderSize = new Vector3(2, 10, 2);
            else if (name.Contains("generator") || name.Contains("node")) colliderSize = new Vector3(4, 2, 4);
            else colliderSize = new Vector3(2, 2, 2);

            _world.Create(
                new Transform(spawnPos) { Scale = Vector3.Zero }, 
                new RigidBody(BodyType.Dynamic, 10.0f),
                new Collider(ColliderType.Box, colliderSize), 
                new MeshRenderer(path, "default") { Color = new Vector4(1, 1, 1, 1) }, 
                new Construction(Vector3.One, 0.4f) 
            );
            Console.WriteLine("[Gemini Live] Entity successfully created in World.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Gemini Live] CRITICAL ERROR during SpawnGeneratedEntity: {ex.Message}\n{ex.StackTrace}");
        }
    }
}
