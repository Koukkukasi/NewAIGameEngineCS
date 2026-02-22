using System.Collections.Generic;
using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Pathfinding component. Stores destination, waypoints, and movement parameters.
/// </summary>
public struct PathComponent
{
    /// <summary>Final destination in world coordinates.</summary>
    public Vector3 Destination;
    
    /// <summary>Whether the entity has a valid destination.</summary>
    public bool HasDestination;
    
    /// <summary>Whether a new path needs to be calculated.</summary>
    public bool NeedsRepath;
    
    /// <summary>Whether the entity is currently moving along a path.</summary>
    public bool IsMoving;
    
    /// <summary>Computed waypoints from pathfinder.</summary>
    public List<Vector3>? Waypoints;
    
    /// <summary>Current waypoint index.</summary>
    public int CurrentWaypoint;
    
    /// <summary>Movement speed (units/sec).</summary>
    public float MoveSpeed;
    
    /// <summary>Turn speed multiplier for facing direction.</summary>
    public float TurnSpeed;
    
    /// <summary>Distance at which entity considers waypoint reached.</summary>
    public float ReachThreshold;
    
    public PathComponent(float moveSpeed = 15f, float turnSpeed = 3f)
    {
        Destination = Vector3.Zero;
        HasDestination = false;
        NeedsRepath = false;
        IsMoving = false;
        Waypoints = null;
        CurrentWaypoint = 0;
        MoveSpeed = moveSpeed;
        TurnSpeed = turnSpeed;
        ReachThreshold = 5f;
    }
    
    /// <summary>
    /// Set a new destination and request pathfinding.
    /// </summary>
    public void MoveTo(Vector3 destination)
    {
        Destination = destination;
        HasDestination = true;
        NeedsRepath = true;
        CurrentWaypoint = 0;
    }
    
    /// <summary>
    /// Cancel current movement.
    /// </summary>
    public void Stop()
    {
        HasDestination = false;
        IsMoving = false;
        NeedsRepath = false;
        Waypoints = null;
    }
}
