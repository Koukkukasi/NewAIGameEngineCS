using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Pathfinding system. Assigns paths to entities with PathComponent 
/// and moves them along waypoints toward their destination.
/// </summary>
public class PathfindingSystem
{
    private readonly World _world;
    private Navigation.Pathfinder? _pathfinder;
    
    /// <summary>
    /// How close an entity must be to a waypoint to advance to the next one.
    /// </summary>
    public float WaypointReachThreshold { get; set; } = 5f;
    
    public PathfindingSystem(World world)
    {
        _world = world;
    }
    
    /// <summary>
    /// Set the pathfinder instance (call after NavGrid is built).
    /// </summary>
    public void SetPathfinder(Navigation.Pathfinder pathfinder)
    {
        _pathfinder = pathfinder;
    }
    
    public void Update(float dt)
    {
        if (_pathfinder == null) return;
        
        var query = new QueryDescription().WithAll<Transform, PathComponent>();
        
        _world.Query(in query, (ref Transform transform, ref PathComponent path) =>
        {
            if (!path.HasDestination) return;
            
            // Generate path if needed
            if (path.NeedsRepath)
            {
                path.Waypoints = _pathfinder.FindPath(transform.Position, path.Destination);
                path.CurrentWaypoint = 0;
                path.NeedsRepath = false;
                
                if (path.Waypoints.Count == 0)
                {
                    path.HasDestination = false; // Unreachable
                    return;
                }
            }
            
            // Follow waypoints
            if (path.Waypoints == null || path.CurrentWaypoint >= path.Waypoints.Count)
            {
                path.HasDestination = false;
                path.IsMoving = false;
                return;
            }
            
            var target = path.Waypoints[path.CurrentWaypoint];
            var direction = target - transform.Position;
            direction.Y = 0; // Keep movement horizontal
            float distance = direction.Length();
            
            if (distance < WaypointReachThreshold)
            {
                path.CurrentWaypoint++;
                if (path.CurrentWaypoint >= path.Waypoints.Count)
                {
                    path.HasDestination = false;
                    path.IsMoving = false;
                }
                return;
            }
            
            // Move toward waypoint
            var moveDir = Vector3.Normalize(direction);
            transform.Position += moveDir * path.MoveSpeed * dt;
            path.IsMoving = true;
            
            // Face movement direction
            float targetYaw = MathF.Atan2(moveDir.X, moveDir.Z);
            transform.Rotation = Quaternion.Slerp(
                transform.Rotation,
                Quaternion.CreateFromYawPitchRoll(targetYaw, 0, 0),
                dt * path.TurnSpeed
            );
        });
    }
}
