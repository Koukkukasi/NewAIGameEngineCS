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
        Console.WriteLine($"\n[Brain] INTENT DETECTED: CREATE_OBJECT");
        Console.WriteLine($"[Brain] Parameters: \"{prompt}\"");
        Console.WriteLine($"[Brain] Dispatching Order to Factory (BlenderInstance_01)...");

        // 1. Generate Python Script (Simulating Gemini API/Brain thinking)
        string script = GenerateBlenderScript(prompt);
        
        string scriptPath = Path.Combine(_tempDir, "live_construction.py");
        string exportPath = Path.Combine(_tempDir, "live_output.glb");

        // Inject export logic
        script += $"\nimport bpy\nbpy.ops.export_scene.gltf(filepath=r'{exportPath}')";
        await File.WriteAllTextAsync(scriptPath, script);

        // 2. Run Blender Headless
        Console.WriteLine("[Factory] Initializing Headless Workspace...");
        Console.WriteLine("[Factory] Running Procedural Generation Script...");
        bool success = await RunBlenderAsync(scriptPath);

        if (success && File.Exists(exportPath))
        {
            Console.WriteLine($"[Factory] Exporting 'live_output.glb'... Done.");
            Console.WriteLine($"[Antigravity] Asset Solidified and Delivered to Engine.\n");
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
        string p = prompt.ToLower();
        
        // Initial Cleanup
        string script = @"
import bpy
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
";

        // Logic for "Hexagonal Pillar"
        if (p.Contains("hex") || p.Contains("pillar"))
        {
            int sides = p.Contains("hex") ? 6 : 4;
            float height = p.Contains("tall") ? 6.0f : 2.0f;
            
            script += $@"
bpy.ops.mesh.primitive_cylinder_add(vertices={sides}, radius=1, depth={height})
obj = bpy.context.active_object
obj.name = 'LiveAsset'
";
        }
        else if (p.Contains("spike") || p.Contains("sharp"))
        {
            script += @"
bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=1, height=4)
obj = bpy.context.active_object
obj.name = 'LiveAsset'
";
        }
        else
        {
            script += @"
bpy.ops.mesh.primitive_uv_sphere_add(radius=1.5)
obj = bpy.context.active_object
obj.name = 'LiveAsset'
";
        }

        // Handle Color (Simulating Material Baking for visualization)
        if (p.Contains("red"))
        {
            script += @"
mat = bpy.data.materials.new(name='AI_Material')
mat.diffuse_color = (1, 0, 0, 1)
obj.data.materials.append(mat)
";
        }
        else if (p.Contains("blue"))
        {
            script += @"
mat = bpy.data.materials.new(name='AI_Material')
mat.diffuse_color = (0, 0, 1, 1)
obj.data.materials.append(mat)
";
        }

        return script;
    }
}
