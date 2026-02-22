using System;
using System.Numerics;
using Arch.Core;

namespace Shared.Components;

// ═══════════════════════════════════════════════════════
// TANK BATTLE — WW2 Armored Warfare Components ⚔️🛡️
// ═══════════════════════════════════════════════════════

public enum TankType
{
    // === AXIS ===
    TigerI,     // Heavy tank, thick armor, 88mm gun
    Panther,    // Medium-heavy, excellent gun, good mobility
    PanzerIV,   // Medium workhorse, 75mm gun
    PanzerIII,  // Light-medium, 50mm gun
    StuGIII,    // Assault gun (no turret), low profile
    Flak88,     // 88mm FlaK/AT gun emplacement (stationary)
    Kubelwagen, // Axis scout car — fast recon, MG34
    InfantryMG42,     // Axis MG nest (stationary)
    InfantryPanzerfaust, // Axis AT infantry (stationary)

    // === ALLIES ===
    Churchill,  // British heavy infantry, 75mm gun, thick armor
    T34_85,     // Soviet medium, 85mm gun, fast
    Sherman,    // American medium, reliable
    Firefly,    // British Sherman variant, 17-pounder gun
    Cromwell,   // British cruiser tank, fast
    WillysJeep, // Allied scout jeep — fast recon, .50cal
    QF17Pdr,    // 17-pounder AT gun emplacement (stationary)
    InfantryBren,     // Allied MG team (stationary)
    InfantryPIAT      // Allied AT infantry (stationary)
}

public enum CommanderPersonality
{
    Blitzkrieg,   // Guderian — aggressive spearhead, fast advance
    DesertFox,    // Rommel — flanking and deception
    DeepBattle,   // Zhukov — mass assault, attrition
    BoldCharge,   // Patton — bold exploitation, rapid advance
    Methodical    // Montgomery — cautious, methodical advance
}

public enum TacticalState
{
    Advancing,    // Moving toward formation target
    Halted,       // Stopped, aiming — best accuracy
    Engaging,     // Firing from halt, will resume after shots
    Flanking,     // Moving to side position
    Scouting      // Scout vehicle — racing forward to spot enemies
}

public struct TankComponent
{
    public TankType Type;
    public int PlatoonId;       // Platoon grouping (1-10)
    public Entity TargetTank;   // Current engagement target
    public float TurretYaw;     // Current turret rotation (radians)
    public float ReloadTimer;   // Time until next shot
    public int KillCount;       // Kills scored
    public bool IsDestroyed;    // Dead but wreck still visible
    public float WreckTimer;    // Time wreck has been visible
    public float TrackRollSpeed; // Current speed for track animation

    // VFX flags
    public bool JustFired;           // Set by combat, cleared by VFX after spawning flash
    public Vector3 MuzzleWorldPos;   // World-space muzzle position for flash
    public Vector3 FireDirection;    // Direction of the shot for spark spray
    public bool ExplosionSpawned;    // Prevents duplicate death explosions
    public float TrailTimer;         // Throttle track trail spawning
    public float SmokeTimer;         // Burning wreck smoke timer
    public bool SmokeScreenUsed;     // One-time smoke screen deployed

    // Commander (platoon-level)
    public CommanderPersonality Commander;
    public string CommanderName;

    // Per-type stats (set at spawn)
    public float MaxSpeed;      // m/s
    public float TurnRate;      // rad/s
    public float TurretTurnRate;// rad/s
    public float GunRange;      // meters
    public float GunDamage;     // per hit
    public float ReloadTime;    // seconds
    public float ArmorFront;    // mm
    public float ArmorSide;     // mm
    public float Penetration;   // mm at 500m

    // Zone leash — prevents center convergence
    public Vector3 SpawnPosition;    // Where this tank spawned — anchor for zone leash
    public float MaxAdvanceRadius;   // Max distance from spawn (default 2000m)

