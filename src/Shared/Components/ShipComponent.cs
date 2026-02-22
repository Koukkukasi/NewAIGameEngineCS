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

        // --- 🌊 SUBMARINE STEALTH ---
        public bool IsSubmerged;      // Currently underwater
        public float SubmergeTimer;   // Time until re-submerge (0 = submerged)
        public float SubmergedAlpha;  // Render opacity (0.15 = ghostly, 1.0 = surfaced)

        // --- 💀 SINKING SEQUENCE ---
        public bool IsSinking;        // Ship is currently sinking (dead, playing animation)
        public float SinkTimer;       // Time elapsed in sinking animation

        // --- 🔥 FIRE SYSTEM ---
        public bool IsOnFire;         // Ship is burning (DOT damage)
        public float FireTimer;       // Remaining fire duration
        public float FireDamageAccum; // Accumulated fire damage for logging

        // --- 📊 FLEET MORALE ---
        public float Morale;          // 0-100%, affects accuracy + speed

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
            
            // All ships start with full morale
            Morale = 100.0f;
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
