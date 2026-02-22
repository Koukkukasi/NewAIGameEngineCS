using System;
using System.Collections.Generic;
using System.Numerics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using Engine.ECS.Systems;
using Shared.Components;

namespace MaritimeGame.Systems;

/// <summary>
/// 🧠 AI GAME DIRECTOR — Gemini-powered battle narrator and event driver.
/// Continuously monitors the battle and takes dramatic actions to ensure
/// the best naval engagement ever.
/// </summary>
public class AIDirectorSystem : ISystem
{
    private readonly World _world;
    private float _time;
    private float _nextDirectorTick;
    private float _nextNarration;
    private float _ruleBasedTimer;
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private bool _geminiAvailable = true;
    private int _directorActionsCount;
    private readonly List<string> _pendingNarrations = new();
    private readonly Random _rnd = new();

    // Director state tracking
    private int _reinforcementsSpawned;
    private float _lastHPDeltaRed;
    private float _lastHPDeltaBlue;
    private float _prevRedHP;
    private float _prevBlueHP;
    private string _battlePhase = "OPENING";
    private int _turningPointCount;

    public AIDirectorSystem(World world)
    {
        _world = world;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        _apiKey = "AIzaSyAV3bEXSdQcTbXnjom54U35LOjlsb5I170";
        _nextDirectorTick = 20f; // First Gemini call after 20s
        _nextNarration = 5f;    // First rule-based narration at 5s
        _ruleBasedTimer = 0;
        _prevRedHP = 1f;
        _prevBlueHP = 1f;

        BattleLog.Add("🧠 AI DIRECTOR ONLINE — Analyzing battlefield...", BattleLogType.Critical);
    }

    public void Update(float dt)
    {
        if (BattleState.IsBattleOver) return;
        _time += dt;
        _ruleBasedTimer += dt;

        // ==============================
        // CONSTANT NARRATION — every 8s
        // ==============================
        if (_time >= _nextNarration)
        {
            _nextNarration = _time + 8f + (float)_rnd.NextDouble() * 4f;
            RuleBasedNarration();
        }

        // ==============================
        // GEMINI DIRECTOR — every 30s
        // ==============================
        if (_time >= _nextDirectorTick)
        {
            _nextDirectorTick = _time + 25f + (float)_rnd.NextDouble() * 10f;
            _ = GeminiDirectorTick();
        }

        // ==============================
        // DYNAMIC INTERVENTIONS — every 3s
        // ==============================
        if (_ruleBasedTimer >= 3f)
        {
            _ruleBasedTimer = 0;
            RuleBasedInterventions();
        }

        // Process pending narrations
        lock (_pendingNarrations)
        {
            foreach (var msg in _pendingNarrations)
            {
                BattleLog.Add(msg, BattleLogType.Status);
            }
            _pendingNarrations.Clear();
        }
    }

