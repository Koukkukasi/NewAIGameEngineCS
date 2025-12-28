using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.Services;

public class GeminiLiveService
{
    private readonly World _world;
    private readonly string _pythonScriptPath; 
    private readonly string _outputModelPath; 

    // A queue to store tasks for the Main Thread (Game Loop)
    public static Queue<Action> MainThreadActions = new Queue<Action>();

    public GeminiLiveService(World world)
    {
        _world = world;
        
        string baseDir = Directory.GetCurrentDirectory();
        // Check if Antigravity folder exists, if not use C:\Temp\Antigravity
        string antigravityDir = Path.Combine(baseDir, "Antigravity");
        if (!Directory.Exists(antigravityDir))
        {
            antigravityDir = @"C:\Temp\Antigravity";
        }

        _pythonScriptPath = Path.Combine(antigravityDir, "generate_asset.py");
        _outputModelPath = Path.Combine(antigravityDir, "live_asset.glb");
    }

    public void GenerateFromPrompt(string prompt)
    {
        Console.WriteLine($"[Gemini Live] Sending prompt to Brain: '{prompt}'...");

        Task.Run(() =>
        {
            try
            {
                RunPythonGenerator(prompt);
                
                // Once Python is done, tell the Main Thread to spawn the object
                ScheduleSpawn();
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Gemini Live] Error: {e.Message}");
            }
        });
    }

    private void RunPythonGenerator(string prompt)
    {
        if (!File.Exists(_pythonScriptPath))
        {
            Console.WriteLine($"[Gemini Live] Error: Script not found at {_pythonScriptPath}");
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "python", 
            Arguments = $"\"{_pythonScriptPath}\" --prompt \"{prompt}\" --output \"{_outputModelPath}\"",
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo);
        using var reader = process.StandardOutput;
        string result = reader.ReadToEnd();
        process.WaitForExit();
        
        Console.WriteLine($"[Gemini Live] Brain Response: {result}");
    }

    private void ScheduleSpawn()
    {
        MainThreadActions.Enqueue(() =>
        {
            SpawnGeneratedEntity();
        });
    }

    private void SpawnGeneratedEntity()
    {
        Console.WriteLine("[Gemini Live] Spawning Asset into Physics World!");
        
        var randomX = new Random().Next(-5, 5);
        var randomZ = new Random().Next(-5, 5);
        var dropPos = new Vector3(randomX, 15, randomZ); 

        _world.Create(
            new Transform { Position = dropPos, Scale = Vector3.One },
            new RigidBody { IsCreated = false, Type = BodyType.Dynamic, Mass = 1.0f },
            new Collider { Type = ColliderType.Box, Size = Vector3.One }, // Fallback collider
            new ModelComponent { ModelPath = _outputModelPath } 
        );
    }
}
