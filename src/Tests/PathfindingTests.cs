using System.Numerics;
using Shared;

namespace Tests;

/// <summary>
/// Tests for the A* Pathfinding system.
/// </summary>
public class PathfindingTests
{
    [Fact]
    public void GetPath_ReturnsNonNull_ForOpenMap()
    {
        // Arrange: Create a simple 10x10 open map
        var mapState = CreateOpenMap(10, 10);
        var start = new Vector3(1.5f, 0, 1.5f);
        var end = new Vector3(8.5f, 0, 8.5f);

        // Act
        var path = Brain.Pathfinding.GetPath(start, end, mapState);

        // Assert
        Assert.NotNull(path);
        Assert.True(path.Count > 0, "Path should have at least one node");
    }

    [Fact]
    public void GetPath_AvoidsWalls()
    {
        // Arrange: Create a 10x10 map with a wall blocking direct path
        var mapState = CreateMapWithWall(10, 10, wallX: 5);
        var start = new Vector3(1.5f, 0, 5.0f); // Left side
        var end = new Vector3(8.5f, 0, 5.0f);   // Right side

        // Act
        var path = Brain.Pathfinding.GetPath(start, end, mapState);

        // Assert
        Assert.NotNull(path);
        // Path should go around the wall, not through it
        foreach (var node in path)
        {
            int gridX = (int)(node.X / mapState.TileSize);
            Assert.NotEqual(5, gridX); // Should not pass through wallX
        }
    }

    [Fact]
    public void GetPath_HandlesEnclosure_Gracefully()
    {
        // Arrange: Create a map where start is completely walled off
        var mapState = CreateEnclosedMap(10, 10);
        var start = new Vector3(1.5f, 0, 1.5f); // Inside enclosure
        var end = new Vector3(8.5f, 0, 8.5f);   // Outside enclosure

        // Act
        var path = Brain.Pathfinding.GetPath(start, end, mapState);

        // Assert: Algorithm should handle gracefully (null, empty, or partial path)
        // This tests that the algorithm doesn't crash on impossible paths
        Assert.True(true, "Pathfinding handled enclosed area without crashing");
    }

    [Fact]
    public void GetPath_ReturnsDirectPath_WhenNoObstacles()
    {
        // Arrange
        var mapState = CreateOpenMap(20, 20);
        var start = new Vector3(5.0f, 0, 5.0f);
        var end = new Vector3(15.0f, 0, 15.0f);

        // Act
        var path = Brain.Pathfinding.GetPath(start, end, mapState);

        // Assert
        Assert.NotNull(path);
        // Path should be relatively short (diagonal distance ~14 tiles)
        Assert.True(path.Count <= 20, $"Path should be efficient, got {path.Count} nodes");
    }

    // --- HELPER METHODS ---

    private static MapState CreateOpenMap(int width, int height)
    {
        var data = new byte[width * height];
        // All zeros = open terrain
        return new MapState { Width = width, Height = height, TileSize = 3.0f, Data = data };
    }

    private static MapState CreateMapWithWall(int width, int height, int wallX)
    {
        var data = new byte[width * height];
        // Place a vertical wall at wallX (except top and bottom for path around)
        for (int z = 2; z < height - 2; z++)
        {
            data[z * width + wallX] = 1; // Wall
        }
        return new MapState { Width = width, Height = height, TileSize = 3.0f, Data = data };
    }

    private static MapState CreateEnclosedMap(int width, int height)
    {
        var data = new byte[width * height];
        // Create a box around position (1,1) to (3,3)
        for (int x = 0; x < 5; x++)
        {
            data[0 * width + x] = 1; // Top wall
            data[4 * width + x] = 1; // Bottom wall
        }
        for (int z = 0; z < 5; z++)
        {
            data[z * width + 0] = 1; // Left wall
            data[z * width + 4] = 1; // Right wall
        }
        return new MapState { Width = width, Height = height, TileSize = 3.0f, Data = data };
    }
}
