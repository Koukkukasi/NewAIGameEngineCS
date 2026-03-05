using System;

namespace Shared.Components
{
    /// <summary>
    /// Fleet ID scheme: 1=Red Ships, 2=Red Aircraft, 3=Blue Ships, 4=Blue Aircraft
    /// </summary>
    public static class FleetHelper
    {
        public static bool IsRedSide(int fleetId) => fleetId <= 2;
        public static bool IsBlueSide(int fleetId) => fleetId >= 3;
        public static bool IsAllied(int a, int b) => IsRedSide(a) == IsRedSide(b);
        public static bool IsEnemy(int a, int b) => !IsAllied(a, b);
        /// <summary>Returns the enemy SHIP fleet (1 or 3)</summary>
        public static int GetEnemyShipFleetId(int myFleetId) => IsRedSide(myFleetId) ? 3 : 1;
        public static string GetFleetLabel(int fleetId) => IsRedSide(fleetId) ? "RED" : "BLU";
    }

    public enum ShipType
    {
        Battleship,  // Capital ship (Bismarck/Yamato class) ⚓
        Cruiser,     // Medium support
        Destroyer,
        TorpedoBoat, // Fast & Agile 🚤
        Submarine,   // Stealthy 🌊
        Carrier      // Aircraft Carrier ✈️
    }

    public enum ShipRole
    {
        Flagship,
        Escort,
        Sticker,
        Screening,  // Destroyer ASW patrol screen
        Atoll       // 🏝️ Static island airfield
    }

    /// <summary>
    /// Admiral-level fleet orders — set by AI brain, read by FleetCommandSystem
    /// </summary>
    public enum FleetOrder
    {
        Advance,        // Full fleet advance toward enemy
        HoldPosition,   // Hold current formation
        Retreat,        // Fall back behind carrier line
        Flank,          // Fast ships flank around enemy
        EscortCarrier   // Rally to protect carrier under attack
    }

    /// <summary>
    /// Submarine depth state — drives SubmarineSystem AI
    /// </summary>
    public enum SubmarineState
    {
        Surfaced,       // Fully visible, can fire deck gun
        PeriscopeDepth, // Semi-visible (alpha=0.3), can fire torpedoes
        Submerged,      // Invisible to surface ships, cannot fire
        CrashDiving,    // Transition: surface → submerged (fast)
        Surfacing       // Transition: submerged → periscope depth
    }

    /// <summary>
    /// Torpedo boat attack phase — drives TorpedoBoatSystem AI
    /// </summary>
    public enum TorpedoBoatState
    {
        Patrolling,     // Orbiting fleet, waiting for target
        Approaching,    // High-speed run toward target
        Launching,      // Firing torpedo salvo
        Retreating      // Zigzag retreat with smoke screen
    }

    /// <summary>
    /// Chain of command rank — Admiral → Squadron Leader → Captain
    /// </summary>
    public enum CommandRank
    {
        Captain,         // Individual ship commander — follows squadron leader
        SquadronLeader,  // Commands a group of same-type ships (e.g. DD squadron)
        Admiral          // Fleet commander — the flagship captain
    }

    public struct ShipComponent
    {
        public ShipType Type;
        public ShipRole Role;
        public int FleetId;
        public Arch.Core.Entity TargetShipEntity;

        public float TurnRadius;
        public float MaxSpeed;
        public float CurrentMomentum;
        public float Acceleration;
        public float Deceleration;

        // --- 🎦 FLEET ORDERS ---
        public FleetOrder CurrentOrder;          // Set by Admiral brain
        public Arch.Core.Entity ProtectTarget;   // Ship to escort/protect (for rally)

        // --- ⛓️ CHAIN OF COMMAND ---
        public CommandRank Rank;                 // Admiral > Squadron Leader > Captain
        public int SquadronId;                   // Which squadron this ship belongs to

        // --- 💨 SMOKE SCREEN TACTICS ---
        public bool IsDeployingSmoke;
        public float SmokeCooldown;
        public float SmokeDuration;
        public float SmokeTimer;      // Elapsed time deploying smoke (auto-disables at 15s)

        // --- 🌊 SUBMARINE STEALTH ---
        public bool IsSubmerged;      // Currently underwater
        public float SubmergeTimer;   // Time until re-submerge (0 = submerged)
        public float SubmergedAlpha;  // Render opacity (0.15 = ghostly, 1.0 = surfaced)
        public SubmarineState SubState;     // Current depth state (SubmarineSystem)
        public int TorpedoesRemaining;      // Torpedo ammo (subs: 6, TB: 4)

