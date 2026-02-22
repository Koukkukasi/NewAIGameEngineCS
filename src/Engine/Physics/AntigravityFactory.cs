using System.Diagnostics;
using Engine.Core; // For BrainIntent
using System.Text;

namespace Engine.Physics;

public class AntigravityFactory
{
    private readonly string _blenderPath = @"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe";
    private readonly string _tempDir = @"C:\Temp\Antigravity";
    private static readonly System.Threading.SemaphoreSlim _semaphore = new(1, 1); // Only one Blender at a time

    public AntigravityFactory()
    {
        if (!Directory.Exists(_tempDir)) Directory.CreateDirectory(_tempDir);
    }

    public async Task<string?> ManufactureAssetAsync(AntigravityCore.BrainIntent intent)
    {
        Console.WriteLine($"[Factory] START ManufactureAssetAsync for {intent.Action}");
        if (intent.Action != "CREATE_OBJECT") return null;

        // 1. Generate Absolute Unique Paths (GUID for safety)
        string uniqueId = Guid.NewGuid().ToString("N");
        string scriptPath = Path.Combine(_tempDir, $"construction_{uniqueId}.py");
        string exportPath = Path.Combine(_tempDir, $"output_{uniqueId}.glb");

        // 2. Build Blender Script
        string script = GenerateBlenderScript(intent.Parameters);
        script += $"\nimport bpy\nbpy.ops.export_scene.gltf(filepath=r'{exportPath}', export_format='GLB', export_yup=True)\nbpy.ops.wm.quit_blender()";
        
        await File.WriteAllTextAsync(scriptPath, script);

        // 3. Run Blender (Thread Safe)
        await _semaphore.WaitAsync();
        try
        {
            Console.WriteLine($"[Factory] Dispatching CNC Drone: {Path.GetFileName(exportPath)}");
            bool success = await ExecuteBlenderProcess(scriptPath);

            if (success && File.Exists(exportPath))
            {
                Console.WriteLine($"[Factory] SUCCESS: Asset created at {exportPath}");
                return exportPath;
            }
            else
            {
                Console.WriteLine($"[Factory] FAILURE: Asset not created or Blender failed (Success={success})");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Factory] EXCEPTION in ManufactureAssetAsync: {ex.Message}");
        }
        finally
        {
            Console.WriteLine("[Factory] Releasing semaphore...");
            _semaphore.Release();
        }

        return null;
    }

    private async Task<bool> ExecuteBlenderProcess(string scriptPath)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = _blenderPath,
            Arguments = $"-b --python \"{scriptPath}\"", // Headless for stability in startup loops
            RedirectStandardOutput = true,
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
            Console.WriteLine($"[Factory] Drone Crash: {ex.Message}");
            return false;
        }
    }

    private string GenerateBlenderScript(Dictionary<string, string> parameters)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("import bpy");
        sb.AppendLine("bpy.ops.object.select_all(action='SELECT')");
        sb.AppendLine("bpy.ops.object.delete()");

        string desc = parameters.GetValueOrDefault("Description", "Industrial Structure").ToLower();
        
        // Simple shape generation based on prompt keywords
        if (desc.Contains("spire") || desc.Contains("tall"))
        {
            sb.AppendLine("bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=1, depth=10)");
        }
        else if (desc.Contains("generator") || desc.Contains("node"))
        {
            sb.AppendLine("bpy.ops.mesh.primitive_cube_add(size=4)");
            sb.AppendLine("bpy.context.object.scale = (1, 1, 0.5)");
        }
        else
        {
            sb.AppendLine("bpy.ops.mesh.primitive_cube_add(size=2)");
        }

        // Color
        sb.AppendLine("mat = bpy.data.materials.new(name='AI_Material')");
        sb.AppendLine("bpy.context.object.data.materials.append(mat)");
        sb.AppendLine("mat.use_nodes = True");
        var rgb = "0.5, 0.5, 0.6, 1";
        if (desc.Contains("red")) rgb = "0.8, 0.1, 0.1, 1";
        if (desc.Contains("blue")) rgb = "0.1, 0.1, 0.8, 1";
        if (desc.Contains("gold")) rgb = "0.8, 0.7, 0.1, 1";
        
        sb.AppendLine($"mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = ({rgb})");
        
        return sb.ToString();
    }
}