    // ================================================================
    // 📜 RULE-BASED NARRATION — constant intelligent commentary
    // ================================================================
    private void RuleBasedNarration()
    {
        float redHP = BattleState.RedHPPercent;
        float blueHP = BattleState.BlueHPPercent;
        _lastHPDeltaRed = _prevRedHP - redHP;
        _lastHPDeltaBlue = _prevBlueHP - blueHP;
        _prevRedHP = redHP;
        _prevBlueHP = blueHP;

        // Determine battle phase
        string oldPhase = _battlePhase;
        if (_time < 30f) _battlePhase = "OPENING";
        else if (redHP > 0.7f && blueHP > 0.7f) _battlePhase = "PROBING";
        else if (redHP > 0.4f && blueHP > 0.4f) _battlePhase = "DECISIVE";
        else _battlePhase = "ENDGAME";

        if (oldPhase != _battlePhase)
        {
            string phaseMsg = _battlePhase switch
            {
                "PROBING" => "🧠 Director: Fleets are probing each other's defenses...",
                "DECISIVE" => "🧠 Director: The DECISIVE phase begins! Both fleets committed!",
                "ENDGAME" => "🧠 Director: ENDGAME — One fleet is on the ropes!",
                _ => ""
            };
            if (phaseMsg != "") BattleLog.Add(phaseMsg, BattleLogType.Critical);
        }

        // Momentum narration
        float redMomentum = _lastHPDeltaBlue - _lastHPDeltaRed; // Positive = Red winning
        string[] narrations;

        if (MathF.Abs(redMomentum) < 0.02f)
        {
            narrations = new[]
            {
                "🧠 Both fleets trading blows evenly — this could go either way!",
                "🧠 A fierce exchange! Neither side giving ground!",
                "🧠 Gun crews on both sides pouring fire — stalemate holds!",
                "🧠 The sea burns between the battle lines!",
                "🧠 Shells criss-cross the water as formations hold!",
            };
        }
        else if (redMomentum > 0.05f)
        {
            narrations = new[]
            {
                "🧠 RED FLEET surging forward! Blue line crumbling!",
                "🧠 Red gunners finding their mark — devastating salvos!",
                "🧠 Red admiralty pressing the advantage — brilliant maneuver!",
                "🧠 Blue fleet taking heavy punishment — can they recover?",
                "🧠 RED dominance! Their broadsides are tearing Blue apart!",
            };
        }
        else if (redMomentum < -0.05f)
        {
            narrations = new[]
            {
                "🧠 BLUE FLEET counterattack! Red ships reeling!",
                "🧠 Blue guns roaring — precision fire finding weak points!",
                "🧠 Blue admiralty seizing the initiative!",
                "🧠 Red fleet struggling to maintain formation under fire!",
                "🧠 BLUE ascendant! Their tactics are paying off!",
            };
        }
        else if (redMomentum > 0)
        {
            narrations = new[]
            {
                "🧠 Red fleet has a slight edge — pressing carefully...",
                "🧠 Red shells landing closer to vital systems!",
                "🧠 The battle tilts toward Red — but Blue fights on!",
            };
        }
        else
        {
            narrations = new[]
            {
                "🧠 Blue gaining the upper hand — Red must adapt!",
                "🧠 Blue gunners starting to dominate the exchange!",
                "🧠 Momentum shifting to Blue — Red's line is straining!",
            };
        }

        BattleLog.Add(narrations[_rnd.Next(narrations.Length)], BattleLogType.Status);

        // Kill count commentary
        int totalKills = BattleState.RedKills + BattleState.BlueKills;
        if (totalKills > 0 && totalKills % 3 == 0)
        {
            BattleLog.Add($"🧠 Score: Red {BattleState.RedKills} — Blue {BattleState.BlueKills} kills", BattleLogType.Status);
        }

        // HP% commentary
        if (_battlePhase == "DECISIVE" || _battlePhase == "ENDGAME")
        {
            BattleLog.Add($"🧠 Fleet Strength: Red {(int)(redHP*100)}% — Blue {(int)(blueHP*100)}%", BattleLogType.Status);
        }
    }

    // ================================================================
    // ⚡ RULE-BASED INTERVENTIONS — dynamic gameplay adjustments
    // ================================================================
    private void RuleBasedInterventions()
    {
        float redHP = BattleState.RedHPPercent;
        float blueHP = BattleState.BlueHPPercent;

        // HEROIC LAST STAND — buff the losing fleet's remaining ships
        float losingHP = MathF.Min(redHP, blueHP);
        float winningHP = MathF.Max(redHP, blueHP);
        bool redLosing = redHP < blueHP;

        if (losingHP < 0.3f && winningHP > 0.5f && _time > 60f)
        {
            // Morale rally for the losing side
            int losingFleetBase = redLosing ? 1 : 3;
            var query = new QueryDescription().WithAll<ShipComponent, Health>();
            _world.Query(in query, (ref ShipComponent ship, ref Health h) =>
            {
                if (h.IsDead || ship.IsSinking) return;
                if (FleetHelper.IsRedSide(ship.FleetId) == redLosing)
                {
                    if (ship.Morale < 60f)
                    {
                        ship.Morale = MathF.Min(100f, ship.Morale + 5f);
                    }
                }
            });
        }

        // TURNING POINT DETECTION — dramatic shift in battle
        float delta = MathF.Abs(_lastHPDeltaRed - _lastHPDeltaBlue);
        if (delta > 0.08f && _turningPointCount < 5)
        {
            _turningPointCount++;
            string side = _lastHPDeltaRed > _lastHPDeltaBlue ? "BLUE" : "RED";
            BattleLog.Add($"⚡ TURNING POINT! {side} FLEET seizes the momentum!", BattleLogType.Critical);

            // Camera shake for dramatic turning point
            BattleState.ShakeIntensity = MathF.Max(BattleState.ShakeIntensity, 5f);
            BattleState.ShakeTimer = 0.3f;
        }

        // SPAWN REINFORCEMENTS — if one side is heavily losing after 90s
        if (_time > 90f && losingHP < 0.25f && winningHP > 0.45f && _reinforcementsSpawned < 2)
        {
            SpawnReinforcements(redLosing);
            _reinforcementsSpawned++;
        }
    }

