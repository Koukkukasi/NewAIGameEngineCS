using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Shared;
using System.Linq; // For Queue.Contains 🔍

namespace Engine.ECS.Systems
{
    public class NavigationSystem : ISystem
    {
        private World _world;
        
        public NavigationSystem(World world)
        {
            _world = world;
        }
        private byte[]? _mapDataCache;
        private int _cachedWidth, _cachedHeight;
        private Queue<Entity> _recalcQueue = new Queue<Entity>();
        private const int MaxPathsPerFrame = 10; // Staggered updates to save FPS (Increased for 50 agents) 🚀⏱️✨
        private float _recalcTimer = 0;
        private const float RecalcInterval = 0.5f; // Frequency of map sync

        public void Update(float dt)
        {
            // Ships don't need RPG pathfinding — skip entirely in maritime mode
            if (GameEngine.Instance?.IsMaritimeMode == true) return;
            
            // FIXED: Wrapped in Try-Catch to prevent native crashes 🛡️
            try
            {
                UpdateInternal(dt);
            }
            catch (Exception ex)
            {
                // Log once per second to avoid spamming
                if (_recalcTimer > 1.0f)
                {
                    Console.WriteLine($"[NavSystem] Error: {ex.Message}");
                    _recalcTimer = 0;
                }
            }
        }

        private void UpdateInternal(float dt)
        {
            _recalcTimer += dt;
            bool doRecalc = _recalcTimer >= RecalcInterval;
            
            // 1. Update Paths (Staggered Recalculation)
            // Caching map state to avoid per-frame allocations 💾
            if (_mapDataCache == null || _cachedWidth != Engine.Services.MapCreator.Width || _cachedHeight != Engine.Services.MapCreator.Height)
            {
                _cachedWidth = Engine.Services.MapCreator.Width;
                _cachedHeight = Engine.Services.MapCreator.Height;
                _mapDataCache = new byte[_cachedWidth * _cachedHeight];
            }

            var mapState = new Shared.MapState
            {
                Width = _cachedWidth,
                Height = _cachedHeight,
                TileSize = Engine.Services.MapCreator.TileSize,
                Data = _mapDataCache
            };

            // Sync map data once if needed
            if (doRecalc)
            {
                _recalcTimer = 0;
                
                // 1. Reset Map Data (Default: Doors = Walls 🧱)
                for (int x = 0; x < _cachedWidth; x++)
                    for (int z = 0; z < _cachedHeight; z++)
                    {
                        byte val = (byte)Engine.Services.MapCreator.MapData[x, z];
                        // CRITICAL CHANGE: Default '2' (Door) is now treated as '1' (Wall) for safety
                        // We will "punch holes" for OPEN doors next.
                        if (val == 2) val = 1; 
                        
                        _mapDataCache[z * _cachedWidth + x] = val;
                    }

            // 2. Punch Holes for OPEN Doors 🚪🔓
                var doorQuery = new QueryDescription().WithAll<Door, Transform>();
                _world.Query(in doorQuery, (ref Door d, ref Transform t) => 
                {
                    if (d.IsOpen) 
                    {
                        int gx = (int)Math.Round(t.Position.X / Engine.Services.MapCreator.TileSize);
                        int gz = (int)Math.Round(t.Position.Z / Engine.Services.MapCreator.TileSize);
                        if (gx >= 0 && gx < _cachedWidth && gz >= 0 && gz < _cachedHeight)
                        {
                             // Mark as Passable (0)
                             _mapDataCache[gz * _cachedWidth + gx] = 0;
                        }
                    }
                });

                // 3. Mark LAVA ZONES as Wall (1) to prevent pathing 🛡️🔥
                var lavaQuery = new QueryDescription().WithAll<LavaZone, Transform>();
                _world.Query(in lavaQuery, (ref LavaZone l, ref Transform t) =>
                {
                    int gx = (int)Math.Round(t.Position.X / Engine.Services.MapCreator.TileSize);
                    int gz = (int)Math.Round(t.Position.Z / Engine.Services.MapCreator.TileSize);
                    int rad = (int)Math.Ceiling(l.Radius / Engine.Services.MapCreator.TileSize);

                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        for (int dz = -rad; dz <= rad; dz++)
                        {
                            int cx = gx + dx;
                            int cz = gz + dz;
                            if (cx >= 0 && cx < _cachedWidth && cz >= 0 && cz < _cachedHeight)
                            {
                                // Simple dist check
                                if (dx*dx + dz*dz <= rad*rad)
                                {
                                    _mapDataCache[cz * _cachedWidth + cx] = 1; // BLOCK PATH 🚫
                                }
                            }
                        }
                    }
                });

                // 4. Mark VOID CRYSTALS as Wall (1) 🔮🧱
                var crystalQuery = new QueryDescription().WithAll<VoidCrystal, Transform, Health>();
                _world.Query(in crystalQuery, (ref VoidCrystal vc, ref Transform t, ref Health h) =>
                {
                    if (h.IsDead) return; // Walkable if destroyed!

                    int gx = (int)Math.Round(t.Position.X / Engine.Services.MapCreator.TileSize);
                    int gz = (int)Math.Round(t.Position.Z / Engine.Services.MapCreator.TileSize);
                    
                    // Crystal is 2.5x2.5, roughly 1 tile radius
                    if (gx >= 0 && gx < _cachedWidth && gz >= 0 && gz < _cachedHeight)
                        _mapDataCache[gz * _cachedWidth + gx] = 1; // Center
                    
                    // Mark neighbors just to be safe (3x3 block)
                    for(int dx=-1; dx<=1; dx++) for(int dz=-1; dz<=1; dz++)
                    {
                         int cx = gx + dx;
                         int cz = gz + dz;
                         if (cx >= 0 && cx < _cachedWidth && cz >= 0 && cz < _cachedHeight)
                            _mapDataCache[cz * _cachedWidth + cx] = 1;
                    }
                });
            }

