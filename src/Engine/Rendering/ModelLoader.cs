using SharpGLTF.Schema2;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;

namespace Engine.Rendering;

/// <summary>
/// A sub-mesh with its own geometry and optional texture.
/// </summary>
public class SubMesh
{
    public Mesh Mesh { get; set; } = null!;
    public byte[]? TextureData { get; set; }
    public int TextureWidth { get; set; }
    public int TextureHeight { get; set; }
    public bool HasTexture => TextureData != null && TextureData.Length > 0;
    
    // Normal map texture
    public byte[]? NormalMapData { get; set; }
    public int NormalMapWidth { get; set; }
    public int NormalMapHeight { get; set; }
    public bool HasNormalMap => NormalMapData != null && NormalMapData.Length > 0;
    
    // PBR material properties extracted from GLB
    public float Roughness { get; set; } = 0.5f;
    public float Metallic { get; set; } = 0.0f;
    public Vector3 Emissive { get; set; } = Vector3.Zero;
}

/// <summary>
/// Result of loading a GLB model — one or more sub-meshes, each with optional texture.
/// </summary>
public class LoadedModel
{
    public List<SubMesh> SubMeshes { get; set; } = new();
    
    // Legacy compatibility: first sub-mesh
    public Mesh Mesh => SubMeshes.Count > 0 ? SubMeshes[0].Mesh : null!;
    public bool HasTexture => SubMeshes.Any(sm => sm.HasTexture);
}

public class ModelLoader
{
    private GL _gl;

    public ModelLoader(GL gl)
    {
        _gl = gl;
    }

