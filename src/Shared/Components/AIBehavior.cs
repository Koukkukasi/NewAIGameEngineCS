using MemoryPack;
using System.Numerics;

namespace Shared.Components
{
    public enum AIState
    {
        Searching,
        Chasing,
        Flanking,
        Retreating,
        SolvingPuzzle // AI prioritizes pressure plates 🔘🧠
    }

    // Dynamic Roles for adaptive AI behavior 🎭
    public enum AIRole
    {
        Hunter,      // Combat focused - seeks and attacks enemies
        Scavenger,   // Collection focused - collects loot, health, diamonds
        Defender,    // Survival focused - protects ally, suppressive fire
        Scout,       // Discovery focused - explores new areas, finds pickups
        Berserker,   // Aggressive - high-risk attacks, ignores danger
        Tactical     // Naval/RTS Focus - coordinated maneuvers (e.g. Crossing the T)
    }

    public partial struct AIBehavior
    {
        public AIState CurrentState;
        public float StateTime; // How long have we been in this state?
        public float Aggressiveness; // Attack frequency ⚔️
        
        // Dynamic Role System 🎭
        public AIRole CurrentRole;
        public float RoleTimer;  // Time in current role
        public float RoleSwitchCooldown; // Minimum time between switches
        
        // Tactical Movement 🛸
        public int StrafeDirection; // -1 or 1
        public float StrafeTimer;
        public Vector3 JitterOffset;
        public float StuckTimer; // Detects if AI is stationary 🛑
        public float DecisionTimer; // Prevents "Lunatic" rapid-decision jitter 🧠🛡️

        // Formation System 🐺
        public Vector3 FormationTarget;  // Position to move to in formation
        public bool HasFormationTarget;  // Whether formation target is active
        public bool IsInFormation;       // Currently coordinating with squad
        public int SquadId;              // Which squad this agent belongs to
        public bool IsSquadLeader;       // Is this agent leading the squad

        // Adaptive Learning 🧠📚
        public int KillsThisLife;        // Kills before dying
        public int DeathsTotal;          // Total deaths
        public float AggressiveKillRatio; // % of kills from aggressive play
        public float DefensiveKillRatio;  // % of kills from defensive play
        public float PreferredEngageDistance; // Learned optimal distance
        public float SuccessfulStrafeDir;    // Which strafe direction works better
        
        // Personality Traits (evolve based on outcomes) 🎭
        public float BraveryScore;       // High = pushes forward, Low = retreats
        public float AccuracyConfidence; // High = takes long shots, Low = gets close
        public float TeamworkScore;      // High = stays in formation, Low = flanks solo
        
        // 🧠 Advanced Survival Intelligence
        public float DodgeCooldown;      // Cooldown between dodges
        public float LastDamageTime;     // When last took damage
        public float HealthAtEngageStart; // HP when started current fight
        public int DodgeDirection;       // Learned dodge preference (-1 or 1)
        public bool ShieldBrokenRetreat; // True = retreat when shield gone
        public float EngagementScore;    // Track if current fight is going well

        public AIBehavior(AIState initialState = AIState.Searching, AIRole initialRole = AIRole.Hunter)
        {
            CurrentState = initialState;
            StateTime = 0;
            Aggressiveness = 1.0f;
            CurrentRole = initialRole;
            RoleTimer = 0;
            RoleSwitchCooldown = 0;
            StrafeDirection = 1;
            StrafeTimer = 0;
            JitterOffset = Vector3.Zero;
            StuckTimer = 0;
            DecisionTimer = 0;
            // Formation defaults
            FormationTarget = Vector3.Zero;
            HasFormationTarget = false;
            IsInFormation = false;
            SquadId = -1;
            IsSquadLeader = false;
            // Adaptive Learning defaults
            KillsThisLife = 0;
            DeathsTotal = 0;
            AggressiveKillRatio = 0.5f;
            DefensiveKillRatio = 0.5f;
            PreferredEngageDistance = 15f; // Default midrange
            SuccessfulStrafeDir = 0;
            // Personality defaults (neutral)
            BraveryScore = 0.5f;
            AccuracyConfidence = 0.5f;
            TeamworkScore = 0.5f;
            // Advanced Survival
            DodgeCooldown = 0;
            LastDamageTime = 0;
            HealthAtEngageStart = 100;
            DodgeDirection = 1;
            ShieldBrokenRetreat = false;
            EngagementScore = 0;
        }
    }
}
