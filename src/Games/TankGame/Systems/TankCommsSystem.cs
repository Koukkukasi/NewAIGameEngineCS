using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Engine.ECS.Systems;
using Shared.Components;

namespace TankGame.Systems;

/// <summary>
/// Radio Communications System — scouts spot enemies and broadcast intel to their faction.
/// Tanks can then use shared intel to acquire targets beyond their direct vision.
/// Generates radio chatter messages for the comms log.
/// </summary>
public class TankCommsSystem : ISystem
{
    private readonly World _world;
    private float _scanTimer = 0;
    private const float SCAN_INTERVAL = 1.5f; // Scouts scan every 1.5 seconds
    private float _commsTimer = 0;
    private const float COMMS_INTERVAL = 5f; // Radio status chatter every 5 seconds

    // Track which enemies have already been reported (prevent spam)
    private readonly HashSet<int> _axisReported = new();
    private readonly HashSet<int> _alliedReported = new();

    // Grid reference system for radio messages
    private static readonly string[] _gridLetters = { "A", "B", "C", "D", "E", "F", "G", "H" };

    public TankCommsSystem(World world)
    {
        _world = world;
        Console.WriteLine("[COMMS] 📻 Radio Communications System online");
    }

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        _commsTimer += dt;
        _scanTimer += dt;

        // ═══ SCOUT RECON SCAN — runs EVERY FRAME so tanks always have intel ═══
        PerformReconScan();

        // ═══ RADIO CHATTER — throttled to prevent spam ═══
        if (_scanTimer >= SCAN_INTERVAL)
        {
            _scanTimer = 0;
            // Radio reports are generated inside PerformReconScan based on _scanTimer
        }

        // ═══ PERIODIC STATUS REPORTS ═══
        if (_commsTimer >= COMMS_INTERVAL)
        {
            _commsTimer = 0;
            GenerateStatusChatter();
        }

