using System.Diagnostics;

namespace Engine.Physics;

public class AntigravityFactory
{
    private readonly string _blenderPath = @"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe";
    private readonly string _tempDir = @"C:\Temp\Antigravity";

    public AntigravityFactory()
    {
        if (!Directory.Exists(_tempDir)) Directory.CreateDirectory(_tempDir);
    }

    public async Task<string?> GenerateAssetAsync(string prompt)
    {
        Console.WriteLine($"[AntigravityFactory] Processing Prompt: {prompt}");

        // 1. Generate Python Script (Simulating Gemini API for now)
        string script = GenerateBlenderScript(prompt);
        
        string scriptPath = Path.Combine(_tempDir, "live_construction.py");
        string exportPath = Path.Combine(_tempDir, "live_output.glb");

        // Inject export logic
        script += $"\nimport bpy\nbpy.ops.export_scene.gltf(filepath=r'{exportPath}')";
        await File.WriteAllTextAsync(scriptPath, script);

        // 2. Run Blender Headless
        Console.WriteLine("[AntigravityFactory] Executing Blender Factory...");
        bool success = await RunBlenderAsync(scriptPath);

        if (success && File.Exists(exportPath))
        {
            Console.WriteLine($"[AntigravityFactory] Asset Solidified: {exportPath}");
            return exportPath;
        }

        return null;
    }

    private async Task<bool> RunBlenderAsync(string scriptPath)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = _blenderPath,
            Arguments = $"-b --python \"{scriptPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process == null) return false;

            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[AntigravityFactory] Blender Execution Failed: {ex.Message}");
            return false;
        }
    }

    private string GenerateBlenderScript(string prompt)
    {
        // Simple logic to vary the generated asset based on the prompt (simulating LLM)
        string baseScript = @"
import bpy
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
";

        if (prompt.ToLower().Contains("spike") || prompt.ToLower().Contains("sharp"))
        {
            return baseScript + @"
bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=1, height=4)
obj = bpy.context.active_object
obj.name = 'LiveAsset'
";
        }
        
        if (prompt.ToLower().Contains("tower") || prompt.ToLower().Contains("pillar"))
        {
            return baseScript + @"
bpy.ops.mesh.primitive_cube_add(size=1)
obj = bpy.context.active_object
obj.scale = (1, 1, 5)
obj.name = 'LiveAsset'
";
        }

        // Default to a sphere if we don't recognize the prompt
        return baseScript + @"
bpy.ops.mesh.primitive_uv_sphere_add(radius=1.5)
obj = bpy.context.active_object
obj.name = 'LiveAsset'
";
    }
}