    /// <summary>
    /// Load a GLB model with per-material sub-meshes and textures.
    /// </summary>
    public LoadedModel LoadModelWithTextures(string path)
    {
        var model = ModelRoot.Load(path);
        var result = new LoadedModel();
        
        // Collect all image data from the model (decoded once, shared by reference)
        var imageCache = new Dictionary<int, (byte[] data, int w, int h)>();
        
        // Go through ALL materials and collect which texture image they use
        var materialToTexture = new Dictionary<int, int>(); // material index -> image index
        for (int mi = 0; mi < model.LogicalMaterials.Count; mi++)
        {
            var mat = model.LogicalMaterials[mi];
            try
            {
                var channel = mat.FindChannel("BaseColor");
                if (channel?.Texture?.PrimaryImage != null)
                {
                    var imgIdx = channel.Value.Texture.PrimaryImage.LogicalIndex;
                    if (imgIdx >= 0) materialToTexture[mi] = imgIdx;
                }
            }
            catch { /* Some materials lack BaseColor texture info */ }
        }
        
        // Extract PBR properties per material
        var materialPBR = new Dictionary<int, (float roughness, float metallic, Vector3 emissive)>();
        for (int mi = 0; mi < model.LogicalMaterials.Count; mi++)
        {
            var mat = model.LogicalMaterials[mi];
            float roughness = 0.5f;
            float metallic = 0.0f;
            Vector3 emissive = Vector3.Zero;
            
            // MetallicRoughness channel holds roughness + metallic factors
            var mrChannel = mat.FindChannel("MetallicRoughness");
            if (mrChannel.HasValue)
            {
                var param = mrChannel.Value;
                // SharpGLTF stores these as Parameters[0] (metallic) and Parameters[1] (roughness)
                // But we can access them more reliably from the PBR info
            }
            
            // Direct access via PBR metallic roughness properties
            if (mat.GetType().GetProperty("MetallicRoughnessFactor") != null)
            {
                // Fallback: read from the material's known properties
            }
            
            // Most reliable: check the channel color which encodes (r=unused, g=roughness, b=metallic)
            if (mrChannel.HasValue)
            {
                try
                {
                    var c = mrChannel.Value.Color;
                    roughness = c.Y; // Green = roughness
                    metallic = c.Z;  // Blue = metallic
                }
                catch { /* MaterialChannel.Color can throw for some material configs */ }
            }
            
            // Emissive channel
            try
            {
                var emissiveChannel = mat.FindChannel("Emissive");
                if (emissiveChannel.HasValue)
                {
                    var ec = emissiveChannel.Value.Color;
                    emissive = new Vector3(ec.X, ec.Y, ec.Z);
                }
            }
            catch { /* Emissive channel may not have color */ }
            
            materialPBR[mi] = (roughness, metallic, emissive);
        }
        
        // Group primitives by material across all nodes
        // Key: material index (-1 for no material), Value: (vertices, indices, rawVerts)
        var materialGroups = new Dictionary<int, (List<Vertex> verts, List<uint> indices, List<float> rawVerts)>();
        
        Vector3 globalMin = new Vector3(float.MaxValue);
        Vector3 globalMax = new Vector3(float.MinValue);
        
        var scene = model.DefaultScene;
        foreach (var node in scene.VisualChildren)
        {
            ProcessNode(node, model, materialGroups, ref globalMin, ref globalMax);
        }
        
        if (materialGroups.Count == 0)
        {
            Console.WriteLine($"[ModelLoader] WARNING: No primitives in {path}!");
            result.SubMeshes.Add(new SubMesh { Mesh = new Mesh(_gl, Array.Empty<Vertex>(), Array.Empty<uint>()) });
            return result;
        }
        
        // Create sub-meshes per material group
        int totalVerts = 0;
        int totalTris = 0;
        int texCount = 0;
        
        // Also collect ALL raw vertices for physics
        List<float> allRawVertices = new();
        
        foreach (var (matIdx, group) in materialGroups)
        {
            if (group.verts.Count == 0) continue;
            
            var subMesh = new SubMesh();
            subMesh.Mesh = new Mesh(_gl, group.verts.ToArray(), group.indices.ToArray());
            
            // Extract texture for this material
            if (materialToTexture.TryGetValue(matIdx, out int imgIdx))
            {
                if (!imageCache.ContainsKey(imgIdx))
                {
                    // Decode image
                    var img = model.LogicalImages[imgIdx];
                    var content = img.Content;
                    var imageBytes = content.Content.ToArray();
                    
                    if (imageBytes.Length > 0)
                    {
                        try
                        {
                            var decoded = ImageResult.FromMemory(imageBytes, ColorComponents.RedGreenBlueAlpha);
                            imageCache[imgIdx] = (decoded.Data, decoded.Width, decoded.Height);
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[ModelLoader] Warning: Image decode failed: {ex.Message}");
                        }
                    }
                }
                
                if (imageCache.TryGetValue(imgIdx, out var cached))
                {
                    subMesh.TextureData = cached.data;
                    subMesh.TextureWidth = cached.w;
                    subMesh.TextureHeight = cached.h;
                    texCount++;
                }
            }
            
            result.SubMeshes.Add(subMesh);
            
            // Apply PBR material properties
            if (materialPBR.TryGetValue(matIdx, out var pbr))
            {
                subMesh.Roughness = pbr.roughness;
                subMesh.Metallic = pbr.metallic;
                subMesh.Emissive = pbr.emissive;
            }
            totalVerts += group.verts.Count;
            totalTris += group.indices.Count / 3;
            allRawVertices.AddRange(group.rawVerts);
        }
        
        // Cache for physics
        ModelCache.AddVertexData(Path.GetFileName(path), allRawVertices.ToArray());
        
        Vector3 size = globalMax - globalMin;
        Console.WriteLine($"[ModelLoader] OK {Path.GetFileName(path)} | Verts: {totalVerts} | Tris: {totalTris} | SubMeshes: {result.SubMeshes.Count} | Textured: {texCount} | Size: {size.X:F1}x{size.Y:F1}x{size.Z:F1}");

        return result;
    }

    /// <summary>
    /// Legacy method — returns just the first mesh.
    /// </summary>
    public Mesh LoadModel(string path)
    {
        var loaded = LoadModelWithTextures(path);
        // For legacy compat, merge all sub-meshes into one
        if (loaded.SubMeshes.Count <= 1) return loaded.Mesh;
        
        // Merge into single mesh
        List<Vertex> allVerts = new();
        List<uint> allIdx = new();
        foreach (var sub in loaded.SubMeshes)
        {
            // This isn't ideal but maintains backward compatibility
            allVerts.AddRange(Enumerable.Repeat(new Vertex(), 0)); // Can't easily merge, return first
        }
        return loaded.Mesh;
    }