        // ═══ COMBAT COMMS ═══
        GenerateCombatComms(dt);
    }

    /// <summary>
    /// Scouts scan for enemies within their ScoutScanRange and broadcast positions.
    /// Runs every frame — spotted list is rebuilt fresh each time so stale data never persists.
    /// </summary>
    private void PerformReconScan()
    {
        // IMPORTANT: Don't call ClearRecon() here — it wipes AxisHasRecon/AlliedHasRecon flags
        // Instead, clear the SPOTTED SET only, then rebuild it this frame
        // This is safe because we re-spot everything every frame
        BattleState.ClearSpottedOnly();

        var scoutQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();
        var enemyQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();

        // Collect all scouts
        var scouts = new List<(Entity entity, TankComponent tank, Vector3 pos, FactionType faction, string callsign)>();
        _world.Query(in scoutQuery, (Entity e, ref TankComponent tank, ref Transform t, ref Health h, ref Faction f) =>
        {
            if (h.IsDead || tank.IsDestroyed) return;
            if (!tank.IsScout) return;

            // Mark faction as having recon capability
            if (f.Type == FactionType.Red)
                BattleState.AxisHasRecon = true;
            else
                BattleState.AlliedHasRecon = true;

            string callsign = f.Type == FactionType.Red
                ? $"Aufklärer-{tank.PlatoonId}"
                : $"Recon-{tank.PlatoonId}";

            scouts.Add((e, tank, t.Position, f.Type, callsign));
        });

        // Collect all enemies
        var enemies = new List<(Entity entity, TankComponent tank, Vector3 pos, FactionType faction)>();
        _world.Query(in enemyQuery, (Entity e, ref TankComponent tank, ref Transform t, ref Health h, ref Faction f) =>
        {
            if (h.IsDead || tank.IsDestroyed) return;
            enemies.Add((e, tank, t.Position, f.Type));
        });

        // Each scout scans for enemies within range
        foreach (var scout in scouts)
        {
            int spotsThisCycle = 0;
            foreach (var enemy in enemies)
            {
                if (enemy.faction == scout.faction) continue; // Skip friendlies

                float dist = Vector3.Distance(scout.pos, enemy.pos);
                if (dist > scout.tank.ScoutScanRange) continue;

                // Spotted! Mark in BattleState
                BattleState.SpotEnemy(scout.faction, enemy.entity.Id);

                // Broadcast position intel
                string enemyTypeName = GetTankTypeName(enemy.tank.Type);
                BattleState.BroadcastIntel(scout.faction, enemy.entity.Id, enemy.pos, enemyTypeName);

                // Generate "contact" radio message (only for newly spotted)
                var reportedSet = scout.faction == FactionType.Red ? _axisReported : _alliedReported;
                if (!reportedSet.Contains(enemy.entity.Id))
                {
                    reportedSet.Add(enemy.entity.Id);
                    string gridRef = GetGridReference(enemy.pos);
                    string bearing = GetBearing(scout.pos, enemy.pos);
                    int distRounded = (int)(dist / 100) * 100;

                    CommsLog.Add(scout.callsign,
                        $"CONTACT! {enemyTypeName} at {gridRef}, bearing {bearing}, {distRounded}m",
                        CommsLogType.Contact, scout.faction);

                    spotsThisCycle++;
                }
            }

            // Summarize if scout spotted multiple
            if (spotsThisCycle > 2)
            {
                CommsLog.Add(scout.callsign,
                    $"Multiple contacts! {spotsThisCycle} enemy units in sector",
                    CommsLogType.Intel, scout.faction);
            }
        }

        // Clean up reported enemies that are destroyed
        CleanDeadFromReported();
    }

    /// <summary>
    /// Generate combat comms when tanks engage or take fire.
    /// </summary>
    private void GenerateCombatComms(float dt)
    {
        var query = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();

        _world.Query(in query, (Entity e, ref TankComponent tank, ref Transform t, ref Health h, ref Faction f) =>
        {
            if (h.IsDead || tank.IsDestroyed) return;
            if (tank.IsScout || tank.IsInfantry) return; // Only tank radio chatter

            // Engaging broadcast — when tank acquires a target and fires
            if (tank.JustFired && tank.TargetTank != Entity.Null)
            {
                // Throttle: only broadcast occasionally (reuse ReloadTimer cycle)
                if (tank.ReloadTimer > tank.ReloadTime * 0.95f) // Just started reload = just fired
                {
                    string callsign = f.Type == FactionType.Red
                        ? $"Panzer-{tank.PlatoonId}"
                        : $"Tank-{tank.PlatoonId}";

                    if (_world.IsAlive(tank.TargetTank) && _world.Has<TankComponent>(tank.TargetTank))
                    {
                        ref var targetTank = ref _world.Get<TankComponent>(tank.TargetTank);
                        string targetName = GetTankTypeName(targetTank.Type);
                        CommsLog.Add(callsign,
                            $"Engaging {targetName}!",
                            CommsLogType.Engage, f.Type);
                    }
                }
            }

            // Under fire broadcast — when health drops significantly
            if (h.Current < h.Max * 0.5f && h.Current > h.Max * 0.45f)
            {
                string callsign = f.Type == FactionType.Red
                    ? $"Panzer-{tank.PlatoonId}"
                    : $"Tank-{tank.PlatoonId}";
                CommsLog.Add(callsign,
                    "Taking heavy fire! Requesting support!",
                    CommsLogType.Warning, f.Type);
            }
        });
    }

    /// <summary>
    /// Periodic status chatter — alive counts, phase updates.
    /// </summary>
    private void GenerateStatusChatter()
    {
        // Count alive units per faction
        int axisAlive = 0, alliedAlive = 0;
        var query = new QueryDescription().WithAll<TankComponent, Health, Faction>();
        _world.Query(in query, (ref TankComponent tank, ref Health h, ref Faction f) =>
        {
            if (h.IsDead || tank.IsDestroyed) return;
            if (f.Type == FactionType.Red) axisAlive++;
            else alliedAlive++;
        });

        // Get intel counts
        var axisIntel = BattleState.GetIntel(FactionType.Red);
        var alliedIntel = BattleState.GetIntel(FactionType.Blue);

        // Only broadcast if there's intel to share
        if (axisIntel.Count > 0)
        {
            CommsLog.Add("HQ-Ost",
                $"{axisIntel.Count} feindliche Ziele erfasst. {axisAlive} eigene Einheiten aktiv.",
                CommsLogType.Status, FactionType.Red);
        }

        if (alliedIntel.Count > 0)
        {
            CommsLog.Add("HQ-West",
                $"{alliedIntel.Count} enemy targets tracked. {alliedAlive} units operational.",
                CommsLogType.Status, FactionType.Blue);
        }
    }

    /// <summary>
    /// Remove destroyed enemies from reported sets to allow re-reporting of new threats.
    /// Clears sets periodically since we can't cheaply check entity liveness by ID alone.
    /// </summary>
    private void CleanDeadFromReported()
    {
        // Every scan cycle, prune reported sets if they grow too large
        // This ensures newly spawned enemies get properly reported
        if (_axisReported.Count > 40) _axisReported.Clear();
        if (_alliedReported.Count > 40) _alliedReported.Clear();
    }

    /// <summary>Convert world position to grid reference (e.g. "D4").</summary>
    private static string GetGridReference(Vector3 pos)
    {
        // Map covers -4000 to +4000 → 8 columns (A-H) and 8 rows (1-8)
        int col = Math.Clamp((int)((pos.X + 4000f) / 1000f), 0, 7);
        int row = Math.Clamp((int)((pos.Z + 4000f) / 1000f), 0, 7) + 1;
        return $"{_gridLetters[col]}{row}";
    }

    /// <summary>Get compass bearing from observer to target.</summary>
    private static string GetBearing(Vector3 from, Vector3 to)
    {
        float dx = to.X - from.X;
        float dz = to.Z - from.Z;
        float angle = MathF.Atan2(dx, dz) * 180f / MathF.PI;
        if (angle < 0) angle += 360f;

        return angle switch
        {
            < 22.5f => "N",
            < 67.5f => "NE",
            < 112.5f => "E",
            < 157.5f => "SE",
            < 202.5f => "S",
            < 247.5f => "SW",
            < 292.5f => "W",
            < 337.5f => "NW",
            _ => "N"
        };
    }

    private static string GetTankTypeName(TankType type) => type switch
    {
        TankType.TigerI => "Tiger I",
        TankType.Panther => "Panther",
        TankType.PanzerIV => "Pz.IV",
        TankType.PanzerIII => "Pz.III",
        TankType.StuGIII => "StuG III",
        TankType.Kubelwagen => "Kübelwagen",
        TankType.Churchill => "Churchill",
        TankType.T34_85 => "T-34/85",
        TankType.Sherman => "Sherman",
        TankType.Firefly => "Firefly",
        TankType.Cromwell => "Cromwell",
        TankType.WillysJeep => "Willys Jeep",
        TankType.Flak88 => "88mm Flak",
        TankType.QF17Pdr => "17-Pdr",
        TankType.InfantryMG42 => "MG42 Nest",
        TankType.InfantryBren => "Bren Team",
        TankType.InfantryPanzerfaust => "Panzerfaust Team",
        TankType.InfantryPIAT => "PIAT Team",
        _ => "Unknown"
    };
}
