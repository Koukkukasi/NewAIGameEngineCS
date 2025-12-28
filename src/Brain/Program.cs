using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace GeminiAntigravity
{
    class Program
    {
        // 1. Configuration
        // FOUND: C:\Program Files\Blender Foundation\Blender 5.0\blender.exe
        static string blenderPath = @"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe"; 
        static string projectPath = AppDomain.CurrentDomain.BaseDirectory;

        static async Task Main(string[] args)
        {
            Console.WriteLine("--- GEMINI ANTIGRAVITY ENGINE INITIALIZED ---");

            // 2. The Prompt: What do we want to build?
            string userRequest = "Create a realistic sci-fi crate with metallic texture.";
            Console.WriteLine($"[USER]: {userRequest}");

            // 3. The Brain: Ask Gemini to write the Blender Script
            // (In a real scenario, you call the Gemini API here. We will simulate the response.)
            Console.WriteLine("[ANTIGRAVITY]: Generating Python construction script...");
            string blenderScript = GenerateBlenderScript(userRequest);

            // 4. Save the script to disk
            string tempDir = @"C:\Temp\Antigravity";
            if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);

            string scriptPath = Path.Combine(tempDir, "construction_script.py");
            string exportPath = Path.Combine(tempDir, "output.glb");
            
            // We inject the export command into the script so it saves automatically
            // Note: Blender 4.0+ uses GLTF exporter.
            blenderScript += $"\nimport bpy\nbpy.ops.export_scene.gltf(filepath=r'{exportPath}')";
            File.WriteAllText(scriptPath, blenderScript);

            // 5. The Factory: Execute Blender in Headless Mode
            Console.WriteLine($"[ANTIGRAVITY]: Spinning up Blender Factory at {blenderPath}...");
            RunBlender(scriptPath);

            // 6. The Result
            if (File.Exists(exportPath))
            {
                Console.WriteLine($"[SUCCESS]: Asset created at {exportPath}");
                Console.WriteLine($"[SIZE]: {new FileInfo(exportPath).Length} bytes");
                // TODO: Signal the Engine to load this
            }
            else
            {
                Console.WriteLine("[ERROR]: Blender failed to produce asset.glb");
            }
        }

        static void RunBlender(string scriptPath)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = blenderPath,
                Arguments = $"-b --python \"{scriptPath}\"", // -b means Background (No GUI)
                RedirectStandardOutput = true,
                RedirectStandardError = true, // Capture errors too
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (Process process = Process.Start(startInfo))
            {
                // Capture output to verify Blender is actually running
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                
                process.WaitForExit();
                
                // Optional: Print output if failed
                if (process.ExitCode != 0)
                {
                    Console.WriteLine("Blender Error Output:");
                    Console.WriteLine(error);
                }
            }
        }

        // This represents the Gemini API response
        static string GenerateBlenderScript(string prompt)
        {
            return @"
import bpy

# Clear existing objects
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()

# Create Suzanne (Monkey) - Unmistakable proof of loading fresh asset
bpy.ops.mesh.primitive_monkey_add(size=2, location=(0,0,0))
obj = bpy.context.active_object
obj.name = 'Suzanne_Proof'

# Add Subdivision for smoothness
bpy.ops.object.modifier_add(type='SUBSURF')
obj.modifiers['Subdivision'].levels = 2

# Create a vibrant material
mat = bpy.data.materials.new(name='Proof_Material')
mat.use_nodes = True
nodes = mat.node_tree.nodes
bsdf = nodes.get('Principled BSDF')
if bsdf:
    bsdf.inputs['Base Color'].default_value = (1.0, 0.5, 0.0, 1.0) # Orange
    bsdf.inputs['Roughness'].default_value = 0.1

obj.data.materials.append(mat)
";
        }
    }
}
