using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.Scene;

/// <summary>
/// Loads a SceneFile and instantiates ECS entities from it.
/// Bridges the data-driven JSON format to runtime game entities.
/// </summary>
public static class SceneLoader
{
    /// <summary>
    /// Load a scene file and spawn all entities into the ECS world.
    /// Returns the number of entities created.
    /// </summary>
    public static int LoadScene(SceneFile scene, World world, Action<string>? log = null)
    {
        log ??= Console.WriteLine;
        int created = 0;
        
        log($"[SceneLoader] Loading scene: '{scene.Name}'");
        
        // 1. Spawn individual entities
        foreach (var def in scene.Entities)
        {
            SpawnEntity(def, world);
            created++;
        }
        
        // 2. Spawn groups (templates at multiple positions)
        foreach (var group in scene.SpawnGroups)
        {
            foreach (var pos in group.Positions)
            {
                var instance = CloneEntityDef(group.Template);
                instance.Position = pos;
                instance.Name ??= group.Name;
                SpawnEntity(instance, world);
                created++;
            }
        }
        
        // 3. Camera
        if (scene.Camera != null)
        {
            SpawnCamera(scene.Camera, world);
            created++;
        }
        
        log($"[SceneLoader] Spawned {created} entities from scene '{scene.Name}'");
        return created;
    }
    
    /// <summary>
    /// Spawn a single entity from its definition.
    /// </summary>
    public static Entity SpawnEntity(EntityDef def, World world)
    {
        var pos = def.GetPosition();
        var rot = def.GetRotation();
        var scale = def.GetScale();
        var color = def.GetColor();
        
        var transform = new Transform(pos) { Rotation = rot, Scale = scale };
        
        // Build component list dynamically
        // We use the archetype pattern: decide what to create based on which fields are set
        
        if (def.Tank != null)
        {
            return SpawnTankEntity(def, transform, color, world);
        }
        else if (def.ModelPath != null)
        {
            return SpawnModelEntity(def, transform, color, world);
        }
        else if (def.MeshId != null)
        {
            return SpawnMeshEntity(def, transform, color, world);
        }
        else
        {
            // Bare entity with just a transform
            return world.Create(transform);
        }
    }
    
    private static Entity SpawnMeshEntity(EntityDef def, Transform transform, Vector4 color, World world)
    {
        var mr = new MeshRenderer(def.MeshId!) { Color = color };
        if (def.ShaderId != null) mr.ShaderId = def.ShaderId;
        
        if (def.Health.HasValue && def.Faction != null)
        {
            var faction = ParseFaction(def.Faction);
            return world.Create(transform, mr, new Health(def.Health.Value), faction);
        }
        
        return world.Create(transform, mr);
    }
    
    private static Entity SpawnModelEntity(EntityDef def, Transform transform, Vector4 color, World world)
    {
        var mc = new ModelComponent(def.ModelPath!, color);
        
        if (def.Health.HasValue && def.Faction != null)
        {
            var faction = ParseFaction(def.Faction);
            
            if (def.AI != null)
            {
                var ai = new AIBehavior
                {
                    IsInFormation = def.AI.IsInFormation,
                    HasFormationTarget = def.AI.HasFormationTarget,
                };
                if (def.AI.FormationTarget != null)
                    ai.FormationTarget = new Vector3(def.AI.FormationTarget[0], def.AI.FormationTarget[1], def.AI.FormationTarget[2]);
                
                if (def.Weapon != null)
                {
                    var weapon = new Weapon(
                        ParseWeaponType(def.Weapon.Type),
                        def.Weapon.Range, def.Weapon.Damage,
                        def.Weapon.ReloadTime, def.Weapon.ProjectileSpeed);
                    return world.Create(transform, mc, new Health(def.Health.Value), faction, ai, weapon);
                }
                return world.Create(transform, mc, new Health(def.Health.Value), faction, ai);
            }
            return world.Create(transform, mc, new Health(def.Health.Value), faction);
        }
        
        return world.Create(transform, mc);
    }
    