            // Identify agents needing update
            var pathQuery = new QueryDescription().WithAll<Transform, AIPath, AIBehavior>();
            _world.Query(in pathQuery, (Entity e, ref AIPath path, ref AIBehavior behavior) => 
            {
                if (path.NeedsRecalculation || behavior.CurrentState == AIState.Searching)
                {
                    if (!_recalcQueue.Contains(e)) _recalcQueue.Enqueue(e);
                }
            });

            // Process Queue (Limited per frame)
            int processed = 0;
            while (_recalcQueue.Count > 0 && processed < MaxPathsPerFrame)
            {
                var e = _recalcQueue.Dequeue();
                if (!_world.IsAlive(e)) continue;
                if (!_world.Has<Transform>(e) || !_world.Has<AIPath>(e) || !_world.Has<AIBehavior>(e)) continue;

                ref var t = ref _world.Get<Transform>(e);
                ref var path = ref _world.Get<AIPath>(e);
                ref var behavior = ref _world.Get<AIBehavior>(e);

                // --- 🛡️ PATHFINDING SAFETY GUARD ---
                if (!float.IsFinite(t.Position.X) || !float.IsFinite(t.Position.Y) || !float.IsFinite(t.Position.Z) ||
                    !float.IsFinite(path.TargetPosition.X) || !float.IsFinite(path.TargetPosition.Y))
                {
                    path.NeedsRecalculation = false;
                    continue;
                }

                var newNodes = Brain.Pathfinding.GetPath(t.Position, path.TargetPosition, mapState);
                if (newNodes != null && newNodes.Count > 0)
                {
                    path.Nodes = newNodes;
                    path.CurrentNodeIndex = 0;
                }
                else
                {
                    path.Nodes = null; // Clear stale path! 🛡️
                    path.CurrentNodeIndex = 0;
                }
                path.NeedsRecalculation = false;
                processed++;
            }

            // 2. Path Advancement (COLLECT THEN PROCESS - Safe) 🧬
            var entityList = new List<Entity>();
            var advanceQuery = new QueryDescription().WithAll<Transform, AIPath>();
            _world.Query(in advanceQuery, (Entity e) => entityList.Add(e));
            
            foreach (var e in entityList)
            {
                if (!_world.IsAlive(e)) continue;
                if (!_world.Has<Transform>(e) || !_world.Has<AIPath>(e)) continue;
                
                ref var t = ref _world.Get<Transform>(e);
                ref var path = ref _world.Get<AIPath>(e);
                
                if (path.Nodes == null || path.Nodes.Count == 0 || path.CurrentNodeIndex >= path.Nodes.Count) continue;

                Vector3 targetNode = path.Nodes[path.CurrentNodeIndex];
                float dist = Vector3.Distance(t.Position, targetNode);

                if (dist < 1.5f)
                {
                    path.CurrentNodeIndex++;
                    path.StuckTimer = 0;
                }
                
                path.StuckTimer += dt;
                if (path.StuckTimer > 3.0f)
                {
                    path.NeedsRecalculation = true;
                    path.StuckTimer = 0;
                }
            }
            
            // NOTE: AI velocity setting is now handled in GameLogicSystem
            // This prevents crashes from BEPU native AccessViolationException 🛡️
        }
    }

    // NavigationObstacleCache decommissioning 🛡️
    /* 
    public static class NavigationObstacleCache 
    {
        // ... (Removed in favour of O(1) Grid-based logic)
    }
    */
}
