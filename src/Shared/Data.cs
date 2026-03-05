using System;
using System.Collections.Generic;
using System.Numerics;

namespace Shared
{
    // SENT FROM ENGINE -> AI
    [Serializable]
    public class EngineState
    {
        public long FrameCount { get; set; }
        public float DeltaTime { get; set; }
        
        // The AI needs to know about the agent it controls
        public AgentState? Player { get; set; } = null;
        
        // The AI needs to know about threats and obstacles
        public List<AgentState> Enemies { get; set; } = new();
        public List<ProjectileState> Projectiles { get; set; } = new();
        public List<StructureState> Structures { get; set; } = new();
        public List<PickupState> HealthPacks { get; set; } = new();
        public List<PickupState> AmmoPacks { get; set; } = new();
        public List<CoverState> Covers { get; set; } = new();
        public List<ObjectiveState> Objectives { get; set; } = new();
        
        public RoundInfo Round { get; set; } = new();
        public int MyPlayerId { get; set; }
        public MapState? Map { get; set; }

        // REWARD SIGNALS FOR RL 🧠
        public float LastReward { get; set; }
        public float CumulativeReward { get; set; }

        // ═══ NAVAL BRAIN OBSERVATIONS (Step 2, 4) 🧠🚢 ═══
        /// <summary>Allied ships visible to this brain</summary>
        public List<AgentState> Allies { get; set; } = new();
        /// <summary>Relative bearing to nearest enemy (radians, -PI to PI)</summary>
        public float BearingToNearest { get; set; }
        /// <summary>Distance to nearest enemy (units)</summary>
        public float DistanceToNearest { get; set; }
        /// <summary>Current weapon cooldown remaining (seconds)</summary>
        public float WeaponCooldown { get; set; }
        /// <summary>Damage dealt this frame (for reward shaping)</summary>
        public float DamageDealtThisFrame { get; set; }
        /// <summary>Damage taken this frame (for reward shaping)</summary>
        public float DamageTakenThisFrame { get; set; }
        /// <summary>Number of enemy ships sunk this frame</summary>
        public int ShipsSunkThisFrame { get; set; }
        /// <summary>Number of allied ships still alive</summary>
        public int AlliesAlive { get; set; }
        /// <summary>Number of enemy ships still alive</summary>
        public int EnemiesAlive { get; set; }
        /// <summary>Ship class of the controlled entity</summary>
        public string ShipType { get; set; } = "";
        /// <summary>Fleet membership ID</summary>
        public int FleetId { get; set; }

        // ═══ NEXT-LEVEL: ACTION MASKING + CURRICULUM 🎓 ═══
        /// <summary>Bool array: true = action allowed. Length matches action space. Brain sets masked Q-values to -∞</summary>
        public List<bool>? ActionMask { get; set; }
        /// <summary>Current curriculum difficulty stage (0-4)</summary>
        public int CurriculumStage { get; set; }
        /// <summary>Whether flagship has ammo remaining</summary>
        public bool HasAmmo { get; set; } = true;
        /// <summary>Whether flagship weapon is ready to fire (cooldown ≤ 0)</summary>
        public bool WeaponReady { get; set; }

        // ═══ NAVAL NETWORKING STATE ═══
        // Formation data for client sync — ships, positions, targets
        public List<NavalShipState>? FleetShips { get; set; }
        // Weather sync for clients
        public NavalWeatherState? Weather { get; set; }
        // Spectator view — enables free camera without controlling a fleet
        public bool SpectatorMode { get; set; }
        // Battle result for end-screen
        public string? BattleResult { get; set; }
    }

    /// <summary>Networked ship state for maritime multiplayer sync</summary>
    [Serializable]
    public class NavalShipState
    {
        public int EntityId { get; set; }
        public int FleetId { get; set; }
        public string ShipType { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float HP { get; set; }
        public float MaxHP { get; set; }
        public bool IsSinking { get; set; }
        public bool IsFlagship { get; set; }
        // Formation target for rubber-banding on client
        public float FormTargetX { get; set; }
        public float FormTargetZ { get; set; }
        // Current target entity ID (-1 = none)
        public int TargetEntityId { get; set; } = -1;
    }

