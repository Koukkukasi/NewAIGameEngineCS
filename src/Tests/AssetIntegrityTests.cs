using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Tests;

/// <summary>
/// Asset integrity tests — scan source code for .glb references and verify 
/// each file exists on disk. Prevents the recurring bug where GLB files are 
/// deleted while still referenced in code.
/// 
/// These tests run relative to the MaritimeGame project directory.
/// </summary>
public class AssetIntegrityTests
{
    // Path to the MaritimeGame source directory (relative to test output)
    private static readonly string _maritimeRoot = FindMaritimeRoot();
    
    /// <summary>
    /// Walk up from test output dir to find the solution root, then navigate to MaritimeGame.
    /// </summary>
    private static string FindMaritimeRoot()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        // Walk up until we find src/Games/MaritimeGame
        for (int i = 0; i < 10; i++)
        {
            string candidate = Path.Combine(dir, "src", "Games", "MaritimeGame");
            if (Directory.Exists(candidate)) return candidate;
            dir = Path.GetDirectoryName(dir) ?? dir;
        }
        // Fallback: try from working directory
        string fallback = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", "..", "Games", "MaritimeGame"));
        return fallback;
    }

    /// <summary>
    /// Extract all .glb file path strings from a C# source file.
    /// Matches patterns like "Assets/Models/ship_battleship_v8.glb"
    /// </summary>
    private static List<string> ExtractGlbReferences(string sourceFilePath)
    {
        if (!File.Exists(sourceFilePath)) return new List<string>();
        
        string content = File.ReadAllText(sourceFilePath);
        var matches = Regex.Matches(content, @"""([\w/\\]+\.glb)""");
        return matches.Select(m => m.Groups[1].Value).Distinct().ToList();
    }

    [Fact]
    public void MaritimeRoot_Exists()
    {
        // Guard test — if this fails, all other asset tests are meaningless
        Assert.True(Directory.Exists(_maritimeRoot),
            $"MaritimeGame root not found at: {_maritimeRoot}. " +
            "Asset integrity tests require the MaritimeGame project to be present.");
    }

    [Fact]
    public void AllGlbReferences_InProgramCs_ExistOnDisk()
    {
        string programCs = Path.Combine(_maritimeRoot, "Program.cs");
        if (!File.Exists(programCs))
        {
            Assert.Fail($"Program.cs not found at {programCs}");
            return;
        }

        var refs = ExtractGlbReferences(programCs);
        Assert.True(refs.Count > 0, "Program.cs should reference at least one .glb file");

        foreach (string glbRef in refs)
        {
            // Normalize path separators
            string normalizedRef = glbRef.Replace('/', Path.DirectorySeparatorChar);
            string fullPath = Path.Combine(_maritimeRoot, normalizedRef);
            Assert.True(File.Exists(fullPath),
                $"GLB file referenced in Program.cs does not exist: {glbRef} → {fullPath}");
        }
    }

    [Fact]
    public void AllGlbReferences_InFleetCommandSystem_ExistOnDisk()
    {
        string file = Path.Combine(_maritimeRoot, "Systems", "FleetCommandSystem.cs");
        if (!File.Exists(file)) return; // Skip if file doesn't exist

        var refs = ExtractGlbReferences(file);
        foreach (string glbRef in refs)
        {
            string normalizedRef = glbRef.Replace('/', Path.DirectorySeparatorChar);
            string fullPath = Path.Combine(_maritimeRoot, normalizedRef);
            Assert.True(File.Exists(fullPath),
                $"GLB file referenced in FleetCommandSystem.cs does not exist: {glbRef}");
        }
    }

    [Fact]
    public void AllGlbReferences_InAircraftSystem_ExistOnDisk()
    {
        string file = Path.Combine(_maritimeRoot, "Systems", "AircraftSystem.cs");
        if (!File.Exists(file)) return;

        var refs = ExtractGlbReferences(file);
        foreach (string glbRef in refs)
        {
            string normalizedRef = glbRef.Replace('/', Path.DirectorySeparatorChar);
            string fullPath = Path.Combine(_maritimeRoot, normalizedRef);
            Assert.True(File.Exists(fullPath),
                $"GLB file referenced in AircraftSystem.cs does not exist: {glbRef}");
        }
    }

    [Fact]
    public void AllGlbFiles_InAssetsModels_AreReferencedInCode()
    {
        string modelsDir = Path.Combine(_maritimeRoot, "Assets", "Models");
        if (!Directory.Exists(modelsDir)) return;

        // Get all GLB files on disk
        var glbFiles = Directory.GetFiles(modelsDir, "*.glb")
            .Select(Path.GetFileName)
            .Where(f => f != null)
            .ToList();

        if (glbFiles.Count == 0) return;

        // Scan all .cs files in MaritimeGame for references
        var allCsFiles = Directory.GetFiles(_maritimeRoot, "*.cs", SearchOption.AllDirectories);
        string allCode = string.Join("\n", allCsFiles.Select(File.ReadAllText));

        foreach (string glbFile in glbFiles)
        {
            Assert.True(allCode.Contains(glbFile!),
                $"GLB file '{glbFile}' exists in Assets/Models/ but is not referenced in any .cs file. " +
                "This is an orphaned asset that should be removed or a missing reference.");
        }
    }

    [Fact]
    public void AllGlbReferences_AcrossAllSystems_ExistOnDisk()
    {
        // Comprehensive scan: check ALL .cs files in MaritimeGame
        if (!Directory.Exists(_maritimeRoot)) return;

        var allCsFiles = Directory.GetFiles(_maritimeRoot, "*.cs", SearchOption.AllDirectories);
        var allMissing = new List<string>();

        foreach (string csFile in allCsFiles)
        {
            var refs = ExtractGlbReferences(csFile);
            foreach (string glbRef in refs)
            {
                string normalizedRef = glbRef.Replace('/', Path.DirectorySeparatorChar);
                string fullPath = Path.Combine(_maritimeRoot, normalizedRef);
                if (!File.Exists(fullPath))
                {
                    allMissing.Add($"{Path.GetFileName(csFile)}: {glbRef}");
                }
            }
        }

        Assert.True(allMissing.Count == 0,
            $"Found {allMissing.Count} broken GLB reference(s):\n" +
            string.Join("\n", allMissing));
    }
}