    private void ProcessNode(SharpGLTF.Schema2.Node node, ModelRoot model,
        Dictionary<int, (List<Vertex> verts, List<uint> indices, List<float> rawVerts)> materialGroups,
        ref Vector3 min, ref Vector3 max)
    {
        if (node.Mesh != null)
        {
            var worldMatrix = GetWorldMatrix(node);
            
            foreach (var primitive in node.Mesh.Primitives)
            {
                var positions = primitive.GetVertexAccessor("POSITION")?.AsVector3Array();
                if (positions == null) continue;
                
                var normalsAccessor = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
                var uvsAccessor = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
                var tangentsAccessor = primitive.GetVertexAccessor("TANGENT")?.AsVector4Array();
                
                // Determine material index
                int matIdx = -1;
                Vector4 matColor = Vector4.One;
                if (primitive.Material != null)
                {
                    matIdx = primitive.Material.LogicalIndex;
                    try
                    {
                        var channels = primitive.Material.FindChannel("BaseColor");
                        if (channels != null) matColor = channels.Value.Color;
                    }
                    catch { /* MaterialChannel.Color throws for some material setups */ }
                }
                
                // Get or create group for this material
                if (!materialGroups.ContainsKey(matIdx))
                {
                    materialGroups[matIdx] = (new List<Vertex>(), new List<uint>(), new List<float>());
                }
                var group = materialGroups[matIdx];
                
                uint baseIndex = (uint)group.verts.Count;
                
                for (int i = 0; i < positions.Count; i++)
                {
                    var localPos = positions[i];
                    var worldPos = Vector3.Transform(localPos, worldMatrix);
                    
                    min = Vector3.Min(min, worldPos);
                    max = Vector3.Max(max, worldPos);

                    var localNorm = normalsAccessor != null ? normalsAccessor[i] : new Vector3(0, 1, 0);
                    var worldNorm = Vector3.Normalize(Vector3.TransformNormal(localNorm, worldMatrix));
                    
                    var uv = uvsAccessor != null ? uvsAccessor[i] : Vector2.Zero;
                    
                    // Extract tangent (vec4 in glTF — w component is handedness)
                    var tangent = Vector3.UnitX; // Default tangent
                    if (tangentsAccessor != null)
                    {
                        var t4 = tangentsAccessor[i];
                        var localTangent = new Vector3(t4.X, t4.Y, t4.Z) * t4.W; // Apply handedness
                        tangent = Vector3.Normalize(Vector3.TransformNormal(localTangent, worldMatrix));
                    }

                    group.verts.Add(new Vertex(worldPos, worldNorm, uv, matColor, tangent));
                    
                    group.rawVerts.Add(worldPos.X);
                    group.rawVerts.Add(worldPos.Y);
                    group.rawVerts.Add(worldPos.Z);
                    group.rawVerts.Add(worldNorm.X);
                    group.rawVerts.Add(worldNorm.Y);
                    group.rawVerts.Add(worldNorm.Z);
                    group.rawVerts.Add(uv.X);
                    group.rawVerts.Add(uv.Y);
                }
                
                foreach (var idx in primitive.GetIndices())
                {
                    group.indices.Add((uint)idx + baseIndex);
                }
            }
        }
        
        foreach (var child in node.VisualChildren)
        {
            ProcessNode(child, model, materialGroups, ref min, ref max);
        }
    }

    private static Matrix4x4 GetWorldMatrix(SharpGLTF.Schema2.Node node)
    {
        var matrix = node.LocalMatrix;
        var parent = node.VisualParent;
        while (parent != null)
        {
            matrix = matrix * parent.LocalMatrix;
            parent = parent.VisualParent;
        }
        return matrix;
    }
}
