// ═══════════════════════════════════════════════════════════════
// PBR Material System — Phase 40
// Full PBR pipeline: albedo, normal, metallic-roughness, AO, emissive
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Collections.Concurrent;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

// ─────────────────────────────────────────────────
// Material Definition
// ─────────────────────────────────────────────────

public class Material
{
    public string Name { get; set; } = "default";

    // Base color
    public Vector4 AlbedoColor { get; set; } = Vector4.One;
    public uint AlbedoTextureId { get; set; } = 0;
    public bool HasAlbedoTexture => AlbedoTextureId != 0;

    // Normal map
    public uint NormalTextureId { get; set; } = 0;
    public bool HasNormalMap => NormalTextureId != 0;
    public float NormalStrength { get; set; } = 1.0f;

    // Metallic-Roughness
    public float Metallic { get; set; } = 0.0f;
    public float Roughness { get; set; } = 0.5f;
    public uint MetallicRoughnessTextureId { get; set; } = 0;
    public bool HasMetallicRoughnessMap => MetallicRoughnessTextureId != 0;

    // Ambient Occlusion
    public uint AOTextureId { get; set; } = 0;
    public bool HasAOMap => AOTextureId != 0;
    public float AOStrength { get; set; } = 1.0f;

    // Emissive
    public Vector3 EmissiveColor { get; set; } = Vector3.Zero;
    public uint EmissiveTextureId { get; set; } = 0;
    public bool HasEmissiveMap => EmissiveTextureId != 0;
    public float EmissiveStrength { get; set; } = 1.0f;

    // Alpha
    public float AlphaCutoff { get; set; } = 0.5f;
    public BlendMode Blend { get; set; } = BlendMode.Opaque;

    // Tiling
    public Vector2 TextureTiling { get; set; } = Vector2.One;
    public Vector2 TextureOffset { get; set; } = Vector2.Zero;

    // Flags
    public bool DoubleSided { get; set; } = false;
    public bool CastShadows { get; set; } = true;
    public bool ReceiveShadows { get; set; } = true;

    /// <summary>Bind all material uniforms and textures to the active shader.</summary>
    public void Bind(GL gl, Shader shader, int startSlot = 0)
    {
        // Albedo
        shader.SetUniform("u_albedoColor", AlbedoColor);
        shader.SetUniform("u_hasAlbedoTex", HasAlbedoTexture ? 1 : 0);
        if (HasAlbedoTexture)
        {
            gl.ActiveTexture(TextureUnit.Texture0 + startSlot);
            gl.BindTexture(TextureTarget.Texture2D, AlbedoTextureId);
            shader.SetUniform("u_albedoMap", startSlot);
        }

        // Normal
        shader.SetUniform("u_hasNormalMap", HasNormalMap ? 1 : 0);
        shader.SetUniform("u_normalStrength", NormalStrength);
        if (HasNormalMap)
        {
            gl.ActiveTexture(TextureUnit.Texture0 + startSlot + 1);
            gl.BindTexture(TextureTarget.Texture2D, NormalTextureId);
            shader.SetUniform("u_normalMap", startSlot + 1);
        }

        // Metallic-Roughness
        shader.SetUniform("u_metallic", Metallic);
        shader.SetUniform("u_roughness", Roughness);
        shader.SetUniform("u_hasMetRoughMap", HasMetallicRoughnessMap ? 1 : 0);
        if (HasMetallicRoughnessMap)
        {
            gl.ActiveTexture(TextureUnit.Texture0 + startSlot + 2);
            gl.BindTexture(TextureTarget.Texture2D, MetallicRoughnessTextureId);
            shader.SetUniform("u_metRoughMap", startSlot + 2);
        }

        // AO
        shader.SetUniform("u_hasAOMap", HasAOMap ? 1 : 0);
        shader.SetUniform("u_aoStrength", AOStrength);
        if (HasAOMap)
        {
            gl.ActiveTexture(TextureUnit.Texture0 + startSlot + 3);
            gl.BindTexture(TextureTarget.Texture2D, AOTextureId);
            shader.SetUniform("u_aoMap", startSlot + 3);
        }

        // Emissive
        shader.SetUniform("u_emissiveColor", EmissiveColor);
        shader.SetUniform("u_emissiveStrength", EmissiveStrength);
        shader.SetUniform("u_hasEmissiveTex", HasEmissiveMap ? 1 : 0);
        if (HasEmissiveMap)
        {
            gl.ActiveTexture(TextureUnit.Texture0 + startSlot + 4);
            gl.BindTexture(TextureTarget.Texture2D, EmissiveTextureId);
            shader.SetUniform("u_emissiveMap", startSlot + 4);
        }

        // Tiling
        shader.SetUniform("u_texTilingX", TextureTiling.X);
        shader.SetUniform("u_texTilingY", TextureTiling.Y);
        shader.SetUniform("u_texOffsetX", TextureOffset.X);
        shader.SetUniform("u_texOffsetY", TextureOffset.Y);

        // Alpha
        if (Blend == BlendMode.Cutout)
            shader.SetUniform("u_alphaCutoff", AlphaCutoff);

        // Double-sided
        if (DoubleSided)
            gl.Disable(EnableCap.CullFace);
        else
            gl.Enable(EnableCap.CullFace);
    }

