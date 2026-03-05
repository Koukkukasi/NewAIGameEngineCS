using System;
using System.Collections.Generic;

namespace Shared.Components
{
    /// <summary>
    /// 🛫 Carrier flight deck & hangar operations.
    /// Tracks aircraft capacity, rearming queue, and launch readiness.
    /// Attached to Carrier-type ship entities.
    /// </summary>
    public struct CarrierDeck
    {
        // --- CAPACITY ---
        public int MaxAircraft;       // Total hangar + deck capacity (bombers + fighters)
        public int AircraftInHangar;  // Currently below deck (rearming/stored)
        public int AircraftOnDeck;    // Ready to launch (armed, fueled)
        public int AircraftAirborne;  // Currently in the air

        // --- REARM QUEUE ---
        public float RearmTimer;      // Time remaining until next aircraft is re-armed (seconds)
        public int RearmQueueCount;   // Number of aircraft waiting to be re-armed

        // --- LAUNCH ---
        public float LaunchCooldown;  // Time between launches (seconds remaining)
        public bool DeckClear;        // Flight deck is clear for launch operations

        // --- DAMAGE EFFECTS ---
        public bool DeckDamaged;      // Flight deck hit — launches disabled until repaired
        public float DeckRepairTimer; // Time until deck repairs complete

        /// <summary>Total aircraft (hangar + deck + airborne)</summary>
        public int TotalAircraft => AircraftInHangar + AircraftOnDeck + AircraftAirborne;

        /// <summary>Can we launch right now?</summary>
        public bool CanLaunch => AircraftOnDeck > 0 && LaunchCooldown <= 0 && DeckClear && !DeckDamaged;

        /// <summary>Create a fully-stocked carrier deck</summary>
        public static CarrierDeck Create(int maxAircraft = 12)
        {
            return new CarrierDeck
            {
                MaxAircraft = maxAircraft,
                AircraftInHangar = 0,
                AircraftOnDeck = maxAircraft,    // Start fully armed on deck
                AircraftAirborne = 0,
                RearmTimer = 0,
                RearmQueueCount = 0,
                LaunchCooldown = 0,
                DeckClear = true,
                DeckDamaged = false,
                DeckRepairTimer = 0
            };
        }

        /// <summary>Aircraft launches from deck → airborne</summary>
        public bool TryLaunch()
        {
            if (!CanLaunch) return false;
            AircraftOnDeck--;
            AircraftAirborne++;
            LaunchCooldown = 4.0f; // 4 seconds between launches
            return true;
        }

        /// <summary>Aircraft lands → enters hangar rearm queue</summary>
        public void RecoverAircraft()
        {
            AircraftAirborne = Math.Max(0, AircraftAirborne - 1);
            AircraftInHangar++;
            RearmQueueCount++;
        }

        /// <summary>Aircraft shot down → lost permanently</summary>
        public void AircraftLost()
        {
            AircraftAirborne = Math.Max(0, AircraftAirborne - 1);
            // Not added back — permanently lost
        }

        /// <summary>Tick rearm and repair timers</summary>
        public void Update(float dt)
        {
            // Launch cooldown
            if (LaunchCooldown > 0) LaunchCooldown -= dt;

            // Deck repair
            if (DeckDamaged)
            {
                DeckRepairTimer -= dt;
                if (DeckRepairTimer <= 0)
                {
                    DeckDamaged = false;
                    DeckRepairTimer = 0;
                }
            }

            // Rearming: one aircraft at a time, 15 seconds per aircraft
            if (RearmQueueCount > 0)
            {
                RearmTimer -= dt;
                if (RearmTimer <= 0)
                {
                    // Aircraft rearmed — move from hangar to deck
                    RearmQueueCount--;
                    AircraftInHangar = Math.Max(0, AircraftInHangar - 1);
                    AircraftOnDeck++;
                    RearmTimer = 15.0f; // Next aircraft takes 15 seconds
                }
            }
        }
    }
}
