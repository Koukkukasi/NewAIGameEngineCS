using System.Numerics;

namespace Shared.Components;

/// <summary>
/// Squad coordination component for pack hunting AI.
/// Assigns entities to squads with specific tactical roles.
/// </summary>
public struct SquadComponent
{
    /// <summary>Unique squad identifier. -1 = unassigned.</summary>
    public int SquadId;
    
    /// <summary>Role within the squad (Leader, Flanker, Support).</summary>
    public SquadRole Role;
    
    /// <summary>Formation slot index within the squad.</summary>
    public int SlotIndex;
    
    /// <summary>Current maneuver the squad is executing.</summary>
    public SquadManeuver CurrentManeuver;
    
    /// <summary>Timer for maneuver phase transitions.</summary>
    public float ManeuverTimer;
    
    /// <summary>Orbit angle for Orbital Surround maneuver (radians).</summary>
    public float OrbitAngle;
    
    /// <summary>Squad's shared target entity ID (-1 = none).</summary>
    public int SharedTargetId;
    
    /// <summary>Squad HP ratio threshold for pack retreat.</summary>
    public float RetreatThreshold;

    public SquadComponent()
    {
        SquadId = -1;
        Role = SquadRole.Flanker;
        SlotIndex = 0;
        CurrentManeuver = SquadManeuver.None;
        ManeuverTimer = 0;
        OrbitAngle = 0;
        SharedTargetId = -1;
        RetreatThreshold = 0.3f;
    }
}

public enum SquadRole
{
    Leader,     // Calls maneuvers, leads charge
    Flanker,    // Positions to sides/rear of target
    Support     // Stays at range, provides covering fire
}

public enum SquadManeuver
{
    None,               // Free movement
    OrbitalSurround,    // Circle-strafe at optimal range
    Flanking,           // Cross-product escape to get behind
    PackRetreat,        // Coordinated fallback
    Converge            // All members collapse on target
}
