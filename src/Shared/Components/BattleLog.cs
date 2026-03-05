using System;
using System.Collections.Generic;
using System.Numerics;

namespace Shared.Components
{
    /// <summary>
    /// Static battle log — combat systems push events here, UISystem reads them.
    /// Thread-safe via lock. Keeps last MAX_ENTRIES visible on screen.
    /// </summary>
    public static class BattleLog
    {
        private static readonly List<BattleLogEntry> _entries = new();
        private static readonly object _lock = new();
        public const int MAX_ENTRIES = 12;

        public static void Add(string message, BattleLogType type = BattleLogType.Info)
        {
            lock (_lock)
            {
                _entries.Add(new BattleLogEntry(message, type, DateTime.Now));
                if (_entries.Count > 50) _entries.RemoveAt(0); // Prevent unbounded growth
            }
        }

        public static List<BattleLogEntry> GetRecent(int count = MAX_ENTRIES)
        {
            lock (_lock)
            {
                int start = Math.Max(0, _entries.Count - count);
                return _entries.GetRange(start, _entries.Count - start);
            }
        }

        public static void Clear()
        {
            lock (_lock) { _entries.Clear(); }
        }
    }

    /// <summary>
    /// Static battle state — written by BattleOutcomeSystem, read by UISystem.
    /// Provides fleet stats, kill feed, and victory info across project boundaries.
    /// </summary>
    public static class BattleState
    {
        // Fleet stats
        public static int RedAlive, RedTotal, BlueAlive, BlueTotal;
        public static float RedHPPercent, BlueHPPercent;
        public static float BattleTime;
        public static int RedKills, BlueKills;

        // 📊 PER-TYPE KILL TRACKING — breakdown by ship class
        private static readonly Dictionary<string, int> _redTypeKills = new(); // Ships Red sank (by type)
        private static readonly Dictionary<string, int> _blueTypeKills = new(); // Ships Blue sank (by type)
        public static int RedAircraftShot, BlueAircraftShot; // AA kills

        /// <summary>Record a ship kill with its type for the score summary</summary>
        public static void RecordShipKill(bool killerIsRed, string shipTypeName)
        {
            var dict = killerIsRed ? _redTypeKills : _blueTypeKills;
            if (dict.ContainsKey(shipTypeName))
                dict[shipTypeName]++;
            else
                dict[shipTypeName] = 1;
        }

        /// <summary>Generate formatted battle summary for end-of-battle HUD</summary>
        public static string GenerateBattleSummary()
        {
            int mins = (int)(BattleTime / 60f);
            int secs = (int)(BattleTime % 60f);
            var sb = new System.Text.StringBuilder();

            sb.AppendLine("══════════════════════════════════════");
            sb.AppendLine($"  BATTLE SUMMARY — {WinnerName} FLEET VICTORIOUS");
            sb.AppendLine("══════════════════════════════════════");
            sb.AppendLine($"  Duration: {mins}m {secs}s");
            sb.AppendLine();

            // Red fleet summary
            sb.AppendLine($"  🔴 RED FLEET: {RedAlive}/{RedTotal} ships surviving ({(int)(RedHPPercent * 100)}% HP)");
            sb.AppendLine($"     Kills: {RedKills}");
            foreach (var kv in _redTypeKills)
                sb.AppendLine($"       • {kv.Value}× {kv.Key}");
            sb.AppendLine();

            // Blue fleet summary
            sb.AppendLine($"  🔵 BLUE FLEET: {BlueAlive}/{BlueTotal} ships surviving ({(int)(BlueHPPercent * 100)}% HP)");
            sb.AppendLine($"     Kills: {BlueKills}");
            foreach (var kv in _blueTypeKills)
                sb.AppendLine($"       • {kv.Value}× {kv.Key}");
            sb.AppendLine();
            sb.AppendLine("══════════════════════════════════════");

            return sb.ToString();
        }

        /// <summary>Reset per-type kill tracking for new battle</summary>
        public static void ResetScoreSummary()
        {
            _redTypeKills.Clear();
            _blueTypeKills.Clear();
            RedAircraftShot = 0;
            BlueAircraftShot = 0;
        }

