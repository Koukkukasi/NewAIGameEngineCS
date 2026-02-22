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
    }
}