    private static Entity SpawnTankEntity(EntityDef def, Transform transform, Vector4 color, World world)
    {
        var td = def.Tank!;
        
        // Visual representation
        MeshRenderer? mr = def.MeshId != null ? new MeshRenderer(def.MeshId) { Color = color } : null;
        ModelComponent? mc = def.ModelPath != null ? new ModelComponent(def.ModelPath, color) : null;
        
        var tank = new TankComponent
        {
            Type = ParseTankType(td.Type),
            PlatoonId = td.PlatoonId,
            MaxSpeed = td.MaxSpeed,
            TurnRate = td.TurnRate,
            TurretTurnRate = td.TurretTurnRate,
            GunRange = td.GunRange,
            GunDamage = td.GunDamage,
            ReloadTime = td.ReloadTime,
            ArmorFront = td.ArmorFront,
            ArmorSide = td.ArmorSide,
            Penetration = td.Penetration,
            Commander = ParseCommander(td.Commander),
            CommanderName = td.CommanderName ?? "Commander",
            TargetTank = Entity.Null,
            TacState = ParseTacState(td.TacState)
        };
        
        var health = new Health(def.Health ?? 200f);
        var faction = ParseFaction(def.Faction ?? "Red");
        
        var ai = new AIBehavior { IsInFormation = true, HasFormationTarget = true };
        if (def.AI != null)
        {
            ai.IsInFormation = def.AI.IsInFormation;
            ai.HasFormationTarget = def.AI.HasFormationTarget;
            if (def.AI.FormationTarget != null)
                ai.FormationTarget = new Vector3(def.AI.FormationTarget[0], def.AI.FormationTarget[1], def.AI.FormationTarget[2]);
        }
        else
        {
            ai.FormationTarget = def.GetPosition();
        }
        
        var weapon = def.Weapon != null
            ? new Weapon(ParseWeaponType(def.Weapon.Type), def.Weapon.Range, def.Weapon.Damage, def.Weapon.ReloadTime, def.Weapon.ProjectileSpeed)
            : new Weapon(WeaponType.Standard, td.GunRange, td.GunDamage, td.ReloadTime, 250f);
        
        if (mr != null)
            return world.Create(transform, mr.Value, health, tank, faction, ai, weapon);
        if (mc != null)
            return world.Create(transform, mc.Value, health, tank, faction, ai, weapon);
        
        // Fallback — tank with no visual (shouldn't happen but safe)
        return world.Create(transform, health, tank, faction, ai, weapon);
    }
    
    private static void SpawnCamera(CameraDef def, World world)
    {
        var pos = new Vector3(def.Position[0], def.Position[1], def.Position[2]);
        var cam = new Camera()
        {
            FieldOfView = def.FieldOfView,
            NearPlane = def.NearPlane,
            FarPlane = def.FarPlane,
            Yaw = def.Yaw,
            Pitch = def.Pitch
        };
        var follow = new CameraFollow()
        {
            Offset = new Vector3(def.FollowOffset[0], def.FollowOffset[1], def.FollowOffset[2]),
            SmoothSpeed = 8f
        };
        
        world.Create(new Transform(pos), cam, follow);
    }
    
    // --- Helpers ---
    
    private static EntityDef CloneEntityDef(EntityDef template)
    {
        // Simple shallow clone via JSON roundtrip
        var json = System.Text.Json.JsonSerializer.Serialize(template);
        return System.Text.Json.JsonSerializer.Deserialize<EntityDef>(json)!;
    }
    
    private static Faction ParseFaction(string name) => name.ToLower() switch
    {
        "red" or "axis" => new Faction(FactionType.Red),
        "blue" or "allied" or "allies" => new Faction(FactionType.Blue),
        _ => new Faction(FactionType.Neutral)
    };
    
    private static TankType ParseTankType(string name) => name switch
    {
        "TigerI" or "Tiger" => TankType.TigerI,
        "Panther" or "PantherG" => TankType.Panther,
        "PanzerIV" => TankType.PanzerIV,
        "PanzerIII" => TankType.PanzerIII,
        "StuGIII" or "StuG" => TankType.StuGIII,
        "T34_85" or "T34" => TankType.T34_85,
        "Sherman" or "M4Sherman" => TankType.Sherman,
        "Firefly" => TankType.Firefly,
        "Cromwell" => TankType.Cromwell,
        "Churchill" => TankType.Churchill,
        _ => TankType.PanzerIV
    };
    
    private static CommanderPersonality ParseCommander(string name) => name.ToLower() switch
    {
        "blitzkrieg" or "aggressive" => CommanderPersonality.Blitzkrieg,
        "desertfox" or "flanking" => CommanderPersonality.DesertFox,
        "deepbattle" or "attrition" => CommanderPersonality.DeepBattle,
        "boldcharge" or "bold" => CommanderPersonality.BoldCharge,
        "methodical" or "cautious" => CommanderPersonality.Methodical,
        _ => CommanderPersonality.Methodical
    };
    
    private static TacticalState ParseTacState(string name) => name switch
    {
        "Advancing" or "Advance" => TacticalState.Advancing,
        "Engaging" or "Engage" => TacticalState.Engaging,
        "Halted" => TacticalState.Halted,
        "Flanking" or "Flank" => TacticalState.Flanking,
        _ => TacticalState.Advancing
    };
    
    private static WeaponType ParseWeaponType(string name) => name.ToLower() switch
    {
        "standard" or "maingun" or "main" => WeaponType.Standard,
        "heavycannon" or "heavy" => WeaponType.HeavyCannon,
        "lightcannon" or "light" => WeaponType.LightCannon,
        "rapid" => WeaponType.Rapid,
        "sniper" => WeaponType.Sniper,
        "torpedo" => WeaponType.Torpedo,
        "antiair" or "aa" => WeaponType.AntiAir,
        _ => WeaponType.Standard
    };
}