    // Tactical state
    public TacticalState TacState;   // Current tactical behavior
    public float HaltTimer;          // Time remaining in halt/engage state
    public float EngageTimer;        // Time spent engaging current target
    public float AdvanceCooldown;    // Prevents re-halting during advance (counts down)
    public bool IsAxis => Type <= TankType.InfantryPanzerfaust;
    public bool IsScout => Type == TankType.Kubelwagen || Type == TankType.WillysJeep;
    public bool IsInfantry => Type == TankType.InfantryMG42 || Type == TankType.InfantryBren
                           || Type == TankType.InfantryPanzerfaust || Type == TankType.InfantryPIAT;
    public float ScoutScanRange;     // How far this scout can spot enemies (meters)

    public static TankComponent Create(TankType type) => type switch
    {
        //                      Speed  Turn  Turr    Range   Dmg   Reload  ArmF  ArmS  Pen
        // === AXIS === (Speed ×3 for 12km map, Range ×2 for battlefield visibility)
        TankType.TigerI    => Fill(type, 72f,  1.0f, 1.8f, 2800f, 170f, 3.5f, 100f, 80f, 165f),
        TankType.Panther   => Fill(type, 108f, 1.2f, 2.0f, 3000f, 145f, 3.0f, 80f,  40f, 170f),
        TankType.PanzerIV  => Fill(type, 90f,  1.4f, 2.2f, 2200f, 100f, 2.5f, 50f,  30f, 110f),
        TankType.PanzerIII => Fill(type, 116f, 1.5f, 2.4f, 1800f, 70f,  2.0f, 30f,  20f, 65f),
        TankType.StuGIII   => Fill(type, 90f,  1.0f, 0.0f, 2400f, 125f, 2.8f, 80f,  40f, 140f),
        TankType.Kubelwagen=> Fill(type, 280f, 2.5f, 0.0f, 1000f, 15f, 0.3f,  5f,   5f,   2f),
        TankType.InfantryMG42 => Fill(type, 0f, 0f, 0f, 800f, 8f, 0.15f, 2f, 2f, 3f),
        TankType.InfantryPanzerfaust => Fill(type, 0f, 0f, 0f, 600f, 120f, 6.0f, 2f, 2f, 180f),
        // === ALLIES === (Speed ×3 for 12km map, Range ×2 for battlefield visibility)
        TankType.Churchill => Fill(type, 64f,  0.8f, 1.5f, 2200f, 105f, 3.0f, 152f, 95f, 120f),
        TankType.T34_85    => Fill(type, 126f, 1.6f, 2.2f, 2400f, 130f, 3.0f, 75f,  52f, 140f),
        TankType.Sherman   => Fill(type, 100f, 1.4f, 2.2f, 2200f, 100f, 2.8f, 72f,  48f, 110f),
        TankType.Firefly   => Fill(type, 90f,  1.2f, 2.0f, 3000f, 175f, 3.5f, 72f,  48f, 200f),
        TankType.Cromwell  => Fill(type, 136f, 1.8f, 2.4f, 2000f, 95f,  2.5f, 80f,  44f, 110f),
        TankType.WillysJeep=> Fill(type, 260f, 2.5f, 0.0f, 1000f, 12f, 0.25f, 5f,   5f,   2f),
        TankType.InfantryBren => Fill(type, 0f, 0f, 0f, 700f, 7f, 0.2f, 2f, 2f, 3f),
        TankType.InfantryPIAT => Fill(type, 0f, 0f, 0f, 500f, 100f, 5.5f, 2f, 2f, 150f),
        _ => Fill(type, 90f, 1.2f, 1.8f, 2200f, 100f, 2.5f, 50f, 30f, 100f)
    };

    private static TankComponent Fill(TankType type, float speed, float turn, float turretTurn,
        float range, float dmg, float reload, float armF, float armS, float pen) => new()
    {
        Type = type,
        MaxSpeed = speed,
        TurnRate = turn,
        TurretTurnRate = turretTurn,
        GunRange = range,
        GunDamage = dmg,
        ReloadTime = reload,
        ArmorFront = armF,
        ArmorSide = armS,
        Penetration = pen,
        TargetTank = Entity.Null,
        Commander = CommanderPersonality.Methodical,
        CommanderName = "Unknown",
        ScoutScanRange = (type == TankType.Kubelwagen || type == TankType.WillysJeep) ? 5000f : 0f,
        IsDestroyed = false
    };
}
