using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Shared;

namespace Brain
{
    public class Pathfinding
    {
        private const float GridSize = 2.0f;

        public class Node
        {
            public Vector2 GridPos;
            public Vector3 WorldPos;
            public float G; // Cost from start
            public float H; // Heuristic to end
            public Node Parent;

            public float F => G + H;

            public Node(Vector2 gridPos, Vector3 worldPos)
            {
                GridPos = gridPos;
                WorldPos = worldPos;
            }
        }

        public static List<Vector3> GetPath(Vector3 start, Vector3 end, MapState? map)
        {
            var openSet = new List<Node>();
            var closedSet = new HashSet<Vector2>();

            float tileSize = map?.TileSize ?? GridSize;
            var startGrid = WorldToGrid(start, tileSize);
            var endGrid = WorldToGrid(end, tileSize);

            var startNode = new Node(startGrid, start);
            startNode.H = Vector2.Distance(startGrid, endGrid);
            openSet.Add(startNode);

            int iterations = 0;
            const int MaxIterations = 5000; // Increased from 1000 for complex mazes 🛰️

            while (openSet.Count > 0 && iterations < MaxIterations)
            {
                iterations++;
                var current = openSet.OrderBy(n => n.F).First();

                if (Vector2.Distance(current.GridPos, endGrid) < 1.0f)
                {
                    return RetracePath(startNode, current, tileSize);
                }

                openSet.Remove(current);
                closedSet.Add(current.GridPos);

                foreach (var neighborPos in GetNeighbors(current.GridPos))
                {
                    if (closedSet.Contains(neighborPos)) continue;
                    
                    // O(1) GRID CHECK ⚡
                    if (IsObstacle(neighborPos, map)) continue;

                    // --- 🛡️ ANTI-CORNER-CUTTING GUARD ---
                    // Prevent pathing through diagonal gaps between obstacles
                    if (neighborPos.X != current.GridPos.X && neighborPos.Y != current.GridPos.Y)
                    {
                        // Identify the two cardinal neighbors that 'block' this diagonal
                        Vector2 cardinal1 = new Vector2(neighborPos.X, current.GridPos.Y);
                        Vector2 cardinal2 = new Vector2(current.GridPos.X, neighborPos.Y);
                        
                        if (IsObstacle(cardinal1, map) || IsObstacle(cardinal2, map))
                        {
                            continue; // Block diagonal if either corner is solid 🛡️
                        }
                    }

                    var neighborWorld = GridToWorld(neighborPos, tileSize);
                    var neighborNode = new Node(neighborPos, neighborWorld);
                    
                    float newG = current.G + Vector2.Distance(current.GridPos, neighborPos);
                    
                    var existing = openSet.FirstOrDefault(n => n.GridPos == neighborPos);
                    if (existing == null)
                    {
                        neighborNode.G = newG;
                        neighborNode.H = Vector2.Distance(neighborPos, endGrid);
                        neighborNode.Parent = current;
                        openSet.Add(neighborNode);
                    }
                    else if (newG < existing.G)
                    {
                        existing.G = newG;
                        existing.Parent = current;
                    }
                }
            }

            return new List<Vector3> { end }; // Fallback to direct path
        }

        private static Vector2 WorldToGrid(Vector3 world, float tileSize)
        {
            return new Vector2(
                (float)Math.Round(world.X / tileSize),
                (float)Math.Round(world.Z / tileSize)
            );
        }

        private static Vector3 GridToWorld(Vector2 grid, float tileSize)
        {
            return new Vector3(grid.X * tileSize, 0, grid.Y * tileSize);
        }

        private static List<Vector2> GetNeighbors(Vector2 pos)
        {
            return new List<Vector2>
            {
                new Vector2(pos.X + 1, pos.Y),
                new Vector2(pos.X - 1, pos.Y),
                new Vector2(pos.X, pos.Y + 1),
                new Vector2(pos.X, pos.Y - 1),
                // Diagonals (A bit more expensive but better paths)
                new Vector2(pos.X + 1, pos.Y + 1),
                new Vector2(pos.X - 1, pos.Y - 1),
                new Vector2(pos.X + 1, pos.Y - 1),
                new Vector2(pos.X - 1, pos.Y + 1),
            };
        }

        private static bool IsObstacle(Vector2 gridPos, MapState? map)
        {
            if (map == null || map.Data == null) return false;

            int x = (int)gridPos.X;
            int z = (int)gridPos.Y;

            if (x < 0 || x >= map.Width || z < 0 || z >= map.Height)
                return true; // Out of bounds is obstacle

            // 1 = Wall, 3 = Border Wall. AI can now path through Doors (2) ✅
            byte cell = map.Data[z * map.Width + x];
            return cell == 1 || cell == 3; 
        }

        private static List<Vector3> RetracePath(Node start, Node end, float tileSize)
        {
            var path = new List<Vector3>();
            var current = end;
            while (current != null && current != start)
            {
                path.Add(current.WorldPos);
                current = current.Parent;
            }
            path.Reverse();
            return path;
        }
    }
}
