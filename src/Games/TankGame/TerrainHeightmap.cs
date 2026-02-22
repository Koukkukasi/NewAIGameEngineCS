using System;
using System.Numerics;

namespace TankGame;

/// <summary>
/// Static terrain heightmap for elevation lookups.
/// Stores height values on a vertex grid (N+1 × N+1 for N subdivisions)
/// and provides bilinear interpolation for smooth terrain queries.
/// </summary>
public static class TerrainHeightmap
{
    private static float[,]? _heights;
    private static int _vertexCount;  // N+1 vertices per edge
    private static float _tileSize;
    private static float _halfSize;

    /// <summary>
    /// Initialize heightmap grid.
    /// vertexCount = subdivisions + 1 (e.g. 201 for 200 subdivisions).
    /// </summary>
    public static void Init(int vertexCount, float tileSize, float halfSize)
    {
        _vertexCount = vertexCount;
        _tileSize = tileSize;
        _halfSize = halfSize;
        _heights = new float[vertexCount, vertexCount];
    }

    public static void SetHeight(int gx, int gz, float h)
    {
        if (_heights != null && gx >= 0 && gx < _vertexCount && gz >= 0 && gz < _vertexCount)
            _heights[gx, gz] = h;
    }

    /// <summary>Get height at grid coordinates (no interpolation).</summary>
    public static float GetHeightGrid(int gx, int gz)
    {
        if (_heights == null) return 0f;
        gx = Math.Clamp(gx, 0, _vertexCount - 1);
        gz = Math.Clamp(gz, 0, _vertexCount - 1);
        return _heights[gx, gz];
    }

    /// <summary>
    /// Get terrain height at world position (wx, wz) using bilinear interpolation.
    /// </summary>
    public static float GetHeight(float wx, float wz)
    {
        if (_heights == null) return 0f;

        // Convert world coords to grid coords
        float gxf = (wx + _halfSize) / _tileSize;
        float gzf = (wz + _halfSize) / _tileSize;

        int gx0 = (int)MathF.Floor(gxf);
        int gz0 = (int)MathF.Floor(gzf);
        int gx1 = gx0 + 1;
        int gz1 = gz0 + 1;

        // Clamp to grid bounds
        gx0 = Math.Clamp(gx0, 0, _vertexCount - 1);
        gx1 = Math.Clamp(gx1, 0, _vertexCount - 1);
        gz0 = Math.Clamp(gz0, 0, _vertexCount - 1);
        gz1 = Math.Clamp(gz1, 0, _vertexCount - 1);

        float fx = gxf - MathF.Floor(gxf);
        float fz = gzf - MathF.Floor(gzf);

        // Bilinear interpolation
        float h00 = _heights[gx0, gz0];
        float h10 = _heights[gx1, gz0];
        float h01 = _heights[gx0, gz1];
        float h11 = _heights[gx1, gz1];

        float h0 = h00 + (h10 - h00) * fx;
        float h1 = h01 + (h11 - h01) * fx;

        return h0 + (h1 - h0) * fz;
    }

    /// <summary>
    /// Get terrain normal at world position using finite differences.
    /// </summary>
    public static Vector3 GetNormal(float wx, float wz)
    {
        float d = _tileSize * 0.5f;
        float hL = GetHeight(wx - d, wz);
        float hR = GetHeight(wx + d, wz);
        float hD = GetHeight(wx, wz - d);
        float hU = GetHeight(wx, wz + d);
        var normal = new Vector3(hL - hR, 2f * d, hD - hU);
        return Vector3.Normalize(normal);
    }
}