    public void Unbind(GL gl)
    {
        gl.Enable(EnableCap.CullFace);
    }
}

public enum BlendMode { Opaque, Cutout, Transparent }

// ─────────────────────────────────────────────────
// Material Library — Load, cache, create materials
// ─────────────────────────────────────────────────

public class MaterialLibrary
{
    private readonly ConcurrentDictionary<string, Material> _materials = new();
    private readonly ConcurrentDictionary<string, uint> _textureCache = new();
    private GL? _gl;

    public static MaterialLibrary Instance { get; } = new();

    public void Initialize(GL gl)
    {
        _gl = gl;
        RegisterDefaults();
    }

    private void RegisterDefaults()
    {
        // Standard solid-color materials
        Register(new Material { Name = "default", AlbedoColor = new Vector4(0.8f, 0.8f, 0.8f, 1f), Roughness = 0.5f });
        Register(new Material { Name = "metal", AlbedoColor = new Vector4(0.7f, 0.72f, 0.75f, 1f), Metallic = 0.9f, Roughness = 0.25f });
        Register(new Material { Name = "wood", AlbedoColor = new Vector4(0.45f, 0.32f, 0.2f, 1f), Roughness = 0.8f });
        Register(new Material { Name = "stone", AlbedoColor = new Vector4(0.55f, 0.52f, 0.48f, 1f), Roughness = 0.9f });
        Register(new Material { Name = "grass", AlbedoColor = new Vector4(0.25f, 0.45f, 0.15f, 1f), Roughness = 0.85f });
        Register(new Material { Name = "sand", AlbedoColor = new Vector4(0.76f, 0.7f, 0.5f, 1f), Roughness = 0.95f });
        Register(new Material { Name = "water", AlbedoColor = new Vector4(0.1f, 0.3f, 0.5f, 0.7f), Metallic = 0.1f, Roughness = 0.05f, Blend = BlendMode.Transparent });
        Register(new Material { Name = "concrete", AlbedoColor = new Vector4(0.6f, 0.58f, 0.55f, 1f), Roughness = 0.92f });
        Register(new Material { Name = "rust", AlbedoColor = new Vector4(0.55f, 0.3f, 0.15f, 1f), Metallic = 0.4f, Roughness = 0.75f });
        Register(new Material { Name = "glass", AlbedoColor = new Vector4(0.9f, 0.95f, 1.0f, 0.3f), Metallic = 0.1f, Roughness = 0.05f, Blend = BlendMode.Transparent });

        // Tank-specific
        Register(new Material { Name = "tank_hull_axis", AlbedoColor = new Vector4(0.35f, 0.33f, 0.25f, 1f), Metallic = 0.6f, Roughness = 0.55f });
        Register(new Material { Name = "tank_hull_allied", AlbedoColor = new Vector4(0.28f, 0.35f, 0.2f, 1f), Metallic = 0.6f, Roughness = 0.55f });
        Register(new Material { Name = "tank_track", AlbedoColor = new Vector4(0.2f, 0.18f, 0.15f, 1f), Metallic = 0.85f, Roughness = 0.65f });
        Register(new Material { Name = "tank_barrel", AlbedoColor = new Vector4(0.25f, 0.23f, 0.2f, 1f), Metallic = 0.9f, Roughness = 0.3f });

        // Environment
        Register(new Material { Name = "earth", AlbedoColor = new Vector4(0.4f, 0.3f, 0.2f, 1f), Roughness = 0.95f });
        Register(new Material { Name = "bark", AlbedoColor = new Vector4(0.35f, 0.25f, 0.15f, 1f), Roughness = 0.9f });
        Register(new Material { Name = "leaf", AlbedoColor = new Vector4(0.18f, 0.42f, 0.12f, 1f), Roughness = 0.85f, DoubleSided = true, Blend = BlendMode.Cutout });
    }

