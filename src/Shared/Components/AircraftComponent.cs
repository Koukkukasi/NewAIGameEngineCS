using System.Numerics;
using Arch.Core;

namespace Shared.Components;

public enum AircraftState
{
    Launching,   // Rising from carrier deck
    Flying,      // En route to target at altitude
    Scouting,    // Searching for enemy fleet ✈️🔭
    Diving,      // Dive bombing — nose down toward target! ✈️💣
    PullingUp,   // Pulling out of dive after bomb release
    Attacking,   // Bomb drop moment
    Returning,   // Flying back to carrier
    Crashing     // Shot down — spiraling toward the sea 🔥
}

public struct AircraftComponent
{
    public int CarrierEntityId;
    public int FleetId;
    public FactionType Faction;
    public AircraftState State;
    public Entity TargetEntity;
    public float BombDamage;
    public float Speed;
    public float BombCooldown;
    public float FlightAltitude;
    public float DiveStartAltitude;
    public Vector3 CarrierLastPos;
    public Vector3 LaunchDir;
    public float LaunchTimer;
    public bool IsTorpedoBomber;  // true = low-level torpedo run, false = high-altitude dive bomb
    public bool IsFighter;        // true = Corsair air-to-air fighter (no bombs)
    public bool IsScout;          // true = PBY Catalina long-range scout patrol
    public Vector3 HomeBasePos;   // Atoll position for land-based RTB
    public float Fuel;            // Fuel remaining (0-100%)
    public int BombsRemaining;    // Bombs/torpedoes left

    public AircraftComponent(int carrierEntityId, int fleetId, FactionType faction, Vector3 carrierPos, Vector3 launchDir = default, bool isTorpedoBomber = false)
    {
        CarrierEntityId = carrierEntityId;
        FleetId = fleetId;
        Faction = faction;
        State = AircraftState.Launching;
        TargetEntity = Entity.Null;
        IsTorpedoBomber = isTorpedoBomber;
        IsFighter = false;
        IsScout = false;
        BombDamage = isTorpedoBomber ? 200.0f : 150.0f;  // Torpedoes hit harder
        Speed = isTorpedoBomber ? 250.0f : 300.0f;       // Torpedo bombers are slower
        BombCooldown = 0;
        FlightAltitude = isTorpedoBomber ? 25.0f : 200.0f; // Low vs HIGH
        DiveStartAltitude = FlightAltitude;
        CarrierLastPos = carrierPos;
        HomeBasePos = carrierPos;
        LaunchDir = launchDir == default ? Vector3.UnitZ : Vector3.Normalize(launchDir);
        LaunchTimer = 0;
        Fuel = 100.0f;
        BombsRemaining = isTorpedoBomber ? 2 : 3;
    }

    /// <summary>Fighter constructor — Corsair land-based from atoll</summary>
    public static AircraftComponent CreateFighter(int fleetId, FactionType faction, Vector3 homeBase)
    {
        return new AircraftComponent
        {
            CarrierEntityId = 0,
            FleetId = fleetId,
            Faction = faction,
            State = AircraftState.Flying,  // Already airborne (patrol)
            TargetEntity = Entity.Null,
            IsTorpedoBomber = false,
            IsFighter = true,
            BombDamage = 0,
            Speed = 350.0f,                // Corsair was fast
            BombCooldown = 0,
            FlightAltitude = 500.0f,       // High CAP altitude — dive to strafe
            DiveStartAltitude = 500.0f,
            CarrierLastPos = homeBase,
            HomeBasePos = homeBase,
            LaunchDir = Vector3.UnitZ,
            LaunchTimer = 0,
            Fuel = 100.0f,
            BombsRemaining = 0
        };
    }

    /// <summary>PBY Catalina scout — slow, high-altitude, long-range patrol plane</summary>
    public static AircraftComponent CreateScout(int fleetId, FactionType faction, Vector3 launchPos)
    {
        return new AircraftComponent
        {
            CarrierEntityId = 0,
            FleetId = fleetId,
            Faction = faction,
            State = AircraftState.Scouting,  // Starts in scout patrol
            TargetEntity = Entity.Null,
            IsTorpedoBomber = false,
            IsFighter = false,
            IsScout = true,
            BombDamage = 0,
            Speed = 180.0f,                // Catalina was slow (~196 mph)
            BombCooldown = 0,
            FlightAltitude = 800.0f,       // High altitude for maximum visibility
            DiveStartAltitude = 800.0f,
            CarrierLastPos = launchPos,
            HomeBasePos = launchPos,
            LaunchDir = Vector3.UnitZ,
            LaunchTimer = 0,
            Fuel = 100.0f,
            BombsRemaining = 0
        };
    }
}