    /// <summary>Networked weather state for client sync</summary>
    [Serializable]
    public class NavalWeatherState
    {
        public int SeaState { get; set; }
        public float Visibility { get; set; }
        public float WindSpeed { get; set; }
        public string Phase { get; set; } = "";
    }

    [Serializable]
    public class RoundInfo
    {
        public int RoundCount { get; set; }
        public int PlayerWins { get; set; }
        public int EnemyWins { get; set; }
    }

    [Serializable]
    public class MapState
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public float TileSize { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>(); // 0=Empty, 1=Wall, 2=Door
    }

    [Serializable]
    public class AgentState
    {
        public int Id { get; set; }
        // From Transform.cs
        public Vector3 Position { get; set; }
        public string Rotation { get; set; } = "0";
        
        // From RigidBody.cs
        public Vector3 Velocity { get; set; }
        
        // From Player.cs / Enemy.cs / Health.cs
        public float Health { get; set; }
        public bool IsAlive { get; set; }
        public bool IsCollidingWithWall { get; set; }
        public bool SeesDiamond { get; set; }
        public List<float> LaserEyes { get; set; } = new();
        public List<Vector3> PathNodes { get; set; } = new();

        // RPG Stats 🛡️✨
        public int Level { get; set; }
        public float CurrentXP { get; set; }
        public float MaxXP { get; set; }
    }

    [Serializable]
    public class StructureState
    {
        public int Id { get; set; }
        public Vector3 Position { get; set; }
        public Vector3 Scale { get; set; }
    }

    [Serializable]
    public class ProjectileState
    {
        public int Id { get; set; }
        public Vector3 Position { get; set; }
        public Vector3 Velocity { get; set; }
    }

    [Serializable]
    public class PickupState
    {
        public int Id { get; set; }
        public Vector3 Position { get; set; }
        public bool IsAvailable { get; set; }
    }

    [Serializable]
    public class CoverState
    {
        public int Id { get; set; }
        public Vector3 Position { get; set; }
        public Vector3 Scale { get; set; }
    }

    [Serializable]
    public class ObjectiveState
    {
        public int Id { get; set; }
        public Vector3 Position { get; set; }
        public float Health { get; set; }
        public float MaxHealth { get; set; }
    }

    // SENT FROM AI -> ENGINE
    [Serializable]
    public class AICommand
    {
        // "I want to move here"
        public Vector2 MoveInput { get; set; } // X, Y movement
        
        // "I want to look/aim here"
        public Vector3 LookDirection { get; set; }
        
        // Actions
        public bool Shoot { get; set; }
        public bool Jump { get; set; }
        public bool Build { get; set; }
        public bool Dash { get; set; } // 🏃 Dash ability (invulnerable teleport)

        // NEW: The "Mood" of the AI (R, G, B)
        public Vector3? DebugColor { get; set; }

        // ═══ NAVAL BRAIN COMMANDS (Step 7: Multi-Ship Control) 🧠🚢 ═══
        /// <summary>Direct targeting override — entity ID to prioritize (-1 = auto)</summary>
        public int TargetEntityId { get; set; } = -1;
        /// <summary>Per-ship move commands keyed by entity ID (Step 7: multi-ship control).
        /// When populated, each ship gets individual steering instead of admiral-level control.</summary>
        public Dictionary<int, Vector2>? FleetCommands { get; set; }

        // ═══ NEXT-LEVEL: FLEET MACRO-ACTIONS 🎖️ ═══
        /// <summary>Admiral-level strategic command. Maps to FleetOrder enum.
        /// -1 = use raw movement, 0=Advance, 1=Hold, 2=Retreat, 3=Flank, 4=EscortCarrier, 5=AggressivePush, 6=DefensiveCircle</summary>
        public int FleetMacroAction { get; set; } = -1;
    }
}
