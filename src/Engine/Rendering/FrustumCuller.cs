using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Engine.Rendering;

/// <summary>
/// Frustum culling system. Extracts 6 frustum planes from the View-Projection matrix
/// and tests axis-aligned bounding boxes (AABBs) against them to cull invisible entities.
/// </summary>
public class FrustumCuller
{
    // 6 frustum planes: Left, Right, Bottom, Top, Near, Far
    private readonly Plane[] _planes = new Plane[6];
    
    /// <summary>
    /// Number of entities tested this frame.
    /// </summary>
    public int TestedCount { get; private set; }
    
    /// <summary>
    /// Number of entities culled (invisible) this frame.
    /// </summary>
    public int CulledCount { get; private set; }
    
    /// <summary>
    /// Extract frustum planes from a combined View × Projection matrix.
    /// Call once per frame after camera update.
    /// </summary>
    public void Update(Matrix4x4 viewProjection)
    {
        // Extract planes using Gribb/Hartmann method
        // Left: row4 + row1
        _planes[0] = NormalizePlane(new Plane(
            viewProjection.M14 + viewProjection.M11,
            viewProjection.M24 + viewProjection.M21,
            viewProjection.M34 + viewProjection.M31,
            viewProjection.M44 + viewProjection.M41
        ));
        
        // Right: row4 - row1
        _planes[1] = NormalizePlane(new Plane(
            viewProjection.M14 - viewProjection.M11,
            viewProjection.M24 - viewProjection.M21,
            viewProjection.M34 - viewProjection.M31,
            viewProjection.M44 - viewProjection.M41
        ));
        
        // Bottom: row4 + row2
        _planes[2] = NormalizePlane(new Plane(
            viewProjection.M14 + viewProjection.M12,
            viewProjection.M24 + viewProjection.M22,
            viewProjection.M34 + viewProjection.M32,
            viewProjection.M44 + viewProjection.M42
        ));
        
        // Top: row4 - row2
        _planes[3] = NormalizePlane(new Plane(
            viewProjection.M14 - viewProjection.M12,
            viewProjection.M24 - viewProjection.M22,
            viewProjection.M34 - viewProjection.M32,
            viewProjection.M44 - viewProjection.M42
        ));
        
        // Near: row4 + row3
        _planes[4] = NormalizePlane(new Plane(
            viewProjection.M14 + viewProjection.M13,
            viewProjection.M24 + viewProjection.M23,
            viewProjection.M34 + viewProjection.M33,
            viewProjection.M44 + viewProjection.M43
        ));
        
        // Far: row4 - row3
        _planes[5] = NormalizePlane(new Plane(
            viewProjection.M14 - viewProjection.M13,
            viewProjection.M24 - viewProjection.M23,
            viewProjection.M34 - viewProjection.M33,
            viewProjection.M44 - viewProjection.M43
        ));
        
        TestedCount = 0;
        CulledCount = 0;
    }
    
    /// <summary>
    /// Test if an AABB is visible (intersects or is inside the frustum).
    /// Returns true if the object SHOULD be rendered.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVisible(Vector3 center, Vector3 extents)
    {
        TestedCount++;
        
        for (int i = 0; i < 6; i++)
        {
            ref var plane = ref _planes[i];
            
            // Compute the projection radius of the AABB onto the plane normal
            float r = extents.X * MathF.Abs(plane.Normal.X) +
                      extents.Y * MathF.Abs(plane.Normal.Y) +
                      extents.Z * MathF.Abs(plane.Normal.Z);
            
            // Signed distance from center to plane
            float d = Vector3.Dot(plane.Normal, center) + plane.D;
            
            // If the AABB is entirely behind this plane, it's culled
            if (d + r < 0)
            {
                CulledCount++;
                return false;
            }
        }
        
        return true;
    }
    
    /// <summary>
    /// Test if a sphere is visible.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVisible(Vector3 center, float radius)
    {
        TestedCount++;
        
        for (int i = 0; i < 6; i++)
        {
            float d = Vector3.Dot(_planes[i].Normal, center) + _planes[i].D;
            if (d + radius < 0)
            {
                CulledCount++;
                return false;
            }
        }
        
        return true;
    }
    
    /// <summary>
    /// Test a point.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVisible(Vector3 point)
    {
        TestedCount++;
        
        for (int i = 0; i < 6; i++)
        {
            if (Vector3.Dot(_planes[i].Normal, point) + _planes[i].D < 0)
            {
                CulledCount++;
                return false;
            }
        }
        
        return true;
    }
    
    /// <summary>
    /// Convenience: test position + uniform scale as a sphere.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsVisibleEntity(Vector3 position, Vector3 scale)
    {
        // Use max scale component as bounding sphere radius (conservative)
        float radius = MathF.Max(MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y)), MathF.Abs(scale.Z)) * 1.5f;
        return IsVisible(position, radius);
    }
    
    /// <summary>
    /// Batch cull multiple entities at once using SIMD-accelerated dot products.
    /// Results array will be true for visible entities, false for culled. ⚡
    /// </summary>
    public void BatchCull(ReadOnlySpan<Vector3> centers, ReadOnlySpan<float> radii, Span<bool> results)
    {
        if (centers.Length != results.Length || centers.Length != radii.Length) return;
        
        // For each frustum plane, batch-compute signed distances
        Span<float> dots = stackalloc float[centers.Length];
        
        // Start with all visible
        for (int i = 0; i < results.Length; i++) results[i] = true;
        
        for (int p = 0; p < 6; p++)
        {
            var plane = _planes[p];
            
            // Batch dot product: plane.Normal · center[i]
            Performance.SimdMath.BatchDotProduct(plane.Normal, centers, dots);
            
            // Check each entity against this plane
            for (int i = 0; i < centers.Length; i++)
            {
                if (!results[i]) continue; // Already culled
                float d = dots[i] + plane.D;
                if (d + radii[i] < 0)
                {
                    results[i] = false;
                    CulledCount++;
                }
            }
        }
        
        TestedCount += centers.Length;
    }

    private static Plane NormalizePlane(Plane plane)
    {
        float length = plane.Normal.Length();
        if (length < 1e-6f) return plane;
        return new Plane(plane.Normal / length, plane.D / length);
    }
}