    public void Register(Material material)
    {
        _materials[material.Name] = material;
    }

    public Material Get(string name)
    {
        return _materials.TryGetValue(name, out var mat) ? mat : _materials["default"];
    }

    public bool TryGet(string name, out Material material)
    {
        return _materials.TryGetValue(name, out material!);
    }

    public IEnumerable<string> GetAllNames() => _materials.Keys;

    /// <summary>Load a texture from file and cache it.</summary>
    public uint LoadTexture(string path, bool srgb = false)
    {
        if (_textureCache.TryGetValue(path, out var cached)) return cached;
        if (_gl == null) return 0;

        try
        {
            var imageData = StbImageSharp.ImageResult.FromMemory(
                System.IO.File.ReadAllBytes(path),
                StbImageSharp.ColorComponents.RedGreenBlueAlpha);

            var texId = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.Texture2D, texId);

            var internalFormat = srgb ? InternalFormat.Srgb8Alpha8 : InternalFormat.Rgba8;

            unsafe
            {
                fixed (byte* ptr = imageData.Data)
                {
                    _gl.TexImage2D(TextureTarget.Texture2D, 0, internalFormat,
                        (uint)imageData.Width, (uint)imageData.Height, 0,
                        PixelFormat.Rgba, PixelType.UnsignedByte, ptr);
                }
            }

            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            _gl.GenerateMipmap(TextureTarget.Texture2D);

            _textureCache[path] = texId;
            return texId;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MATERIAL] Failed to load texture '{path}': {ex.Message}");
            return 0;
        }
    }

    /// <summary>Create a material from GLB/glTF material properties.</summary>
    public Material FromGltfMaterial(string name, Vector4 baseColor, float metallic, float roughness,
        bool doubleSided = false, string? albedoTexPath = null, string? normalTexPath = null)
    {
        var mat = new Material
        {
            Name = name,
            AlbedoColor = baseColor,
            Metallic = metallic,
            Roughness = roughness,
            DoubleSided = doubleSided
        };

        if (albedoTexPath != null) mat.AlbedoTextureId = LoadTexture(albedoTexPath, srgb: true);
        if (normalTexPath != null) mat.NormalTextureId = LoadTexture(normalTexPath, srgb: false);

        Register(mat);
        return mat;
    }

    /// <summary>Quick material creation from just color + PBR params.</summary>
    public Material CreateQuick(string name, Vector4 color, float metallic = 0f, float roughness = 0.5f)
    {
        var mat = new Material { Name = name, AlbedoColor = color, Metallic = metallic, Roughness = roughness };
        Register(mat);
        return mat;
    }

    public int Count => _materials.Count;
}

// ─────────────────────────────────────────────────
// Material Component — Attach materials to entities
// ─────────────────────────────────────────────────

public struct MaterialComponent
{
    public string MaterialName;
    public int SubMeshIndex;  // For multi-material meshes

    public MaterialComponent(string name, int subMesh = 0)
    {
        MaterialName = name;
        SubMeshIndex = subMesh;
    }
}