    // ================================================================
    // 🚢 REINFORCEMENTS — spawn fresh ships for the losing side
    // ================================================================
    private void SpawnReinforcements(bool forRed)
    {
        int fleetId = forRed ? 1 : 3;
        FactionType faction = forRed ? FactionType.Red : FactionType.Blue;
        string sideName = forRed ? "RED" : "BLUE";

        // Find average position of surviving fleet
        Vector3 avgPos = Vector3.Zero;
        int count = 0;
        var posQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
        _world.Query(in posQuery, (ref ShipComponent ship, ref Transform t, ref Health h) =>
        {
            if (h.IsDead || ship.IsSinking) return;
            if (FleetHelper.IsRedSide(ship.FleetId) == forRed)
            {
                avgPos += t.Position;
                count++;
            }
        });
        if (count > 0) avgPos /= count;
        else avgPos = forRed ? new Vector3(100000, 2, 92000) : new Vector3(100000, 2, 108000);

        // Spawn behind the fleet line
        Vector3 spawnBase = avgPos + (forRed ? new Vector3(0, 0, -800) : new Vector3(0, 0, 800));

        BattleLog.Add($"🧠⚓ REINFORCEMENTS INBOUND! {sideName} fleet receives fresh warships!", BattleLogType.Critical);
        BattleLog.Add($"🚢 A destroyer squadron arrives to support {sideName}!", BattleLogType.Status);

        // Spawn 2 destroyers and 1 cruiser
        ShipType[] types = { ShipType.Destroyer, ShipType.Destroyer, ShipType.Cruiser };
        for (int i = 0; i < types.Length; i++)
        {
            Vector3 pos = spawnBase + new Vector3((i - 1) * 200f, 0, 0);
            SpawnReinforcementShip(pos, types[i], fleetId, faction);
        }

        _directorActionsCount++;
    }

    private void SpawnReinforcementShip(Vector3 pos, ShipType type, int fleetId, FactionType faction)
    {
        float health = type switch
        {
            ShipType.Cruiser => 800f,
            ShipType.Destroyer => 400f,
            _ => 300f
        };
        float mass = type switch
        {
            ShipType.Cruiser => 15000f,
            ShipType.Destroyer => 2500f,
            _ => 1000f
        };
        Weapon weapon = type switch
        {
            ShipType.Cruiser => new Weapon(WeaponType.LightCannon, 2700f, 300f, 0.6f, 280f),
            ShipType.Destroyer => new Weapon(WeaponType.LightCannon, 1200f, 120f, 0.2f, 250f),
            _ => new Weapon()
        };
        Vector3 colliderSize = type switch
        {
            ShipType.Cruiser => new Vector3(24f, 35f, 205f),
            ShipType.Destroyer => new Vector3(14f, 25f, 115f),
            _ => new Vector3(10f, 10f, 50f)
        };
        string meshId = type switch
        {
            ShipType.Cruiser => "Assets/Models/ship_cruiser_v8.glb",
            ShipType.Destroyer => "Assets/Models/ship_destroyer_v8.glb",
            _ => "Assets/Models/ship_destroyer_v8.glb"
        };

        Vector4 hullColor = faction == FactionType.Red
            ? new Vector4(0.82f, 0.80f, 0.78f, 1.0f)
            : new Vector4(0.25f, 0.28f, 0.35f, 1.0f);

        float yaw = FleetHelper.IsRedSide(fleetId) ? 0 : MathF.PI;

        _world.Create(
           new Transform(pos) { Scale = new Vector3(1.0f), Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0) },
           new MeshRenderer(meshId) { Color = hullColor },
           new RigidBody(BodyType.Dynamic) { Mass = mass },
           new Collider(ColliderType.Box, colliderSize),
           new Health(health),
           new ShipComponent { FleetId = fleetId, Role = ShipRole.Screening, TargetShipEntity = Entity.Null, Type = type, Morale = 100f },
           new Faction(faction),
           new AIBehavior { CurrentState = AIState.Chasing, Aggressiveness = 0.8f }
        );