        // Round tracking (tank mode)
        public static int RoundNumber = 1;
        public static int AxisRoundWins = 0;
        public static int AlliedRoundWins = 0;

        // Battle phase (tank mode)
        public static string CurrentPhase = "APPROACH";

        // Victory
        public static bool IsBattleOver;
        public static string WinnerName = "";

        // ⏱️ Slow-Mo Kill Cam — dramatic time slowdown on capital ship death
        public static float TimeScale = 1.0f;
        public static float SlowMoTimer = 0;

        // 📸 Camera Shake — set by explosions, consumed by CameraSystem
        public static float ShakeIntensity = 0;
        public static float ShakeTimer = 0;

        // Kill feed (last N ship sinkings)
        private static readonly List<string> _killFeed = new();
        private static readonly object _killLock = new();
        public const int MAX_KILL_FEED = 8;

        // Recon / Fog-of-War — scouts must spot enemies before tanks can target them
        private static readonly HashSet<int> _axisSpottedEnemies = new();   // Entity IDs spotted by Axis scouts
        private static readonly HashSet<int> _alliedSpottedEnemies = new(); // Entity IDs spotted by Allied scouts
        private static readonly object _reconLock = new();
        public static bool AxisHasRecon;   // At least one Axis scout alive
        public static bool AlliedHasRecon; // At least one Allied scout alive

        /// <summary>Mark an enemy as spotted by a scout of the given faction.</summary>
        public static void SpotEnemy(FactionType spotter, int enemyEntityId)
        {
            lock (_reconLock)
            {
                if (spotter == FactionType.Red) // Axis scout spots Allied enemy
                    _axisSpottedEnemies.Add(enemyEntityId);
                else
                    _alliedSpottedEnemies.Add(enemyEntityId);
            }
        }

        /// <summary>Check if a faction's tanks can see a given enemy (has been spotted by their scouts).</summary>
        public static bool IsEnemySpotted(FactionType myFaction, int enemyEntityId)
        {
            lock (_reconLock)
            {
                // If no scouts alive for this faction, all targets are visible (fallback)
                if (myFaction == FactionType.Red)
                    return !AxisHasRecon || _axisSpottedEnemies.Contains(enemyEntityId);
                else
                    return !AlliedHasRecon || _alliedSpottedEnemies.Contains(enemyEntityId);
            }
        }

        public static void ClearRecon()
        {
            lock (_reconLock)
            {
                _axisSpottedEnemies.Clear();
                _alliedSpottedEnemies.Clear();
                AxisHasRecon = false;
                AlliedHasRecon = false;
            }
        }

        /// <summary>Clear spotted enemy sets WITHOUT resetting HasRecon flags.
        /// Used by TankCommsSystem each frame to rebuild the spotted list.</summary>
        public static void ClearSpottedOnly()
        {
            lock (_reconLock)
            {
                _axisSpottedEnemies.Clear();
                _alliedSpottedEnemies.Clear();
            }
        }

        // ═══ SHARED INTEL — enemy positions broadcast by scouts ═══
        private static readonly Dictionary<int, IntelReport> _axisIntel = new();   // Enemy entity ID -> last known position
        private static readonly Dictionary<int, IntelReport> _alliedIntel = new();
        private static readonly object _intelLock = new();

        /// <summary>Broadcast enemy position to faction. Called by scouts/recon when they detect an enemy.</summary>
        public static void BroadcastIntel(FactionType faction, int enemyEntityId, Vector3 position, string enemyTypeName)
        {
            lock (_intelLock)
            {
                var report = new IntelReport(position, enemyTypeName, DateTime.Now);
                if (faction == FactionType.Red)
                    _axisIntel[enemyEntityId] = report;
                else
                    _alliedIntel[enemyEntityId] = report;
            }
        }

        /// <summary>Get all known enemy positions for a faction.</summary>
        public static Dictionary<int, IntelReport> GetIntel(FactionType faction)
        {
            lock (_intelLock)
            {
                return new Dictionary<int, IntelReport>(
                    faction == FactionType.Red ? _axisIntel : _alliedIntel);
            }
        }

