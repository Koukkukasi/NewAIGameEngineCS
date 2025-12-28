using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities.Memory;

namespace Engine.Physics;

public static class PhysicsShapeLoader
{
    public static ConvexHull CreateConvexHull(float[] vertices, BufferPool pool)
    {
        // Extract Vector3s from the interlaced float array (Stride 8: Pos, Norm, UV)
        int vertexCount = vertices.Length / 8;
        pool.Take<Vector3>(vertexCount, out var points);
        
        for (int i = 0; i < vertexCount; i++)
        {
            points[i] = new Vector3(vertices[i * 8], vertices[i * 8 + 1], vertices[i * 8 + 2]);
        }

        // Bepu 2.x ConvexHull creation requires 4 args (points, pool, out center, out hull)
        ConvexHullHelper.CreateShape(points, pool, out var center, out var hull);
        
        // Note: The 'center' tells us how the hull is offset from the vertices. 
        // For now we assume the mesh is already centered, but in the future we might need this.
        
        // Clean up temporary buffer
        pool.Return(ref points);
        
        return hull;
    }
}
