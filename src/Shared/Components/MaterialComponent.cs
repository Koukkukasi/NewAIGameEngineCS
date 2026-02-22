using System.Numerics;

namespace Shared.Components;

/// <summary>
/// PBR material properties for physically-based rendering.
/// Attached to entities alongside MeshRenderer for material overrides.
/// When absent, defaults to roughness=0.5 metallic=0.0 (dielectric).
/// </summary>
public struct MaterialComponent
{
    /// <summary>Surface roughness: 0.0 = mirror, 1.0 = completely diffuse.</summary>
    public float Roughness;
    
    /// <summary>Metallic factor: 0.0 = dielectric (plastic/wood), 1.0 = pure metal.</summary>
    public float Metallic;
    
    /// <summary>Emissive color (self-illumination, added on top of lighting).</summary>
    public Vector3 Emissive;
    
    /// <summary>Default PBR material — matte dielectric.</summary>
    public static MaterialComponent Default => new()
    {
        Roughness = 0.5f,
        Metallic = 0.0f,
        Emissive = Vector3.Zero
    };
    
    /// <summary>Shiny metal material (tanks, guns, steel).</summary>
    public static MaterialComponent Metal => new()
    {
        Roughness = 0.3f,
        Metallic = 0.9f,
        Emissive = Vector3.Zero
    };
    
    /// <summary>Rough ground/terrain material.</summary>
    public static MaterialComponent Terrain => new()
    {
        Roughness = 0.9f,
        Metallic = 0.0f,
        Emissive = Vector3.Zero
    };
    
    public MaterialComponent(float roughness, float metallic)
    {
        Roughness = roughness;
        Metallic = metallic;
        Emissive = Vector3.Zero;
    }
}