        // --- 🚤 TORPEDO BOAT ---
        public TorpedoBoatState TBState;    // Current attack phase
        public float AttackCooldown;        // Seconds until next attack run

        // --- 💀 SINKING SEQUENCE ---
        public bool IsSinking;        // Ship is currently sinking (dead, playing animation)
        public float SinkTimer;       // Time elapsed in sinking animation

        // --- 🔥 FIRE SYSTEM ---
        public bool IsOnFire;         // Ship is burning (DOT damage)
        public float FireTimer;       // Remaining fire duration
        public float FireDamageAccum; // Accumulated fire damage for logging

        // --- 📊 FLEET MORALE ---
        public float Morale;          // 0-100%, affects accuracy + speed

        // --- 🚩 SIGNAL FLAG BUFFS ---
        public float AccuracyBoostTimer; // Remaining time for accuracy boost (from ACCURACY_BOOST signal)
        public float SpeedBoostTimer;    // Remaining time for speed boost (from SPEED_BOOST signal)

        // --- 🛡️ HULL ARMOR ---
        public float Armor;           // 0.0-1.0 damage reduction fraction (0.5 = absorbs 50%)

        public ShipComponent(ShipType type, ShipRole role, int fleetId, float turnRadius, float maxSpeed, float acceleration, float deceleration)
        {
            Type = type;
            Role = role;
            FleetId = fleetId;
            TargetShipEntity = Arch.Core.Entity.Null;
            TurnRadius = turnRadius;
            MaxSpeed = maxSpeed;
            Acceleration = acceleration;
            Deceleration = deceleration;
            CurrentMomentum = 0;

            // Submarines start submerged
            IsSubmerged = (type == ShipType.Submarine);
            SubmergeTimer = 0;
            SubmergedAlpha = (type == ShipType.Submarine) ? 0.15f : 1.0f;
            SubState = (type == ShipType.Submarine) ? SubmarineState.Submerged : SubmarineState.Surfaced;
            TorpedoesRemaining = type switch { ShipType.Submarine => 6, ShipType.TorpedoBoat => 4, _ => 0 };
            TBState = TorpedoBoatState.Patrolling;
            AttackCooldown = 0;
            
            // All ships start with full morale
            Morale = 100.0f;

            // Hull armor — battleships have thickest belt armor
            Armor = type switch
            {
                ShipType.Battleship => 0.50f,   // 50% damage reduction — heavily armored
                ShipType.Cruiser => 0.30f,      // 30% — medium armor belt
                ShipType.Carrier => 0.20f,      // 20% — flight deck armor only
                ShipType.Destroyer => 0.10f,    // 10% — light plating
                ShipType.Submarine => 0.10f,    // 10% — pressure hull
                ShipType.TorpedoBoat => 0.05f,  // 5% — almost none
                _ => 0.0f
            };
        }

        public static ShipComponent CreateBattleship(int fleetId, bool isFlagship = false) => 
            new ShipComponent(ShipType.Battleship, isFlagship ? ShipRole.Flagship : ShipRole.Escort, fleetId, 50.0f, 20.0f, 1.0f, 0.4f);
        
        public static ShipComponent CreateDestroyer(int fleetId, bool isSticker = false) => 
            new ShipComponent(ShipType.Destroyer, isSticker ? ShipRole.Sticker : ShipRole.Escort, fleetId, 20.0f, 50.0f, 4.0f, 2.0f);

        public static ShipComponent CreateTorpedoBoat(int fleetId) => 
            new ShipComponent(ShipType.TorpedoBoat, ShipRole.Escort, fleetId, 15.0f, 60.0f, 8.0f, 4.0f); // Fast & Agile

        public static ShipComponent CreateSubmarine(int fleetId) => 
            new ShipComponent(ShipType.Submarine, ShipRole.Sticker, fleetId, 30.0f, 20.0f, 0.8f, 0.6f); // Slow & Stealthy

        public static ShipComponent CreateCarrier(int fleetId) => 
            new ShipComponent(ShipType.Carrier, ShipRole.Escort, fleetId, 60.0f, 15.0f, 0.6f, 0.3f); // Massive & Slow ✈️
    }
}