        // Dramatic spawn VFX — signal flares
        for (int f = 0; f < 3; f++)
        {
            _world.Create(
                new Transform(pos + Vector3.UnitY * 20f + new Vector3((float)_rnd.NextDouble() - 0.5f, 0, (float)_rnd.NextDouble() - 0.5f) * 10f)
                { Scale = new Vector3(5f) },
                new MeshRenderer("sphere") { Color = new Vector4(0.2f, 1f, 0.2f, 0.9f), ShaderId = "unlit" },
                new Particle(Vector3.UnitY * 15f, new Vector4(0, 0, 0, -0.2f), 3f, -0.5f),
                new Lifetime(3f)
            );
        }
    }

    // ================================================================
    // 🤖 GEMINI DIRECTOR — AI-powered battle analysis
    // ================================================================
    private async Task GeminiDirectorTick()
    {
        if (!_geminiAvailable) return;

        try
        {
            string telemetry = $@"Naval Battle Status (t={_time:F0}s):
- Phase: {_battlePhase}
- Red Fleet: {BattleState.RedAlive}/{BattleState.RedTotal} ships, {(int)(BattleState.RedHPPercent*100)}% HP
- Blue Fleet: {BattleState.BlueAlive}/{BattleState.BlueTotal} ships, {(int)(BattleState.BlueHPPercent*100)}% HP
- Kills: Red {BattleState.RedKills} — Blue {BattleState.BlueKills}
- Reinforcements sent: {_reinforcementsSpawned}
- Director actions taken: {_directorActionsCount}";

            string prompt = $@"You are the AI Game Director for a WW2 naval battle simulation.
Your job is to provide DRAMATIC, EXCITING battle commentary.
Analyze this battle telemetry and respond with exactly 2 lines:
Line 1: A dramatic one-sentence battle narration (start with 🧠)
Line 2: A tactical observation or prediction (start with 📡)

Keep each line under 80 chars. Be dramatic, cinematic, and exciting!
Reference specific fleet colors (Red/Blue) and ship types.

{telemetry}";

            var requestBody = new
            {
                contents = new[]
                {
                    new { parts = new[] { new { text = prompt } } }
                },
                generationConfig = new { maxOutputTokens = 150, temperature = 0.9 }
            };

            string json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent?key={_apiKey}";

            var response = await _http.PostAsync(url, content);
            if (response.IsSuccessStatusCode)
            {
                string responseJson = await response.Content.ReadAsStringAsync();
                string? aiText = ExtractGeminiText(responseJson);
                
                if (!string.IsNullOrEmpty(aiText))
                {
                    var lines = aiText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    lock (_pendingNarrations)
                    {
                        foreach (var line in lines)
                        {
                            string trimmed = line.Trim();
                            if (trimmed.Length > 0 && trimmed.Length < 120)
                            {
                                _pendingNarrations.Add(trimmed);
                            }
                        }
                    }
                    _directorActionsCount++;
                    Console.WriteLine($"[AI Director] Gemini responded: {aiText.Substring(0, Math.Min(100, aiText.Length))}");
                }
            }
            else
            {
                Console.WriteLine($"[AI Director] Gemini HTTP {response.StatusCode} — falling back to rules");
                _geminiAvailable = false;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[AI Director] Gemini error: {ex.Message} — falling back to rules");
            _geminiAvailable = false;
        }
    }

    private string? ExtractGeminiText(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("candidates", out var candidates))
            {
                var first = candidates[0];
                if (first.TryGetProperty("content", out var content2))
                {
                    if (content2.TryGetProperty("parts", out var parts))
                    {
                        return parts[0].GetProperty("text").GetString();
                    }
                }
            }
        }
        catch { }
        return null;
    }
}
