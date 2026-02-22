using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Level-of-Detail component. Specifies model paths for different detail levels
/// and the distance thresholds at which to switch between them.
/// </summary>
public struct LODComponent
{
    /// <summary>
    /// LOD levels ordered from highest to lowest detail.
    /// Each entry: (modelPath, maxDistance). 
    /// The system picks the first level where camera distance < maxDistance.
    /// </summary>
    public LODLevel[] Levels;
    
    /// <summary>
    /// Currently active LOD index. Updated by LODSystem each frame.
    /// </summary>
    public int ActiveLevel;
    
    /// <summary>
    /// Hysteresis margin (units) to prevent rapid switching at boundaries.
    /// </summary>
    public float HysteresisMargin;

    /// <summary>
    /// Bounding radius for screen-space LOD calculation. If > 0, uses projected size instead of distance.
    /// </summary>
    public float BoundingRadius;
    
    public LODComponent(params LODLevel[] levels)
    {
        Levels = levels;
        ActiveLevel = 0;
        HysteresisMargin = 10f;
        BoundingRadius = 0f;
    }
    
    /// <summary>
    /// Create a standard 3-level LOD with default distance thresholds.
    /// </summary>
    public static LODComponent Create3Level(string highPath, string medPath, string lowPath,
        float medDist = 200f, float lowDist = 500f)
    {
        return new LODComponent(
            new LODLevel(highPath, medDist),
            new LODLevel(medPath, lowDist),
            new LODLevel(lowPath, float.MaxValue)
        );
    }
}

/// <summary>
/// A single LOD level: a model path and the max distance at which it's used.
/// </summary>
public struct LODLevel
{
    public string ModelPath;
    public float MaxDistance;
    /// <summary>Screen-space projected size threshold (pixels). Used when BoundingRadius > 0.</summary>
    public float ScreenSizeThreshold;
    /// <summary>If true, this level renders as a billboard impostor.</summary>
    public bool IsBillboard;
    
    public LODLevel(string modelPath, float maxDistance)
    {
        ModelPath = modelPath;
        MaxDistance = maxDistance;
        ScreenSizeThreshold = 0f;
        IsBillboard = false;
    }
}