        /// <summary>Get last known position of a specific enemy, if available.</summary>
        public static bool TryGetEnemyPosition(FactionType myFaction, int enemyEntityId, out Vector3 position)
        {
            lock (_intelLock)
            {
                var intel = myFaction == FactionType.Red ? _axisIntel : _alliedIntel;
                if (intel.TryGetValue(enemyEntityId, out var report))
                {
                    position = report.Position;
                    return true;
                }
                position = Vector3.Zero;
                return false;
            }
        }

        public static void ClearIntel()
        {
            lock (_intelLock)
            {
                _axisIntel.Clear();
                _alliedIntel.Clear();
            }
        }

        public static void AddKill(string message)
        {
            lock (_killLock)
            {
                _killFeed.Add(message);
                if (_killFeed.Count > MAX_KILL_FEED) _killFeed.RemoveAt(0);
            }
        }

        public static List<string> GetKillFeed()
        {
            lock (_killLock)
            {
                return new List<string>(_killFeed);
            }
        }
    }

    public enum BattleLogType
    {
        Info,       // General
        Hit,        // Ship hit
        Sunk,       // Ship destroyed
        Launch,     // Torpedo/aircraft launch
        Stealth,    // Sub surfaced/submerged
        Critical,   // Critical damage
        Status      // Fire, ammo, morale events
    }

    public struct BattleLogEntry
    {
        public string Message;
        public BattleLogType Type;
        public DateTime Timestamp;
        
        public BattleLogEntry(string message, BattleLogType type, DateTime timestamp)
        {
            Message = message;
            Type = type;
            Timestamp = timestamp;
        }
    }

    /// <summary>
    /// Intel report — snapshot of an enemy's last known position.
    /// </summary>
    public struct IntelReport
    {
        public Vector3 Position;
        public string TypeName;
        public DateTime Timestamp;

        public IntelReport(Vector3 position, string typeName, DateTime timestamp)
        {
            Position = position;
            TypeName = typeName;
            Timestamp = timestamp;
        }
    }

    // ═══════════════════════════════════════════════════════
    // RADIO COMMS LOG — faction radio chatter shown in UI
    // ═══════════════════════════════════════════════════════

    public enum CommsLogType
    {
        Contact,    // Enemy spotted
        Intel,      // Position update
        Engage,     // Engaging target
        Warning,    // Under fire
        Retreat,    // Falling back
        Kill,       // Target destroyed
        Status      // General radio chatter
    }

    public struct CommsEntry
    {
        public string Callsign;
        public string Message;
        public CommsLogType Type;
        public FactionType Faction;
        public DateTime Timestamp;

        public CommsEntry(string callsign, string message, CommsLogType type, FactionType faction)
        {
            Callsign = callsign;
            Message = message;
            Type = type;
            Faction = faction;
            Timestamp = DateTime.Now;
        }
    }

    /// <summary>
    /// Static radio comms log — scouts and tanks broadcast intel here, UISystem reads for display.
    /// Thread-safe. Stores last 20 messages.
    /// </summary>
    public static class CommsLog
    {
        private static readonly List<CommsEntry> _entries = new();
        private static readonly object _lock = new();
        public const int MAX_ENTRIES = 20;

        public static void Add(string callsign, string message, CommsLogType type, FactionType faction)
        {
            lock (_lock)
            {
                _entries.Add(new CommsEntry(callsign, message, type, faction));
                if (_entries.Count > 60) _entries.RemoveAt(0);
            }
        }

        public static List<CommsEntry> GetRecent(int count = 8)
        {
            lock (_lock)
            {
                int start = Math.Max(0, _entries.Count - count);
                return _entries.GetRange(start, _entries.Count - start);
            }
        }

        /// <summary>Get recent comms for a specific faction only.</summary>
        public static List<CommsEntry> GetFactionRecent(FactionType faction, int count = 8)
        {
            lock (_lock)
            {
                var result = new List<CommsEntry>();
                for (int i = _entries.Count - 1; i >= 0 && result.Count < count; i--)
                {
                    if (_entries[i].Faction == faction)
                        result.Add(_entries[i]);
                }
                result.Reverse();
                return result;
            }
        }

        public static void Clear()
        {
            lock (_lock) { _entries.Clear(); }
        }
    }
}
