using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Diagnostics;
using Arch.Core;
using Shared.Components;
using Silk.NET.Input;

namespace Engine.ECS.Systems
{
    public class UISystem : ISystem
    {
        private World _world;
        private Rendering.IRenderer _renderer;
        public bool Enabled { get; set; } = true;
        
        /// <summary>
        /// When true, Update() will actually draw UI. When false, only logic runs.
        /// Set to true before calling from Render(), false otherwise.
        /// This prevents double-rendering when UISystem is in both _systems (Step) and Render().
        /// </summary>
        public bool IsRenderPhase { get; set; } = false;
        

        
        // Mode Switch: If true, hides RPG elements (XP, Diamonds) and shows RTS/Naval info 🛳️
        public bool IsTacticalMode { get; set; } = false;
        // Tank Mode: If true, shows tank-specific HUD (Axis vs Allies) 🟢
        public bool IsTankMode { get; set; } = false;
        // Maritime Mode: If true, skips RPG-only UI sections 🚢
        public bool IsMaritimeMode { get; set; } = false;

        // --- 📡 RADAR RADAR SCANNER STATE ---
        private float _radarSweepAngle = 0;
        private System.Collections.Generic.Dictionary<int, float> _radarBlips = new(); // ID -> Strength (Fading)
        private int _radarZoom = 2; // 1=close, 2=medium, 3=far
        private float _radarKeyDebounce = 0;

        // FPS Counter — uses real wall-clock Stopwatch (immune to TimeScale)
        private readonly Stopwatch _fpsStopwatch = Stopwatch.StartNew();
        private int _frameCount = 0;
        private float _displayFps = 0;
        private int _displayMeshes = 0;

        // ⛳ Cached maritime query descriptions (avoids per-frame GC allocations)
        private readonly QueryDescription _maritimeShipHpQuery;
        private readonly QueryDescription _maritimeAircraftCountQuery;
        private readonly QueryDescription _maritimeCameraQuery;
        private readonly QueryDescription _maritimeRadarShipQuery;
        private readonly QueryDescription _maritimeRadarAircraftQuery;
        private readonly QueryDescription _maritimeRadarAtollQuery;
        private readonly QueryDescription _maritimeHPBarShipQuery;
        private readonly QueryDescription _maritimeHPBarCameraQuery;
        private readonly QueryDescription _maritimeFollowLabelCamQuery;

        public UISystem(World world, Rendering.IRenderer renderer)
        {
            _world = world;
            _renderer = renderer;

            // Initialise maritime query cache
            _maritimeShipHpQuery         = new QueryDescription().WithAll<ShipComponent, Health, Faction>();
            _maritimeAircraftCountQuery  = new QueryDescription().WithAll<AircraftComponent, Health>();
            _maritimeCameraQuery         = new QueryDescription().WithAll<Camera, Transform, CameraFollow>();
            _maritimeRadarShipQuery      = new QueryDescription().WithAll<ShipComponent, Transform, Health, Faction>();
            _maritimeRadarAircraftQuery  = new QueryDescription().WithAll<AircraftComponent, Transform, Health>();
            _maritimeRadarAtollQuery     = new QueryDescription().WithAll<ShipComponent, Transform, Health, Faction>();
            _maritimeHPBarShipQuery      = new QueryDescription().WithAll<ShipComponent, Transform, Health, Faction>();
            _maritimeHPBarCameraQuery    = new QueryDescription().WithAll<Camera, Transform, CameraFollow>();
            _maritimeFollowLabelCamQuery = new QueryDescription().WithAll<Camera, Transform, CameraFollow>();
        }

        public void Update(float dt)
        {
            Vector2 screen = _renderer.WindowSize;
            if (!Enabled) return;
            
            // When called from Step() (via _systems list), IsRenderPhase is false → skip entirely.
            // UISystem stays in _systems so Program.cs can find it via OfType<UISystem>().
            // Actual drawing + FPS counting happens only when called from Render().
            if (!IsRenderPhase) return;
            
            if (screen.X <= 0 || screen.Y <= 0) return; 



            lock (_world)
            {
                float roundTime = 0;
                int roundCount = 0;
                int level = 0;

                // 1.5 World Summary (Center Top) 📡
                if (!IsTacticalMode)
                {
                    // --- RPG MODE: Player Slots ---
                    var playerQuery = new QueryDescription().WithAll<Player, Health>();
                    Entity pRed = Entity.Null, pBlue = Entity.Null;
                    _world.Query(in playerQuery, (Entity e, ref Player p, ref Health h) => {
                        if (h.IsDead) return;
                        if (p.Name == "RED" && pRed == Entity.Null) pRed = e;
                        if (p.Name == "BLUE" && pBlue == Entity.Null) pBlue = e;
                    });
                    _drawPlayerSlot(pRed, new Vector2(40, 40), new Vector4(1, 0.2f, 0.2f, 1));
                    _drawPlayerSlot(pBlue, new Vector2(screen.X - 640, 40), new Vector4(0.2f, 0.6f, 1, 1));

                    int enemyCount = 0;
                    _world.Query(new QueryDescription().WithAll<Enemy, Health>(), (ref Health h) => { if (!h.IsDead) enemyCount++; });
                    if (GameEngine.Instance != null)
                    {
                        roundTime = GameEngine.Instance.RoundTime; 
                        roundCount = GameEngine.Instance.RoundCount;
                        level = GameEngine.Instance.CurriculumLevel;
                    }
                    _drawText($"ROUND: {roundCount:D2}", new Vector2(screen.X / 2 - 500, 30), 1.8f, new Vector4(1, 1, 1, 0.9f));
                    _drawText($"SIM-LEVEL: {level:D2}", new Vector2(screen.X / 2 - 180, 30), 1.8f, new Vector4(0, 1, 1, 0.9f));
                    _drawText($"TIME: {roundTime:F1}s", new Vector2(screen.X / 2 + 200, 30), 1.8f, new Vector4(1, 1, 1, 0.9f));
                    _drawText($"HOSTILES: {enemyCount:D2}", new Vector2(screen.X / 2 - 150, 180), 2.0f, new Vector4(1, 0.5f, 0, 1));
                    _drawText("SIMULATION ACTIVE", new Vector2(screen.X / 2 - 280, 110), 2.5f, new Vector4(0, 1, 0.8f, 0.6f));

                    // 📜 MINIQUESTS — Mirrored for both players!
                    float questY = 330;
                    float[] questXs = { 60, screen.X - 580 }; 
                    var questQuery = new QueryDescription().WithAll<Miniquest>();
                    bool anyMainIncomplete = false;

                    _world.Query(in questQuery, (ref Miniquest q) =>
                    {
                        if (q.IsMainQuest && !q.IsCompleted) anyMainIncomplete = true;

                        string qStatus = q.IsCompleted ? "[DONE]" : (q.IsMainQuest ? "[!]" : "[?]");
                        string qLabel = q.IsMainQuest ? "MAIN QUEST" : "MINI QUEST";
                        Vector4 qColor = q.IsCompleted ? new Vector4(0, 1, 0, 1) : (q.IsMainQuest ? new Vector4(1, 0.8f, 0, 1) : new Vector4(0.4f, 1, 0.4f, 1));
                        
                        foreach (float qX in questXs)
                        {
                            _drawText($"{qStatus} {qLabel}", new Vector2(qX, questY), 1.2f, qColor);
                            _drawText(q.Description, new Vector2(qX, questY + 20), 1.0f, q.IsCompleted ? new Vector4(0.5f, 0.5f, 0.5f, 0.8f) : new Vector4(1, 1, 1, 0.9f));
                            
                            string progress = q.IsCompleted ? "COMPLETE" : $"{q.CurrentCount}/{q.TargetCount}";
                            _drawText(progress, new Vector2(qX + 380, questY + 20), 1.0f, qColor);
                        }
                        
                        questY += 60;
                    });

                    // 🏛️ PORTAL UNLOCKED BANNER
                    if (!anyMainIncomplete)
                    {
                        float pulse = 0.5f + 0.5f * MathF.Sin((float)_fpsStopwatch.Elapsed.TotalSeconds * 5f);
                        _drawText(">>> PORTAL UNLOCKED! FIND THE EXIT! <<<", new Vector2(screen.X / 2 - 400, 230), 2.0f, new Vector4(1, 1, 0, pulse));
                    }

                    // 🏰 DUNGEON FLOOR INDICATOR — prominent center display
                    int dungeonFloor = GameStateSystem.DungeonDepth;
                    float floorPulse = 0.8f + 0.2f * MathF.Sin((float)_fpsStopwatch.Elapsed.TotalSeconds * 2f);
                    Vector4 floorColor = new Vector4(0.9f * floorPulse, 0.6f * floorPulse, 0.1f, 1.0f); // Gold pulsing
                    _drawText($"FLOOR {dungeonFloor}", new Vector2(screen.X / 2 + 450, 30), 1.8f, floorColor);

                    // 🏰 FLOOR TRANSITION EFFECT — full-screen flash when descending
                    if (GameStateSystem.FloorTransitionTimer > 0)
                    {
                        GameStateSystem.FloorTransitionTimer -= dt;
                        float alpha = Math.Clamp(GameStateSystem.FloorTransitionTimer / 3.0f, 0, 1);
                        // Dark overlay
                        _renderer.DrawUI(new Vector2(0, 0), screen, new Vector4(0, 0, 0, alpha * 0.6f));
                        // Big FLOOR X banner
                        string floorMsg = $"DESCENDING TO FLOOR {dungeonFloor}...";
                        float bannerScale = 3.0f;
                        float textW = floorMsg.Length * (8 * bannerScale + 2 * bannerScale);
                        _drawText(floorMsg, new Vector2(screen.X / 2 - textW / 2, screen.Y / 2 - 30), bannerScale, new Vector4(1, 0.8f, 0.2f, alpha));
                    }

                    // 🗺️ DUNGEON MINIMAP — bottom-right corner
                    {
                        float mapSize = 450;
                        float mapX = screen.X - mapSize - 15;
                        float mapY = screen.Y - mapSize - 40;
                        float mapPad = 4;
                        
                        // Background
                        _renderer.DrawUI(new Vector2(mapX - mapPad, mapY - mapPad), 
                            new Vector2(mapSize + mapPad * 2, mapSize + mapPad * 2), new Vector4(0.02f, 0.02f, 0.05f, 0.8f));
                        
                        // Draw maze walls from MapCreator data
                        var mapData = Engine.Services.MapCreator.MapData;
                        int mw = Engine.Services.MapCreator.Width;
                        int mh = Engine.Services.MapCreator.Height;
                        if (mapData != null && mw > 0 && mh > 0)
                        {
                            float cellW = mapSize / mw;
                            float cellH = mapSize / mh;
                            // Only draw walls (skip every Nth cell for performance on large maps)
                            int step = Math.Max(1, mw / 80);
                            for (int gx = 0; gx < mw; gx += step)
                            {
                                for (int gz = 0; gz < mh; gz += step)
                                {
                                    if (mapData[gx, gz] == 1) // Wall
                                    {
                                        _renderer.DrawUI(
                                            new Vector2(mapX + gx * cellW, mapY + gz * cellH),
                                            new Vector2(Math.Max(cellW * step, 1), Math.Max(cellH * step, 1)),
                                            new Vector4(0.3f, 0.35f, 0.4f, 0.7f));
                                    }
                                }
                            }
                            
                            float tileSize = Engine.Services.MapCreator.TileSize;
                            
                            // Draw players on minimap
                            _world.Query(new QueryDescription().WithAll<Player, Transform>(), 
                                (ref Player p, ref Transform pt) =>
                            {
                                float px = (pt.Position.X / tileSize) / mw * mapSize;
                                float pz = (pt.Position.Z / tileSize) / mh * mapSize;
                                Vector4 pColor = p.PlayerId == 1 
                                    ? new Vector4(1, 0.2f, 0.2f, 1) : new Vector4(0.2f, 0.5f, 1, 1);
                                _renderer.DrawUI(new Vector2(mapX + px - 3, mapY + pz - 3), new Vector2(6, 6), pColor);
                            });
                            
                            // Draw enemies on minimap (small orange dots)
                            _world.Query(new QueryDescription().WithAll<Enemy, Transform>(), 
                                (ref Transform et) =>
                            {
                                float ex = (et.Position.X / tileSize) / mw * mapSize;
                                float ez = (et.Position.Z / tileSize) / mh * mapSize;
                                _renderer.DrawUI(new Vector2(mapX + ex - 2, mapY + ez - 2), new Vector2(4, 4), 
                                    new Vector4(1, 0.5f, 0, 0.8f));
                            });
                            
                            // Draw exit portal on minimap (bright gold diamond)
                            _world.Query(new QueryDescription().WithAll<ExitPoint, Transform>(), 
                                (ref ExitPoint ep, ref Transform et) =>
                            {
                                float ex = (et.Position.X / tileSize) / mw * mapSize;
                                float ez = (et.Position.Z / tileSize) / mh * mapSize;
                                float pulse = 0.7f + 0.3f * MathF.Sin((float)_fpsStopwatch.Elapsed.TotalSeconds * 4f);
                                Vector4 exitColor = ep.IsActive 
                                    ? new Vector4(1, 0.9f, 0, pulse) : new Vector4(0.5f, 0.5f, 0.5f, 0.5f);
                                _renderer.DrawUI(new Vector2(mapX + ex - 4, mapY + ez - 4), new Vector2(8, 8), exitColor);
                            });
                        }
                        
                        _drawText("MAP", new Vector2(mapX, mapY - 16), 1.0f, new Vector4(0.8f, 0.7f, 0.3f, 0.8f));
                    }
                }
                else if (IsTankMode)
                {
                    // --- TANK BATTLE HEADER --- 🪖
                    roundTime = GameEngine.Instance?.RoundTime ?? 0;
                    // Dark header background bar
                    _renderer.DrawUI(new Vector2(0, 0), new Vector2(screen.X, 75), new Vector4(0.05f, 0.04f, 0.02f, 0.85f));
                    _drawText($"TANK BATTLE  R{BattleState.RoundNumber}", new Vector2(screen.X / 2 - 200, 10), 2.5f, new Vector4(0.9f, 0.7f, 0.2f, 1.0f));
                    _drawText($"TIME: {roundTime:F0}S", new Vector2(screen.X / 2 - 60, 38), 1.5f, new Vector4(1, 1, 1, 0.9f));
                    // Score line
                    string scoreLine = $"AXIS {BattleState.AxisRoundWins} - {BattleState.AlliedRoundWins} ALLIES";
                    _drawText(scoreLine, new Vector2(screen.X / 2 - scoreLine.Length * 4.5f, 55), 1.2f, new Vector4(0.7f, 0.7f, 0.5f, 0.8f));

                    // === AXIS vs ALLIES Strength Bar ===
                    int axisAlive = 0, axisTotal = 0, alliedAlive = 0, alliedTotal = 0;
                    var tankCountQuery = new QueryDescription().WithAll<TankComponent, Health, Faction>();
                    _world.Query(in tankCountQuery, (ref TankComponent tc, ref Health h, ref Faction f) =>
                    {
                        if (f.Type == FactionType.Red) { axisTotal++; if (!h.IsDead) axisAlive++; }
                        else { alliedTotal++; if (!h.IsDead) alliedAlive++; }
                    });

                    float barW = 400;
                    float barH = 18;
                    float totalUnits = axisTotal + alliedTotal;
                    if (totalUnits > 0)
                    {
                        Vector2 barPos = new Vector2(screen.X / 2 - barW / 2, 55);
                        _renderer.DrawUI(barPos - new Vector2(2), new Vector2(barW + 4, barH + 4), new Vector4(0, 0, 0, 0.8f));

                        float axisWidth = barW * ((float)axisAlive / totalUnits);
                        _renderer.DrawUI(barPos, new Vector2(axisWidth, barH), new Vector4(0.8f, 0.6f, 0.15f, 0.9f)); // Axis: dark yellow
                        _renderer.DrawUI(barPos + new Vector2(axisWidth, 0), new Vector2(barW - axisWidth, barH), new Vector4(0.2f, 0.5f, 0.2f, 0.9f)); // Allies: dark green

                        _drawText($"AXIS {axisAlive}/{axisTotal}", barPos + new Vector2(-130, 2), 1.2f, new Vector4(1.0f, 0.8f, 0.3f, 1));
                        _drawText($"ALLIES {alliedAlive}/{alliedTotal}", barPos + new Vector2(barW + 10, 2), 1.2f, new Vector4(0.3f, 0.8f, 0.3f, 1));
                    }

                    // === Tank name labels + HP bars above each tank ===
                    var tankHpQuery = new QueryDescription().WithAll<TankComponent, Health, Transform, Faction>();
                    _world.Query(in tankHpQuery, (ref TankComponent tc, ref Health h, ref Transform t, ref Faction f) =>
                    {
                        if (h.IsDead || tc.IsDestroyed) return;
                        Vector3 worldHPPos = t.Position + Vector3.UnitY * 5.0f;
                        Vector2 screenPos = _renderer.WorldToScreen(worldHPPos);
                        if (screenPos.X < -100 || screenPos.X > screen.X + 100 ||
                            screenPos.Y < -50 || screenPos.Y > screen.Y + 50) return;

                        // Tank name
                        string name = tc.Type switch
                        {
                            TankType.TigerI    => "TIGER I",
                            TankType.Panther   => "PANTHER",
                            TankType.PanzerIV  => "PZ IV",
                            TankType.PanzerIII => "PZ III",
                            TankType.StuGIII   => "STUG III",
                            TankType.Churchill => "CHURCH",
                            TankType.T34_85    => "T-34/85",
                            TankType.Sherman   => "SHERMAN",
                            TankType.Firefly   => "FIREFLY",
                            TankType.Cromwell  => "CROMWELL",
                            TankType.Kubelwagen => "KUBEL",
                            TankType.WillysJeep => "WILLYS",
                            _ => "TANK"
                        };

                        float nameScale = 1.0f;
                        float charW = (8 * nameScale + 2 * nameScale);
                        float labelWidth = name.Length * charW;

                        Vector4 nameColor = f.Type == FactionType.Red
                            ? new Vector4(1.0f, 0.8f, 0.3f, 0.95f)   // Axis: gold
                            : new Vector4(0.3f, 0.7f, 1.0f, 0.95f);  // Allies: blue

                        // Name label background
                        _renderer.DrawUI(
                            new Vector2(screenPos.X - labelWidth / 2 - 3, screenPos.Y - 2),
                            new Vector2(labelWidth + 6, 14),
                            new Vector4(0, 0, 0, 0.5f));

                        // Draw name text
                        _drawText(name, new Vector2(screenPos.X - labelWidth / 2, screenPos.Y), nameScale, nameColor);

                        // Small HP bar below name
                        float oWidth = 40;
                        float oHeight = 3;
                        float barY = screenPos.Y + 16;
                        Vector2 oPos = new Vector2(screenPos.X - oWidth / 2, barY);
                        _renderer.DrawUI(oPos - new Vector2(1), new Vector2(oWidth + 2, oHeight + 2), new Vector4(0, 0, 0, 0.5f));

                        float oPerc = Math.Clamp(h.Current / h.Max, 0, 1);
                        // Faction-colored HP bars: warm gold (Axis) vs cool blue (Allied)
                        Vector4 hpColor = f.Type == FactionType.Red
                            ? new Vector4(1.0f, 0.75f, 0.15f, 0.9f)  // Axis: amber/gold
                            : new Vector4(0.15f, 0.65f, 1.0f, 0.9f); // Allied: sky blue
                        // Darken when low HP
                        if (oPerc < 0.3f)
                            hpColor = new Vector4(hpColor.X * 0.7f, hpColor.Y * 0.4f, hpColor.Z * 0.3f, 0.95f);
                        _renderer.DrawUI(oPos, new Vector2(oWidth * oPerc, oHeight), hpColor);
                    });

                    // === KILL FEED — right side ===
                    var killFeed = BattleState.GetKillFeed();
                    if (killFeed.Count > 0)
                    {
                        float feedX = screen.X - 220;
                        float feedY = 90;
                        
                        // Header
                        _renderer.DrawUI(new Vector2(feedX - 5, feedY - 5), new Vector2(215, 22), new Vector4(0, 0, 0, 0.6f));
                        _drawText("KILL FEED", new Vector2(feedX, feedY), 1.2f, new Vector4(1, 0.3f, 0.2f, 1));
                        feedY += 25;
                        
                        int startIdx = Math.Max(0, killFeed.Count - 6);
                        for (int i = startIdx; i < killFeed.Count; i++)
                        {
                            float alpha = 0.6f + 0.4f * ((float)(i - startIdx) / Math.Max(1, killFeed.Count - startIdx - 1));
                            _renderer.DrawUI(new Vector2(feedX - 5, feedY - 2), new Vector2(215, 16), new Vector4(0, 0, 0, 0.4f));
                            _drawText(killFeed[i], new Vector2(feedX, feedY), 0.9f, new Vector4(1, 0.9f, 0.8f, alpha));
                            feedY += 18;
                        }
                    }

                    // === MINIMAP — bottom right ===
                    {
                        float mapSize = 150;
                        float mapX = screen.X - mapSize - 15;
                        float mapY = screen.Y - mapSize - 15;
                        float mapPad = 5;
                        
                        // Background
                        _renderer.DrawUI(new Vector2(mapX - mapPad, mapY - mapPad), 
                            new Vector2(mapSize + mapPad * 2, mapSize + mapPad * 2), new Vector4(0.05f, 0.08f, 0.05f, 0.75f));
                        // Border
                        _renderer.DrawUI(new Vector2(mapX - mapPad, mapY - mapPad), 
                            new Vector2(mapSize + mapPad * 2, 2), new Vector4(0.4f, 0.6f, 0.3f, 0.8f));
                        _renderer.DrawUI(new Vector2(mapX - mapPad, mapY + mapSize + mapPad - 2), 
                            new Vector2(mapSize + mapPad * 2, 2), new Vector4(0.4f, 0.6f, 0.3f, 0.8f));
                        
                        // Draw tank dots
                        // Find world bounds first
                        float minX = float.MaxValue, maxX = float.MinValue;
                        float minZ = float.MaxValue, maxZ = float.MinValue;
                        var mmQuery = new QueryDescription().WithAll<TankComponent, Transform>();
                        _world.Query(in mmQuery, (ref TankComponent tc, ref Transform mt) =>
                        {
                            minX = Math.Min(minX, mt.Position.X); maxX = Math.Max(maxX, mt.Position.X);
                            minZ = Math.Min(minZ, mt.Position.Z); maxZ = Math.Max(maxZ, mt.Position.Z);
                        });
                        
                        float worldW = Math.Max(maxX - minX, 50); float worldH = Math.Max(maxZ - minZ, 50);
                        float padding = worldW * 0.15f;
                        minX -= padding; maxX += padding; minZ -= padding; maxZ += padding;
                        worldW = maxX - minX; worldH = maxZ - minZ;
                        
                        var dotQuery = new QueryDescription().WithAll<TankComponent, Transform, Health, Faction>();
                        _world.Query(in dotQuery, (ref TankComponent tc, ref Transform mt, ref Health mh, ref Faction mf) =>
                        {
                            float nx = (mt.Position.X - minX) / worldW;
                            float nz = (mt.Position.Z - minZ) / worldH;
                            Vector2 dotPos = new Vector2(mapX + nx * mapSize, mapY + nz * mapSize);
                            float dotSize = mh.IsDead || tc.IsDestroyed ? 3f : 4f;
                            
                            Vector4 dotColor;
                            if (mh.IsDead || tc.IsDestroyed)
                                dotColor = new Vector4(0.4f, 0.4f, 0.4f, 0.5f); // Dead = grey
                            else if (mf.Type == FactionType.Red)
                                dotColor = new Vector4(1.0f, 0.3f, 0.2f, 0.95f); // Axis = red
                            else
                                dotColor = new Vector4(0.2f, 0.6f, 1.0f, 0.95f); // Allies = blue
                            
                            _renderer.DrawUI(dotPos - new Vector2(dotSize / 2), new Vector2(dotSize), dotColor);
                            
                            // Dead tanks: draw X
                            if (mh.IsDead || tc.IsDestroyed)
                            {
                                _renderer.DrawUI(dotPos - new Vector2(1.5f, 0.5f), new Vector2(3, 1), new Vector4(0.6f, 0.2f, 0.1f, 0.6f));
                                _renderer.DrawUI(dotPos - new Vector2(0.5f, 1.5f), new Vector2(1, 3), new Vector4(0.6f, 0.2f, 0.1f, 0.6f));
                            }
                        });
                        
                        _drawText("MAP", new Vector2(mapX, mapY - 18), 1.0f, new Vector4(0.6f, 0.8f, 0.5f, 0.8f));
                    }

                    // === BATTLE PHASE BADGE — below header bar ===
                    {
                        string phase = BattleState.CurrentPhase ?? "APPROACH";
                        Vector4 phaseColor = phase switch
                        {
                            "APPROACH"   => new Vector4(0.3f, 0.8f, 0.3f, 1.0f),  // Green
                            "ENGAGEMENT" => new Vector4(1.0f, 0.85f, 0.2f, 1.0f), // Yellow
                            "DECISIVE"   => new Vector4(1.0f, 0.5f, 0.1f, 1.0f),  // Orange
                            "MOPUP"      => new Vector4(1.0f, 0.2f, 0.15f, 1.0f), // Red
                            _ => new Vector4(0.7f, 0.7f, 0.7f, 1)
                        };
                        float badgeW = phase.Length * 10f + 20f;
                        Vector2 badgePos = new Vector2(screen.X / 2 - badgeW / 2, 75);
                        _renderer.DrawUI(badgePos, new Vector2(badgeW, 22), new Vector4(0.05f, 0.04f, 0.02f, 0.7f));
                        _drawText(phase, badgePos + new Vector2(10, 4), 1.2f, phaseColor);
                    }

                    // === BATTLE LOG — bottom center scrolling combat feed ===
                    {
                        var entries = BattleLog.GetRecent(6);
                        if (entries.Count > 0)
                        {
                            float logW = 350;
                            float logH = entries.Count * 16 + 28;
                            float logX = screen.X / 2 - logW / 2;
                            float logY = screen.Y - logH - 40;

                            // Background
                            _renderer.DrawUI(new Vector2(logX, logY), new Vector2(logW, logH), new Vector4(0.03f, 0.03f, 0.02f, 0.7f));
                            // Header
                            _drawText("COMBAT LOG", new Vector2(logX + 10, logY + 4), 1.1f, new Vector4(0.9f, 0.7f, 0.3f, 0.9f));

                            float entryY = logY + 24;
                            for (int i = 0; i < entries.Count; i++)
                            {
                                var entry = entries[i];
                                float age = (float)(DateTime.Now - entry.Timestamp).TotalSeconds;
                                float alpha = Math.Clamp(1.0f - age / 12f, 0.3f, 1.0f);
                                Vector4 entryColor = entry.Type switch
                                {
                                    BattleLogType.Critical => new Vector4(1f, 0.4f, 0.1f, alpha),  // Orange for pen
                                    BattleLogType.Sunk     => new Vector4(1f, 0.2f, 0.15f, alpha), // Red for kills
                                    BattleLogType.Hit      => new Vector4(0.9f, 0.9f, 0.6f, alpha),// Yellow for hits
                                    _ => new Vector4(0.7f, 0.7f, 0.7f, alpha)
                                };
                                // Fleet-based color override — RED fleet = warm red, BLU fleet = cool blue
                                if (entry.Message.Contains("RED", StringComparison.OrdinalIgnoreCase))
                                    entryColor = new Vector4(1f, 0.45f, 0.35f, alpha);
                                else if (entry.Message.Contains("BLU", StringComparison.OrdinalIgnoreCase))
                                    entryColor = new Vector4(0.4f, 0.75f, 1f, alpha);
                                _drawText(entry.Message, new Vector2(logX + 10, entryY), 0.9f, entryColor);
                                entryY += 16;
                            }
                        }
                    }

                    // === VICTORY BANNER ===
                    if (BattleState.IsBattleOver && BattleState.WinnerName.Length > 0)
                    {
                        // Dim overlay
                        _renderer.DrawUI(new Vector2(0, 0), screen, new Vector4(0, 0, 0, 0.4f));

                        // Banner background
                        float bannerW = 500;
                        float bannerH = 60;
                        Vector2 bannerPos = new Vector2(screen.X / 2 - bannerW / 2, screen.Y / 2 - bannerH);
                        _renderer.DrawUI(bannerPos, new Vector2(bannerW, bannerH), new Vector4(0.1f, 0.08f, 0.05f, 0.9f));

                        // Winner text
                        string winText = $"{BattleState.WinnerName} VICTORY";
                        Vector4 winColor = BattleState.WinnerName == "AXIS"
                            ? new Vector4(1.0f, 0.8f, 0.3f, 1)
                            : new Vector4(0.3f, 0.7f, 1.0f, 1);
                        _drawText(winText, new Vector2(screen.X / 2 - winText.Length * 7, screen.Y / 2 - bannerH + 15), 2.5f, winColor);

                        // Top aces scoreboard
                        float aceY = screen.Y / 2 + 30;
                        _drawText("TOP ACES", new Vector2(screen.X / 2 - 50, aceY), 1.5f, new Vector4(1, 0.9f, 0.7f, 1));
                        aceY += 25;

                        var aces = new System.Collections.Generic.List<(string name, TankType type, int kills, bool isAxis)>();
                        var aceQuery = new QueryDescription().WithAll<TankComponent>();
                        _world.Query(in aceQuery, (ref TankComponent atc) =>
                        {
                            if (atc.KillCount > 0)
                                aces.Add((atc.CommanderName, atc.Type, atc.KillCount, atc.IsAxis));
                        });
                        aces.Sort((a, b) => b.kills.CompareTo(a.kills));

                        for (int i = 0; i < Math.Min(5, aces.Count); i++)
                        {
                            var ace = aces[i];
                            string aceText = $"{ace.name} ({ace.type}) - {ace.kills} KILLS";
                            Vector4 aceColor = ace.isAxis
                                ? new Vector4(1.0f, 0.8f, 0.3f, 0.9f)
                                : new Vector4(0.3f, 0.7f, 1.0f, 0.9f);
                            _renderer.DrawUI(new Vector2(screen.X / 2 - 180, aceY - 2), new Vector2(360, 18), new Vector4(0, 0, 0, 0.4f));
                            _drawText(aceText, new Vector2(screen.X / 2 - 170, aceY), 1.1f, aceColor);
                            aceY += 22;
                        }
                    }
                }
                else
                {
                    // --- NAVAL TACTICAL HEADER ---
                    roundTime = GameEngine.Instance?.RoundTime ?? 0;
                    // Dark header background bar
                    _renderer.DrawUI(new Vector2(0, 0), new Vector2(screen.X, 75), new Vector4(0.02f, 0.03f, 0.08f, 0.85f));
                    _drawText("FLEET ENGAGEMENT", new Vector2(screen.X / 2 - 250, 10), 2.5f, new Vector4(0.2f, 0.8f, 1, 1.0f));
                    _drawText($"TIME: {roundTime:F0}s", new Vector2(screen.X / 2 - 60, 45), 1.8f, new Vector4(1, 1, 1, 0.9f));
                    
                    // ⚓ FLEET STATUS PANELS
                    _drawFleetPanel(screen, 1, FactionType.Red, new Vector2(10, 90), new Vector4(1, 0.2f, 0.15f, 1));
                    _drawFleetPanel(screen, 3, FactionType.Blue, new Vector2(screen.X - 260, 90), new Vector4(0.2f, 0.6f, 1, 1));
                    
                    // Sweeping Radar 📡⚓
                    _drawRadar(screen, dt);
                    
                    // ⚓ Ship HP bars above each vessel
                    _drawShipHPBars();
                    
                    // 📜 Battle Log panel
                    _drawBattleLog(screen);
                    
                    // 🎯 Currently following label
                    _drawFollowingLabel(screen);

                    // 🏆 FLEET STRENGTH COMPARISON BAR (Top Center)
                    _drawFleetStrengthBar(screen);

                    // 💀 KILL FEED (Right side, below radar)
                    _drawKillFeed(screen);

                    // 🏆 VICTORY BANNER (Full screen overlay when battle ends)
                    _drawVictoryBanner(screen);
                }

                // --- TRAINING PROGRESS PANEL (Center) 📊🧠 ---
                if (!IsTacticalMode && !IsTankMode && !IsMaritimeMode)
                {
                    int totalKills = 0;
                    int totalDiamonds = 0;
                    float totalReward = 0;
                    var trainingPlayerQuery = new QueryDescription().WithAll<Player, Health>();
                    _world.Query(in trainingPlayerQuery, (Entity e, ref Player p, ref Health h) => {
                        totalKills += p.Kills;
                        totalDiamonds += p.DiamondsCollected;
                        totalReward += p.CumulativeReward;
                    });
                    
                    Vector2 trainingPanelPos = new Vector2(screen.X / 2 - 200, 220);
                    _renderer.DrawUI(trainingPanelPos, new Vector2(400, 145), new Vector4(0, 0, 0, 0.7f));
                    _renderer.DrawUI(trainingPanelPos + new Vector2(2), new Vector2(396, 141), new Vector4(0.02f, 0.08f, 0.02f, 0.9f));
                    _renderer.DrawUI(trainingPanelPos, new Vector2(8, 145), new Vector4(0, 1, 0.5f, 1)); // Accent
                    
                    _drawText("AI EVOLUTION", trainingPanelPos + new Vector2(50, 8), 1.8f, new Vector4(0, 1, 0.8f, 1));
                    _drawText($"KILLS: {totalKills}", trainingPanelPos + new Vector2(50, 40), 1.5f, new Vector4(1, 0.3f, 0.3f, 1));
                    _drawText($"DIAMONDS: {totalDiamonds}", trainingPanelPos + new Vector2(200, 40), 1.5f, new Vector4(0, 0.8f, 1, 1));
                    _drawText($"REWARD: {totalReward:F0}", trainingPanelPos + new Vector2(50, 70), 1.5f, new Vector4(1, 1, 0, 1));
                    _drawText($"TIME: {roundTime:F0}s", trainingPanelPos + new Vector2(200, 70), 1.5f, new Vector4(0.8f, 0.8f, 1, 1));
                    
                    // --- CURRICULUM PROGRESS BAR 🎯📈 ---
                    int winsToNext = GameEngine.Instance?.TrainingSystem?.WinsToNextLevel ?? 3;
                    int maxLevel = 5;
                    float levelProgress = (float)(3 - winsToNext) / 3.0f; // 0-1 progress to next level
                    
                    _drawText($"LEVEL: {level}/{maxLevel}", trainingPanelPos + new Vector2(50, 95), 1.5f, new Vector4(0, 1, 1, 1));
                    _drawText($"WINS TO LVL: {winsToNext}", trainingPanelPos + new Vector2(200, 95), 1.3f, new Vector4(0.5f, 1, 0.5f, 1));
                    
                    // Progress bar for curriculum advancement
                    _renderer.DrawUI(trainingPanelPos + new Vector2(50, 118), new Vector2(300, 12), new Vector4(0.1f, 0.1f, 0.1f, 1));
                    _renderer.DrawUI(trainingPanelPos + new Vector2(50, 118), new Vector2(300 * levelProgress, 12), new Vector4(0, 1, 0.6f, 1));
                }
                
                // --- DORMANT ENEMY COUNTER 💤 ---
                if (!IsTankMode && !IsMaritimeMode)
                {
                    int dormantCount = 0;
                    _world.Query(new QueryDescription().WithAll<Dormant>(), (ref Dormant d) => { if (!d.IsAwake) dormantCount++; });
                    if (dormantCount > 0)
                    {
                        _drawText($"DORMANT: {dormantCount}", new Vector2(screen.X / 2 + 100, 180), 1.5f, new Vector4(0.5f, 0.5f, 0.5f, 0.8f));
                    }
                }
                
                // 🎁🎁🎁 PROMINENT ACTIVE BUFFS DISPLAY 🎁🎁🎁
                // (Only in RPG Mode)
                if (!IsTacticalMode && !IsTankMode)
                {
                    var buffText = new System.Text.StringBuilder();
                    int buffCount = 0;
                    _world.Query(new QueryDescription().WithAll<Player>(), (ref Player p) =>
                    {
                        if (p.SpeedBoostTimer > 0 || p.DamageBoostTimer > 0 || p.InvulnerabilityTimer > 0)
                        {
                            buffCount++;
                        }
                    });
                    
                    if (buffCount > 0)
                    {
                        // Draw buff panel background
                        Vector2 buffPanelPos = new Vector2(screen.X / 2 - 200, 150);
                        _renderer.DrawUI(buffPanelPos, new Vector2(400, 80), new Vector4(0.1f, 0.1f, 0.2f, 0.9f));
                        _renderer.DrawUI(buffPanelPos, new Vector2(400, 4), new Vector4(1, 1, 0, 1)); // Yellow accent
                        
                        _drawText("⚡ ACTIVE BUFFS ⚡", buffPanelPos + new Vector2(100, 8), 2.0f, new Vector4(1, 1, 0, 1));
                        
                        float yOffset = 35;
                        _world.Query(new QueryDescription().WithAll<Player>(), (ref Player p) =>
                        {
                            string playerBuffs = "";
                            if (p.SpeedBoostTimer > 0) playerBuffs += $"⚡SPD:{p.SpeedBoostTimer:F0}s ";
                            if (p.DamageBoostTimer > 0) playerBuffs += $"⚔️DMG:{p.DamageBoostTimer:F0}s ";
                            if (p.InvulnerabilityTimer > 0) playerBuffs += $"🛡️SHLD:{p.InvulnerabilityTimer:F0}s ";
                            
                            if (playerBuffs.Length > 0)
                            {
                                _drawText($"P{p.PlayerId}: {playerBuffs}", buffPanelPos + new Vector2(20, yOffset), 1.6f, new Vector4(1, 1, 1, 1));
                                yOffset += 20;
                            }
                        });
                    }
                }

                // --- 🔮 VOID CRYSTAL OBJECTIVE INDICATOR ---
                if (!IsTacticalMode && !IsTankMode)
                {
                    int vcCount = 0;
                    float vcTotalHP = 0;
                    float vcMaxHP = 0;
                    var vcQuery = new QueryDescription().WithAll<VoidCrystal, Health>();
                    _world.Query(in vcQuery, (ref VoidCrystal vc, ref Health h) => {
                        if (!h.IsDead)
                        {
                            vcCount++;
                            vcTotalHP += h.Current;
                            vcMaxHP += h.Max;
                        }
                    });

                    if (vcCount > 0 || vcMaxHP > 0)
                    {
                        // Panel background
                        Vector2 crystalPanelPos = new Vector2(screen.X / 2 - 180, screen.Y - 120);
                        _renderer.DrawUI(crystalPanelPos, new Vector2(360, 80), new Vector4(0, 0, 0, 0.75f));
                        _renderer.DrawUI(crystalPanelPos, new Vector2(6, 80), new Vector4(0.8f, 0, 0.8f, 1)); // Purple accent
                        
                        // Title
                        _drawText("🔮 VOID CRYSTALS", crystalPanelPos + new Vector2(20, 8), 1.6f, new Vector4(0.8f, 0, 0.8f, 1));
                        
                        // Count
                        string statusText = vcCount > 0 ? $"REMAINING: {vcCount}" : "ALL DESTROYED!";
                        Vector4 statusColor = vcCount > 0 ? new Vector4(1, 1, 1, 1) : new Vector4(0, 1, 0, 1);
                        _drawText(statusText, crystalPanelPos + new Vector2(20, 35), 1.4f, statusColor);
                        
                        // Health bar (if crystals exist)
                        if (vcMaxHP > 0)
                        {
                            float healthPercent = vcTotalHP / vcMaxHP;
                            _renderer.DrawUI(crystalPanelPos + new Vector2(20, 58), new Vector2(320, 14), new Vector4(0.2f, 0, 0.2f, 1));
                            _renderer.DrawUI(crystalPanelPos + new Vector2(20, 58), new Vector2(320 * healthPercent, 14), new Vector4(0.8f, 0, 0.8f, 1));
                            _drawText($"{(int)vcTotalHP}/{(int)vcMaxHP}", crystalPanelPos + new Vector2(200, 35), 1.2f, new Vector4(0.6f, 0, 0.6f, 1));
                        }
                    }
                }

                // --- KEYBOARD HINTS (Bottom Left) ⌨️ ---
                if (!IsTankMode)
                {
                    Vector2 hintsPos = new Vector2(40, screen.Y - 100);
                    _renderer.DrawUI(hintsPos, new Vector2(180, 60), new Vector4(0, 0, 0, 0.5f));
                    _drawText("WASD: MOVE", hintsPos + new Vector2(10, 10), 1.0f, new Vector4(0.7f, 0.7f, 0.7f, 0.8f));
                    _drawText("SPACE: SHOOT", hintsPos + new Vector2(10, 30), 1.0f, new Vector4(0.7f, 0.7f, 0.7f, 0.8f));
                }




                // 2.7 OVERHEAD SUMMARY (REDACTED - Information moved to Player Panels 🛰️)

                // 3. OVERHEAD HEALTH BARS (aircraft, etc — anything with Health+Faction but NOT ShipComponent)
                var overheadQuery = new QueryDescription().WithAll<Health, Faction, Transform>().WithNone<Player, ShipComponent>();
                _world.Query(in overheadQuery, (Entity e, ref Health h, ref Faction f, ref Transform t) =>
                {
                    if (h.IsDead) return;
                    Vector3 worldHPPos = t.Position + Vector3.UnitY * 3.5f;
                    Vector2 screenPos = _renderer.WorldToScreen(worldHPPos);
                    if (screenPos.X < 0) return;

                    float oWidth = 60;
                    float oHeight = 6;
                    Vector2 oPos = new Vector2(screenPos.X - oWidth / 2, screenPos.Y);
                    _renderer.DrawUI(oPos - new Vector2(2), new Vector2(oWidth + 4, oHeight + 4), new Vector4(0, 0, 0, 0.8f)); // Border
                    
                    float oPerc = Math.Clamp(h.Current / h.Max, 0, 1);
                    // Faction-colored: Red fleet = orange-red, Blue fleet = cyan-blue, Enemy = orange
                    Vector4 oCol = f.Type == FactionType.Red
                        ? new Vector4(1.0f, 0.4f, 0.15f, 1)   // Red fleet: orange-red
                        : f.Type == FactionType.Blue
                            ? new Vector4(0.15f, 0.7f, 1.0f, 1) // Blue fleet: cyan-blue
                            : new Vector4(1, 0.4f, 0, 1);        // Enemy: orange
                    _renderer.DrawUI(oPos, new Vector2(oWidth * oPerc, oHeight), oCol);
                });


                // 4. FLOATING WORLD TEXT (Damage Counters) ✨🔫
                var floatingQuery = new QueryDescription().WithAll<FloatingText, Lifetime, Transform>();
                _world.Query(in floatingQuery, (Entity e, ref FloatingText ft, ref Lifetime lt, ref Transform t) => 
                {
                    Vector2 sPos = _renderer.WorldToScreen(t.Position);
                    if (sPos.X < 0) return;

                    float alpha = Math.Min(1.0f, lt.RemainingSeconds / 0.5f);
                    Vector4 col = ft.Color;
                    col.W *= alpha;

                    // Animate floating upwards
                    t.Position += Vector3.UnitY * 5.0f * dt; 

                    _drawText(ft.Text ?? "", sPos + new Vector2(0, -20), 1.8f, col);
                });

                // 5. COLLECTIBLE LABELS & TIMERS 💎🛰️
                var hpLabelQuery = new QueryDescription().WithAll<HealthPack, Transform>();
                _world.Query(in hpLabelQuery, (ref HealthPack hp, ref Transform t) =>
                {
                    Vector3 labelPos = t.Position + Vector3.UnitY * 2.8f;
                    Vector2 screenPos = _renderer.WorldToScreen(labelPos);
                    if (screenPos.X < -100 || screenPos.Y < -100) return; // More tolerant clipping 🛡️

                    if (hp.IsAvailable)
                    {
                        _renderer.DrawUI(new Vector2(screenPos.X - 25, screenPos.Y - 5), new Vector2(50, 22), new Vector4(0, 0.2f, 0.5f, 0.8f));
                        _drawText("HP", screenPos + new Vector2(-12, 0), 1.3f, new Vector4(0, 0.6f, 1, 1));
                    }
                });

                // 2. Generic Floating Text (e.g. Loot Labels) 🏷️
                var floatTextQuery = new QueryDescription().WithAll<FloatingText, Transform>();
                _world.Query(in floatTextQuery, (ref FloatingText ft, ref Transform t) => 
                {
                    // Update WorldPos to match Transform (if attached to moving object)
                    // But here we rely on Transform for position
                    Vector2 screenPos = _renderer.WorldToScreen(t.Position);
                    
                    if (screenPos.X < -100 || screenPos.Y < -100) return;

                    // Draw Background for readability
                    float textWidth = (ft.Text?.Length ?? 0) * 12;
                    _renderer.DrawUI(new Vector2(screenPos.X - textWidth/2 - 5, screenPos.Y - 5), 
                                     new Vector2(textWidth + 10, 22), 
                                     new Vector4(0, 0, 0, 0.6f));

                    _drawText(ft.Text ?? "", screenPos + new Vector2(-textWidth/2, 0), 1.3f, ft.Color);
                });

                // 2. Handle Ammo Packs REMOVED ⚡❌
                
                // Diamond labels
                var diamondLabelQuery = new QueryDescription().WithAll<Diamond, Transform>();
                _world.Query(in diamondLabelQuery, (ref Diamond d, ref Transform t) =>
                {
                    // NO LONGER CHECKING IsCollected - If it exists in world, label it! 💎
                    Vector3 labelPos = t.Position + Vector3.UnitY * 2.5f;
                    Vector2 screenPos = _renderer.WorldToScreen(labelPos);
                    if (screenPos.X < -100 || screenPos.Y < -100) return;
                        
                    _renderer.DrawUI(new Vector2(screenPos.X - 20, screenPos.Y - 5), new Vector2(40, 22), new Vector4(0, 0.3f, 0.5f, 0.8f));
                    _drawText("GEM", screenPos + new Vector2(-15, 0), 1.3f, new Vector4(0.3f, 0.9f, 1, 1));
                });

                // Diamond labels (SideGoal) - Neon Green
                var goalLabelQuery = new QueryDescription().WithAll<SideGoal, Transform>();
                _world.Query(in goalLabelQuery, (ref Transform t) =>
                {
                    Vector3 labelPos = t.Position + Vector3.UnitY * 3.5f;
                    Vector2 screenPos = _renderer.WorldToScreen(labelPos);
                    if (screenPos.X < -100 || screenPos.Y < -100) return;
                    
                    _renderer.DrawUI(new Vector2(screenPos.X - 35, screenPos.Y - 5), new Vector2(70, 22), new Vector4(0, 0.5f, 0.2f, 0.8f));
                    _drawText("GOAL", screenPos + new Vector2(-28, 0), 1.3f, new Vector4(0, 1, 0.5f, 1));
                });

                // Loot labels (Teal/Gold/Purple)
                var lootLabelQuery = new QueryDescription().WithAll<Loot, Transform>();
                _world.Query(in lootLabelQuery, (ref Loot l, ref Transform t) =>
                {
                    Vector3 labelPos = t.Position + Vector3.UnitY * 3.2f;
                    Vector2 screenPos = _renderer.WorldToScreen(labelPos);
                    if (screenPos.X < -100 || screenPos.Y < -100) return;

                    string txt = l.Type switch {
                        LootType.HealthExpansion => "HP UP",
                        LootType.WeaponUpgrade => "GEAR+",
                        LootType.ExperienceBoost => "XP BOOST",
                        _ => "LOOT"
                    };
                    
                    _renderer.DrawUI(new Vector2(screenPos.X - 45, screenPos.Y - 5), new Vector2(90, 22), new Vector4(0.3f, 0.1f, 0.5f, 0.8f));
                    _drawText(txt, screenPos + new Vector2(-(txt.Length * 12) / 2 + 5, 0), 1.3f, new Vector4(0.8f, 0.4f, 1, 1));
                });

                // Void Crystal UI (Objective) 🔮
                if (!IsTacticalMode && !IsTankMode)
                {
                    int crystalCount = 0;
                    var crystalQuery = new QueryDescription().WithAll<VoidCrystal, Transform, Health>();
                    _world.Query(in crystalQuery, (Entity e, ref VoidCrystal vc, ref Transform t, ref Health h) =>
                    {
                        if (h.IsDead) return; // Skip destroyed crystals
                        
                        crystalCount++;
                        Vector3 labelPos = t.Position + Vector3.UnitY * 7.0f; // High above
                        Vector2 screenPos = _renderer.WorldToScreen(labelPos);
                        
                        if (screenPos.X < -100 || screenPos.Y < -100) return;

                        // Health Bar
                        float hpPerc = Math.Clamp(h.Current / h.Max, 0, 1);
                        _renderer.DrawUI(new Vector2(screenPos.X - 60, screenPos.Y), new Vector2(120, 15), new Vector4(0.2f, 0, 0.2f, 0.8f)); // BG
                        _renderer.DrawUI(new Vector2(screenPos.X - 60, screenPos.Y), new Vector2(120 * hpPerc, 15), new Vector4(0.8f, 0, 1.0f, 1.0f)); // FG (Violet)
                        
                        _drawText($"CRYSTAL {e.Id}: {(int)h.Current}/{(int)h.Max}", screenPos + new Vector2(-60, -20), 1.2f, new Vector4(1, 0.5f, 1, 1));
                    });
                    
                    // Objective Tracker UI (Top Center)
                    if (crystalCount > 0)
                    {
                        _drawText($"VOID CRYSTALS REMAINING: {crystalCount}", new Vector2(screen.X / 2 - 150, 80), 1.5f, new Vector4(1, 0.2f, 1, 1));
                    }
                }
                
                // 6. DEBUG: AI STATE LABELS (Verified) 🧠👀
                // Allows us to see "HUNTER" vs "SCAVENGER" behavior in real-time
                var aiDebugQuery = new QueryDescription().WithAll<Player, AIBehavior, Transform>();
                _world.Query(in aiDebugQuery, (Entity e, ref Player p, ref AIBehavior ai, ref Transform t) => 
                {
                    if (_world.Has<Health>(e) && _world.Get<Health>(e).IsDead) return;

                    Vector3 labelPos = t.Position + Vector3.UnitY * 4.5f;
                    Vector2 screenPos = _renderer.WorldToScreen(labelPos);
                    if (screenPos.X < -100 || screenPos.Y < -100) return;

                    Vector4 color = (p.PlayerId == 1) ? new Vector4(1, 0.2f, 0.2f, 1) : new Vector4(0.2f, 0.6f, 1, 1);
                    
                    _drawText($"{ai.CurrentRole}", screenPos + new Vector2(-20, 0), 1.2f, color);
                    _drawText($"[{ai.CurrentState}]", screenPos + new Vector2(-30, 15), 1.0f, new Vector4(1, 1, 1, 0.8f));
                });

                // 👑 BOSS HEALTH BAR — Dark Souls style, top center of screen
                {
                    float bossHP = 0, bossMaxHP = 0;
                    string bossTypeName = "";
                    _world.Query(new QueryDescription().WithAll<Enemy, Health>(), (ref Enemy e, ref Health h) =>
                    {
                        if (e.IsBoss && !h.IsDead)
                        {
                            bossHP = h.Current;
                            bossMaxHP = h.Max;
                            string[] names = { "Void Overlord", "Abyssal Titan", "Shadow Monarch", "Nether Colossus", "Phantom Warlord" };
                            bossTypeName = names[GameStateSystem.DungeonDepth % names.Length];
                        }
                    });
                    
                    if (bossMaxHP > 0)
                    {
                        float barWidth = 700;
                        float barX = (screen.X - barWidth) / 2;
                        float barY = 30;
                        float pct = Math.Clamp(bossHP / bossMaxHP, 0, 1);
                        
                        // Background
                        _renderer.DrawUI(new Vector2(barX - 5, barY - 5), new Vector2(barWidth + 10, 50), new Vector4(0, 0, 0, 0.7f));
                        // HP background
                        _renderer.DrawUI(new Vector2(barX, barY + 25), new Vector2(barWidth, 16), new Vector4(0.15f, 0.02f, 0.02f, 1));
                        // HP fill — crimson
                        _renderer.DrawUI(new Vector2(barX, barY + 25), new Vector2(barWidth * pct, 16), new Vector4(0.9f, 0.1f, 0.1f, 1));
                        // Boss name
                        _drawText($"👑 {bossTypeName}  —  {(int)bossHP}/{(int)bossMaxHP} HP", new Vector2(barX + 10, barY + 2), 2.0f, new Vector4(1, 0.85f, 0.2f, 1));
                    }
                }

                // FPS COUNTER — Stopwatch-based, runs once per frame (Render phase only)
                _frameCount++;
                double elapsed = _fpsStopwatch.Elapsed.TotalSeconds;
                if (elapsed >= 0.5)
                {
                    _displayFps = (float)(_frameCount / elapsed);
                    _fpsStopwatch.Restart();
                    _frameCount = 0;
                    _displayMeshes = 0;
                    _world.Query(new QueryDescription().WithAll<Transform>(), (ref Transform t) => { _displayMeshes++; });
                }
                Vector2 fpsPos = new Vector2(screen.X - 260, screen.Y - 40);
                _renderer.DrawUI(fpsPos, new Vector2(250, 30), new Vector4(0, 0, 0, 0.6f));
                Vector4 fpsColor = _displayFps >= 30 ? new Vector4(0, 1, 0.5f, 1) :
                                   _displayFps >= 15 ? new Vector4(1, 1, 0, 1) :
                                   new Vector4(1, 0.2f, 0.1f, 1);
                _drawText($"FPS: {_displayFps:F0}  ENT: {_displayMeshes}", fpsPos + new Vector2(10, 8), 1.1f, fpsColor);
            }
        }

        private void _drawPlayerSlot(Entity e, Vector2 pos, Vector4 color)
        {
            if (e == Entity.Null || !_world.IsAlive(e)) return;
            
            ref var p = ref _world.Get<Player>(e);
            ref var h = ref _world.Get<Health>(e);
            ref var t = ref _world.Get<Transform>(e);
            float speed = 0;
            if (_world.Has<RigidBody>(e)) speed = _world.Get<RigidBody>(e).InitialVelocity.Length();

            // Read actual role from AIBehavior 🎭
            string role = "UNKNOWN";
            if (_world.Has<ShipComponent>(e))
            {
                role = _world.Get<ShipComponent>(e).Type.ToString().ToUpper();
            }
            else if (_world.Has<AIBehavior>(e))
            {
                role = _world.Get<AIBehavior>(e).CurrentRole.ToString().ToUpper();
            }
            // Show BOTH stats for all players
            string statKills = $"K: {p.Kills}";
            string statDiamonds = $"D: {p.DiamondsCollected}";

            // --- PANEL BACKGROUND (Glassmorphism - Expanded) ---
            _renderer.DrawUI(pos, new Vector2(620, 420), new Vector4(0, 0, 0, 0.6f)); // Shadow
            _renderer.DrawUI(pos + new Vector2(2, 4), new Vector2(616, 412), new Vector4(0.05f, 0.05f, 0.15f, 0.95f)); // Body
            _renderer.DrawUI(pos, new Vector2(12, 420), color); // Faction Accent

            // 0. ROLE HEADER with BOTH stats
            _drawText($"ROLE: {role}", pos + new Vector2(45, 12), 2.2f, color);
            
            if (!IsTacticalMode)
            {
                _drawText(statKills, pos + new Vector2(320, 12), 1.6f, new Vector4(1, 0.3f, 0.3f, 1)); // Kills in red
                _drawText(statDiamonds, pos + new Vector2(430, 12), 1.6f, new Vector4(0, 0.8f, 1, 1)); // Diamonds in cyan
            }
            else
            {
                // In Tactical Ops, just show Kills (Targets Destroyed)
                _drawText(statKills, pos + new Vector2(320, 12), 1.6f, new Vector4(1, 0.3f, 0.3f, 1));
            }

            // 1. SHIELD BAR (Borderlands-style — above health) 🛡️
            if (p.ShieldMax > 0)
            {
                float shieldPerc = Math.Clamp(p.ShieldCurrent / p.ShieldMax, 0, 1);
                Vector4 shieldColor = p.ShieldBroken 
                    ? new Vector4(1, 0.2f, 0.2f, 0.8f)  // RED when broken
                    : new Vector4(0.2f, 0.6f, 1, 1);     // CYAN normally
                string shieldText = p.ShieldBroken 
                    ? $"SHIELD: BROKEN!" 
                    : $"SHIELD: {(int)p.ShieldCurrent}/{(int)p.ShieldMax}";
                    
                _drawText(shieldText, pos + new Vector2(45, 40), 1.4f, shieldColor);
                _renderer.DrawUI(pos + new Vector2(45, 57), new Vector2(510, 14), new Vector4(0.02f, 0.05f, 0.12f, 1)); // BG
                _renderer.DrawUI(pos + new Vector2(45, 57), new Vector2(510 * shieldPerc, 14), shieldColor); // Fill
            }

            // 2. Health Bar + Numeric
            float hpPerc = Math.Clamp(h.Current / h.Max, 0.01f, 1);
            _drawText($"VITALITY: {(int)h.Current}/{(int)h.Max}", pos + new Vector2(45, 78), 1.8f, new Vector4(1, 1, 1, 0.9f));
            _renderer.DrawUI(pos + new Vector2(45, 105), new Vector2(510, 20), new Vector4(0.1f, 0.02f, 0.02f, 1));
            _renderer.DrawUI(pos + new Vector2(45, 105), new Vector2(510 * hpPerc, 20), color);

            // 2. Experience Bar + Level (RPG ONLY)
            if (!IsTacticalMode && _world.Has<Experience>(e))
            {
                ref var exp = ref _world.Get<Experience>(e);
                float xpPerc = Math.Clamp(exp.CurrentXP / exp.RequiredXP, 0.01f, 1);
                _drawText($"LEVEL: {exp.Level} (XP: {(int)exp.CurrentXP}/{(int)exp.RequiredXP})", pos + new Vector2(45, 135), 1.5f, new Vector4(0, 1, 1, 0.9f));
                _renderer.DrawUI(pos + new Vector2(45, 155), new Vector2(510, 12), new Vector4(0, 0.05f, 0.1f, 1));
                _renderer.DrawUI(pos + new Vector2(45, 155), new Vector2(510 * xpPerc, 12), new Vector4(0, 1, 1, 1));
            }
            else if (IsTacticalMode)
            {
                // In Tactical mode, we can show coordinates or something else instead of XP
                _drawText($"SECTOR: [{(int)t.Position.X}, {(int)t.Position.Z}]", pos + new Vector2(45, 135), 1.5f, new Vector4(0.8f, 0.8f, 0.8f, 0.7f));
            }
            
            // 3. Weapon Display 🔫 (Consolidated)
            if (_world.Has<WeaponTier>(e))
            {
                ref var wt = ref _world.Get<WeaponTier>(e);
                
                // 🎨 BORDERLANDS RARITY — Color-coded weapon name!
                Vector4 wColor = wt.RarityColor;
                string rarityBadge = wt.Rarity.ToString().ToUpper();
                
                // Rarity badge background
                _renderer.DrawUI(pos + new Vector2(43, 178), new Vector2(90, 18), new Vector4(wColor.X * 0.3f, wColor.Y * 0.3f, wColor.Z * 0.3f, 0.8f));
                _drawText(rarityBadge, pos + new Vector2(48, 180), 1.3f, wColor);
                
                // Weapon Display Name (proc-gen)
                string displayName = !string.IsNullOrEmpty(wt.DisplayName) ? wt.DisplayName : wt.Type.ToString();
                _drawText($"🔫 {displayName}", pos + new Vector2(140, 180), 1.5f, wColor);

                // Rarity Dots (use rarity color)
                for (int i = 0; i < 5; i++)
                {
                    bool active = i < (int)wt.Rarity + 1;
                    Vector4 dotCol = active ? wColor : new Vector4(0.2f, 0.2f, 0.2f, 0.8f);
                    _renderer.DrawUI(pos + new Vector2(400 + i * 25, 182), new Vector2(20, 12), dotCol);
                }

                // Stats Line with rarity multiplier
                _drawText($"DMG: x{wt.DamageMultiplier:F1} | ROF: x{1.0f/wt.FireRateMultiplier:F1}", pos + new Vector2(45, 205), 1.2f, new Vector4(0.7f, 0.7f, 0.7f, 0.9f));
            }

            // 4. ACTIVE POWER-UPS (Dedicated Row) ⚡️🛡️
            Vector2 buffPos = pos + new Vector2(45, 240);
            if (p.DamageBoostTimer > 0)
            {
                _drawText($"⚔️ DMG: {p.DamageBoostTimer:F1}s", buffPos, 1.4f, new Vector4(1, 0.2f, 0, 1));
                buffPos.X += 160;
            }
            if (p.SpeedBoostTimer > 0)
            {
                _drawText($"⚡ SPD: {p.SpeedBoostTimer:F1}s", buffPos, 1.4f, new Vector4(1, 1, 0, 1));
                buffPos.X += 160;
            }
            if (p.InvulnerabilityTimer > 0)
            {
               _drawText($"🛡️ SHLD: {p.InvulnerabilityTimer:F1}s", buffPos, 1.4f, new Vector4(0.2f, 0.8f, 1, 1));
            }

            // 5. Telemetry: Speed + Reward (moved down to avoid overlap)
            _drawText($"SPD: {speed:F1}   NET: {p.CumulativeReward:F0}", pos + new Vector2(45, 260), 1.4f, new Vector4(0.8f, 0.8f, 1, 0.9f));
            
            // 6. Recent Reward Indicator
            if (p.DisplayReward != 0)
            {
                string sign = p.DisplayReward > 0 ? "+" : "";
                _drawText($"{sign}{p.DisplayReward:F0}", pos + new Vector2(480, 245), 1.8f, p.DisplayReward > 0 ? new Vector4(0, 1, 0, 1) : new Vector4(1, 0, 0, 1));
            }
            
            // 7. 🎲 PASSIVE STACKS — Risk of Rain 2 style!
            int totalPassives = p.PassiveSearingRounds + p.PassiveArmorPlating + 
                p.PassiveVampiricFangs + p.PassiveMomentum + p.PassiveCriticalEye + p.PassiveGlassCannon;
            if (totalPassives > 0)
            {
                Vector2 passPos = pos + new Vector2(45, 285);
                _drawText("PASSIVES:", passPos, 1.3f, new Vector4(0.7f, 0.7f, 0.7f, 0.9f));
                passPos.X += 90;
                
                if (p.PassiveSearingRounds > 0)
                    { _drawText($"SR:{p.PassiveSearingRounds}", passPos, 1.4f, new Vector4(1, 0.4f, 0.1f, 1)); passPos.X += 60; }
                if (p.PassiveArmorPlating > 0)
                    { _drawText($"AP:{p.PassiveArmorPlating}", passPos, 1.4f, new Vector4(0.5f, 0.5f, 0.8f, 1)); passPos.X += 60; }
                if (p.PassiveVampiricFangs > 0)
                    { _drawText($"VF:{p.PassiveVampiricFangs}", passPos, 1.4f, new Vector4(0.9f, 0.2f, 0.2f, 1)); passPos.X += 60; }
                if (p.PassiveMomentum > 0)
                    { _drawText($"MO:{p.PassiveMomentum}", passPos, 1.4f, new Vector4(0.2f, 0.8f, 1, 1)); passPos.X += 60; }
                if (p.PassiveCriticalEye > 0)
                    { _drawText($"CE:{p.PassiveCriticalEye}", passPos, 1.4f, new Vector4(1, 1, 0.2f, 1)); passPos.X += 60; }
                if (p.PassiveGlassCannon > 0)
                    { _drawText($"GC:{p.PassiveGlassCannon}", passPos, 1.4f, new Vector4(1, 0.2f, 0.8f, 1)); passPos.X += 60; }
            }
            
            // 8. 🎯 COMBO KILL COUNTER (right side, prominent)
            if (p.ComboKills > 0)
            {
                Vector4 comboColor = p.ComboKills >= 10 ? new Vector4(1, 0, 0.8f, 1)
                    : p.ComboKills >= 5 ? new Vector4(1, 0.5f, 0, 1)
                    : p.ComboKills >= 3 ? new Vector4(1, 1, 0, 1)
                    : new Vector4(0.8f, 0.8f, 0.8f, 0.6f);
                string comboLabel = p.ComboKills >= 10 ? "GODLIKE!" 
                    : p.ComboKills >= 5 ? "RAMPAGE!" 
                    : p.ComboKills >= 3 ? "COMBO!" : "";
                _drawText($"KILLS:{p.ComboKills} {comboLabel}", pos + new Vector2(380, 260), 
                    p.ComboKills >= 5 ? 1.8f : 1.4f, comboColor);
            }
            
            // 9. 🧠 AI BRAIN SUMMARY (always visible)
            if (_world.Has<AIBehavior>(e))
            {
                var aiBrain = _world.Get<AIBehavior>(e);
                _drawText($"BRV:{aiBrain.BraveryScore:F2} DST:{aiBrain.PreferredEngageDistance:F0}u", 
                    pos + new Vector2(45, 315), 1.3f, new Vector4(0.4f, 1, 0.6f, 0.9f));
                _drawText($"K:{aiBrain.KillsThisLife} D:{aiBrain.DeathsTotal} {aiBrain.CurrentRole}",
                    pos + new Vector2(45, 335), 1.3f, new Vector4(0.6f, 0.8f, 1, 0.8f));
            }
            
            // 10. PRESS I FOR INVENTORY
            _drawText("PRESS I FOR INVENTORY", pos + new Vector2(45, 395), 1.0f, new Vector4(0.4f, 0.4f, 0.4f, 0.5f));
            
            // 📦 Feature #48: INVENTORY SCREEN (I key)
            if (p.ShowInventory)
            {
                float invX = 200, invY = 80;
                float lineH = 20;
                
                // Background panel (dark)
                for (int bgY = 0; bgY < 22; bgY++)
                    _drawText("                              ", new Vector2(invX - 5, invY + bgY * lineH - 5), 1.5f, new Vector4(0, 0, 0, 0.7f));
                
                // Title
                _drawText("INVENTORY", new Vector2(invX + 60, invY), 2.0f, new Vector4(1, 0.9f, 0.3f, 1));
                invY += lineH * 2;
                
                // Weapon
                string weaponName = "STANDARD";
                Vector4 rarityColor = new Vector4(0.8f, 0.8f, 0.8f, 1);
                if (_world.Has<WeaponTier>(e))
                {
                    var wt = _world.Get<WeaponTier>(e);
                    weaponName = wt.DisplayName ?? wt.Type.ToString().ToUpper();
                    rarityColor = wt.Rarity switch {
                        WeaponRarity.Common => new Vector4(0.5f, 0.5f, 0.5f, 1),
                        WeaponRarity.Uncommon => new Vector4(0.3f, 1, 0.3f, 1),
                        WeaponRarity.Rare => new Vector4(0.3f, 0.5f, 1, 1),
                        WeaponRarity.Epic => new Vector4(0.8f, 0.3f, 1, 1),
                        WeaponRarity.Legendary => new Vector4(1, 0.8f, 0, 1),
                        _ => new Vector4(0.8f, 0.8f, 0.8f, 1)
                    };
                }
                _drawText($"WEAPON {weaponName}", new Vector2(invX, invY), 1.5f, rarityColor);
                invY += lineH * 1.5f;
                
                // Passives
                _drawText("PASSIVES", new Vector2(invX, invY), 1.5f, new Vector4(0.6f, 1, 0.6f, 1));
                invY += lineH;
                if (p.PassiveCriticalEye > 0) { _drawText($"  CRITICAL EYE X{p.PassiveCriticalEye}", new Vector2(invX, invY), 1.3f, new Vector4(1, 1, 0.2f, 1)); invY += lineH; }
                if (p.PassiveVampiricFangs > 0) { _drawText($"  VAMPIRIC FANGS X{p.PassiveVampiricFangs}", new Vector2(invX, invY), 1.3f, new Vector4(1, 0.2f, 0.2f, 1)); invY += lineH; }
                if (p.PassiveArmorPlating > 0) { _drawText($"  ARMOR PLATING X{p.PassiveArmorPlating}", new Vector2(invX, invY), 1.3f, new Vector4(0.5f, 0.8f, 1, 1)); invY += lineH; }
                if (p.PassiveSearingRounds > 0) { _drawText($"  SEARING ROUNDS X{p.PassiveSearingRounds}", new Vector2(invX, invY), 1.3f, new Vector4(1, 0.6f, 0, 1)); invY += lineH; }
                if (p.PassiveGlassCannon > 0) { _drawText($"  GLASS CANNON X{p.PassiveGlassCannon}", new Vector2(invX, invY), 1.3f, new Vector4(1, 0.2f, 0.8f, 1)); invY += lineH; }
                if (p.PassiveMomentum > 0) { _drawText($"  MOMENTUM X{p.PassiveMomentum}", new Vector2(invX, invY), 1.3f, new Vector4(0.3f, 1, 1, 1)); invY += lineH; }
                if (p.PassiveCriticalEye + p.PassiveVampiricFangs + p.PassiveArmorPlating + p.PassiveSearingRounds + p.PassiveGlassCannon + p.PassiveMomentum == 0)
                { _drawText("  NONE", new Vector2(invX, invY), 1.3f, new Vector4(0.5f, 0.5f, 0.5f, 1)); invY += lineH; }
                invY += lineH * 0.5f;
                
                // Stats
                _drawText("STATS", new Vector2(invX, invY), 1.5f, new Vector4(1, 0.8f, 0.4f, 1));
                invY += lineH;
                _drawText($"  SPEED {p.Speed:F0}", new Vector2(invX, invY), 1.3f, new Vector4(0.8f, 0.8f, 0.8f, 1)); invY += lineH;
                _drawText($"  SHIELD {(int)p.ShieldCurrent}/{(int)p.ShieldMax}", new Vector2(invX, invY), 1.3f, new Vector4(0.3f, 0.6f, 1, 1)); invY += lineH;
                _drawText($"  COMBO {p.ComboKills}X", new Vector2(invX, invY), 1.3f, new Vector4(1, 1, 0, 1)); invY += lineH;
                invY += lineH * 0.5f;
                
                // AI Brain
                if (_world.Has<AIBehavior>(e))
                {
                    var ai = _world.Get<AIBehavior>(e);
                    _drawText("AI BRAIN", new Vector2(invX, invY), 1.5f, new Vector4(0.4f, 1, 0.4f, 1));
                    invY += lineH;
                    _drawText($"  BRAVERY {ai.BraveryScore:F2}", new Vector2(invX, invY), 1.3f, new Vector4(1, 0.5f, 0, 1)); invY += lineH;
                    _drawText($"  CONFIDENCE {ai.AccuracyConfidence:F2}", new Vector2(invX, invY), 1.3f, new Vector4(0.8f, 0.8f, 0, 1)); invY += lineH;
                    _drawText($"  ENGAGE DIST {ai.PreferredEngageDistance:F0}U", new Vector2(invX, invY), 1.3f, new Vector4(0.5f, 0.8f, 1, 1)); invY += lineH;
                    _drawText($"  KILLS {ai.KillsThisLife} DEATHS {ai.DeathsTotal}", new Vector2(invX, invY), 1.3f, new Vector4(0.8f, 0.8f, 0.8f, 1)); invY += lineH;
                    _drawText($"  ROLE {ai.CurrentRole}", new Vector2(invX, invY), 1.3f, new Vector4(0.6f, 1, 0.8f, 1)); invY += lineH;
                }
                
                _drawText("PRESS I TO CLOSE", new Vector2(invX + 30, invY + lineH), 1.2f, new Vector4(0.5f, 0.5f, 0.5f, 0.7f));
            }
        }
        private static readonly System.Collections.Generic.Dictionary<char, ushort> _font = new()
        {
            {'0', 0b111_101_101_101_111}, {'1', 0b010_010_010_010_010}, {'2', 0b111_001_111_100_111},
            {'3', 0b111_001_111_001_111}, {'4', 0b101_101_111_001_001}, {'5', 0b111_100_111_001_111},
            {'6', 0b111_100_111_101_111}, {'7', 0b111_001_001_001_001}, {'8', 0b111_101_111_101_111},
            {'9', 0b111_101_111_001_111}, {' ', 0b000_000_000_000_000}, {'-', 0b000_000_111_000_000},
            {'A', 0b111_101_111_101_101}, {'B', 0b111_101_110_101_111}, {'C', 0b111_100_100_100_111},
            {'D', 0b110_101_101_101_110}, {'E', 0b111_100_111_100_111}, {'F', 0b111_100_111_100_100},
            {'G', 0b111_100_101_101_111}, {'H', 0b101_101_111_101_101}, {'I', 0b111_010_010_010_111},
            {'J', 0b001_001_001_101_111}, {'K', 0b101_101_110_101_101}, {'L', 0b100_100_100_100_111},
            {'M', 0b101_111_101_101_101}, {'N', 0b111_101_101_101_101}, {'O', 0b111_101_101_101_111},
            {'P', 0b111_101_111_100_100}, {'Q', 0b111_101_111_001_001}, {'R', 0b111_101_111_101_101},
            {'S', 0b111_100_111_001_111}, {'T', 0b111_010_010_010_010}, {'U', 0b101_101_101_101_111},
            {'V', 0b101_101_101_101_010}, {'W', 0b101_101_101_111_101}, {'X', 0b101_101_010_101_101},
            {'Y', 0b101_101_111_001_001}, {'Z', 0b111_001_010_100_111},
            {'.', 0b000_000_000_000_010}, {':', 0b000_010_000_010_000}, {'/', 0b001_001_010_100_100},
            {'+', 0b000_010_111_010_000}, {'(', 0b011_100_100_100_011}, {')', 0b110_001_001_001_110}
        };

        private void _drawText(string text, Vector2 pos, float scale, Vector4 color)
        {
            float charWidth = 8 * scale;
            float charHeight = 12 * scale;
            float pixelSize = 2 * scale;
            float spacing = 2 * scale;

            for (int i = 0; i < text.Length; i++)
            {
                char c = char.ToUpper(text[i]);
                if (_font.TryGetValue(c, out ushort mask))
                {
                    for (int bit = 0; bit < 15; bit++)
                    {
                        if (((mask >> (14 - bit)) & 1) == 1)
                        {
                            int row = bit / 3;
                            int col = bit % 3;
                            Vector2 pPos = pos + new Vector2(i * (charWidth + spacing) + col * pixelSize, row * pixelSize);
                            _renderer.DrawUI(pPos, new Vector2(pixelSize, pixelSize), color);
                        }
                    }
                }
            }
        }

        // 🏆 FLEET STRENGTH COMPARISON BAR — at-a-glance fleet HP ratio
        private void _drawFleetStrengthBar(Vector2 screen)
        {
            float barW = 400;
            float barH = 18;
            float totalWidth = BattleState.RedHPPercent + BattleState.BlueHPPercent;
            if (totalWidth <= 0) return;

            Vector2 barPos = new Vector2(screen.X / 2 - barW / 2, 55);

            // Background
            _renderer.DrawUI(barPos - new Vector2(2), new Vector2(barW + 4, barH + 4), new Vector4(0, 0, 0, 0.8f));

            // Red portion (left)
            float redWidth = barW * (BattleState.RedHPPercent / totalWidth);
            _renderer.DrawUI(barPos, new Vector2(redWidth, barH), new Vector4(0.9f, 0.15f, 0.1f, 0.9f));

            // Blue portion (right)
            float blueWidth = barW - redWidth;
            _renderer.DrawUI(barPos + new Vector2(redWidth, 0), new Vector2(blueWidth, barH), new Vector4(0.15f, 0.5f, 0.9f, 0.9f));

            // Labels
            _drawText($"RED {BattleState.RedAlive}/{BattleState.RedTotal}", barPos + new Vector2(-120, 2), 1.2f, new Vector4(1, 0.3f, 0.2f, 1));
            _drawText($"BLU {BattleState.BlueAlive}/{BattleState.BlueTotal}", barPos + new Vector2(barW + 10, 2), 1.2f, new Vector4(0.3f, 0.6f, 1, 1));

            // Kill scores centered
            if (BattleState.RedKills + BattleState.BlueKills > 0)
            {
                _drawText($"{BattleState.RedKills}", barPos + new Vector2(barW / 2 - 30, 2), 1.1f, new Vector4(1, 0.5f, 0.3f, 0.8f));
                _drawText($"{BattleState.BlueKills}", barPos + new Vector2(barW / 2 + 10, 2), 1.1f, new Vector4(0.3f, 0.7f, 1, 0.8f));
            }
        }

        // 💀 KILL FEED — recent ship sinkings (right side below fleet panel)
        private void _drawKillFeed(Vector2 screen)
        {
            var kills = BattleState.GetKillFeed();
            if (kills.Count == 0) return;

            float feedX = screen.X - 350;
            float feedY = 400; // Below the blue fleet panel
            float lineH = 18;

            // Semi-transparent background
            float bgH = kills.Count * lineH + 10;
            _renderer.DrawUI(new Vector2(feedX - 5, feedY - 5), new Vector2(345, bgH), new Vector4(0, 0, 0, 0.5f));

            for (int i = 0; i < kills.Count; i++)
            {
                string msg = kills[i];
                if (string.IsNullOrEmpty(msg)) continue;

                // Color based on content
                Vector4 color;
                if (msg.Contains("RED"))
                    color = new Vector4(1, 0.4f, 0.3f, 0.9f);
                else if (msg.Contains("BLU"))
                    color = new Vector4(0.3f, 0.6f, 1, 0.9f);
                else if (msg.Contains("VICTORIOUS"))
                    color = new Vector4(1, 1, 0, 1);
                else
                    color = new Vector4(0.8f, 0.8f, 0.8f, 0.8f);

                // Fade older entries
                float alpha = 0.5f + 0.5f * ((float)i / kills.Count);
                color.W *= alpha;

                _drawText(msg.Replace("💀 ", ""), new Vector2(feedX, feedY + i * lineH), 1.0f, color);
            }
        }

        // 🏆 VICTORY BANNER — dramatic overlay when battle ends
        private void _drawVictoryBanner(Vector2 screen)
        {
            if (!BattleState.IsBattleOver) return;

            // Full-width darkened stripe
            float bannerY = screen.Y / 2 - 60;
            _renderer.DrawUI(new Vector2(0, bannerY), new Vector2(screen.X, 120), new Vector4(0, 0, 0, 0.7f));

            // Winner color
            Vector4 winColor = BattleState.WinnerName == "RED"
                ? new Vector4(1, 0.3f, 0.15f, 1)
                : new Vector4(0.2f, 0.6f, 1, 1);

            // Top accent line
            _renderer.DrawUI(new Vector2(0, bannerY), new Vector2(screen.X, 4), winColor);
            // Bottom accent line
            _renderer.DrawUI(new Vector2(0, bannerY + 116), new Vector2(screen.X, 4), winColor);

            // VICTORY text
            string victoryText = $"{BattleState.WinnerName} FLEET VICTORIOUS";
            _drawText(victoryText, new Vector2(screen.X / 2 - victoryText.Length * 12, bannerY + 15), 3.0f, winColor);

            // Stats line
            string statsText = $"RED: {BattleState.RedKills} KILLS  --  BLU: {BattleState.BlueKills} KILLS  --  TIME: {BattleState.BattleTime:F0}S";
            _drawText(statsText, new Vector2(screen.X / 2 - statsText.Length * 5, bannerY + 70), 1.5f, new Vector4(0.9f, 0.9f, 0.9f, 0.9f));
        }

        // ⚓ FLEET STATUS PANEL — shows ship counts, types, and total HP
        private void _drawFleetPanel(Vector2 screen, int fleetId, FactionType faction, Vector2 pos, Vector4 color)
        {
            float panelW = 250;
            float panelH = 300; // Expanded for new ship types
            
            // Background panel
            _renderer.DrawUI(pos, new Vector2(panelW, panelH), new Vector4(0.05f, 0.08f, 0.12f, 0.85f));
            // Top accent bar
            _renderer.DrawUI(pos, new Vector2(panelW, 3), color);
            
            // Fleet name
            string fleetName = faction == FactionType.Red ? "RED FLEET" : "BLUE FLEET";
            _drawText(fleetName, pos + new Vector2(8, 8), 1.6f, color);
            
            // Count ships by type
            int bbAlive = 0, cvAlive = 0, caAlive = 0, ddAlive = 0, tbAlive = 0, ssAlive = 0;
            int bbTotal = 0, cvTotal = 0, caTotal = 0, ddTotal = 0, tbTotal = 0, ssTotal = 0;
            float totalHP = 0, totalMaxHP = 0;
            
            _world.Query(in _maritimeShipHpQuery, 
                (ref ShipComponent ship, ref Health h, ref Faction f) =>
            {
                if (f.Type != faction) return;
                
                bool alive = !h.IsDead;
                switch (ship.Type)
                {
                    case ShipType.Battleship:  bbTotal++; if (alive) { bbAlive++; totalHP += h.Current; } totalMaxHP += h.Max; break;
                    case ShipType.Carrier:     cvTotal++; if (alive) { cvAlive++; totalHP += h.Current; } totalMaxHP += h.Max; break;
                    case ShipType.Cruiser:     caTotal++; if (alive) { caAlive++; totalHP += h.Current; } totalMaxHP += h.Max; break;
                    case ShipType.Destroyer:   ddTotal++; if (alive) { ddAlive++; totalHP += h.Current; } totalMaxHP += h.Max; break;
                    case ShipType.TorpedoBoat: tbTotal++; if (alive) { tbAlive++; totalHP += h.Current; } totalMaxHP += h.Max; break;
                    case ShipType.Submarine:   ssTotal++; if (alive) { ssAlive++; totalHP += h.Current; } totalMaxHP += h.Max; break;
                }
            });
            
            // Count active aircraft ✈️
            int aircraftCount = 0;
            _world.Query(in _maritimeAircraftCountQuery, 
                (ref AircraftComponent ac, ref Health ah) =>
            {
                if (ac.Faction == faction && !ah.IsDead) aircraftCount++;
            });
            
            int totalAlive = bbAlive + cvAlive + caAlive + ddAlive + tbAlive + ssAlive;
            int totalShips = bbTotal + cvTotal + caTotal + ddTotal + tbTotal + ssTotal;
            
            // Ship type rows
            float rowY = 40;
            float rowH = 20;
            Vector4 dimColor = color * 0.6f; dimColor.W = 0.7f;
            Vector4 deadColor = new Vector4(0.4f, 0.4f, 0.4f, 0.5f);
            
            // BB row
            if (bbTotal > 0)
            {
                Vector4 c = bbAlive > 0 ? color : deadColor;
                _drawText($"BB  {bbAlive}/{bbTotal}", pos + new Vector2(12, rowY), 1.1f, c);
                for (int i = 0; i < bbTotal; i++)
                {
                    Vector4 boxC = i < bbAlive ? color : new Vector4(0.2f, 0.2f, 0.2f, 0.5f);
                    _renderer.DrawUI(pos + new Vector2(140 + i * 18, rowY + 3), new Vector2(14, 12), boxC);
                }
                rowY += rowH;
            }
            
            // CV row ✈️
            if (cvTotal > 0)
            {
                Vector4 c = cvAlive > 0 ? new Vector4(0.2f, 0.8f, 0.3f, 1.0f) : deadColor; // Green for carriers
                _drawText($"CV  {cvAlive}/{cvTotal}", pos + new Vector2(12, rowY), 1.1f, c);
                for (int i = 0; i < cvTotal; i++)
                {
                    Vector4 boxC = i < cvAlive ? c : new Vector4(0.2f, 0.2f, 0.2f, 0.5f);
                    _renderer.DrawUI(pos + new Vector2(140 + i * 18, rowY + 3), new Vector2(14, 12), boxC);
                }
                rowY += rowH;
            }
            
            // CA row
            if (caTotal > 0)
            {
                Vector4 c = caAlive > 0 ? color : deadColor;
                _drawText($"CA  {caAlive}/{caTotal}", pos + new Vector2(12, rowY), 1.1f, c);
                for (int i = 0; i < caTotal; i++)
                {
                    Vector4 boxC = i < caAlive ? dimColor : new Vector4(0.2f, 0.2f, 0.2f, 0.5f);
                    _renderer.DrawUI(pos + new Vector2(140 + i * 14, rowY + 3), new Vector2(10, 12), boxC);
                }
                rowY += rowH;
            }
            
            // DD row
            if (ddTotal > 0)
            {
                Vector4 c = ddAlive > 0 ? color : deadColor;
                _drawText($"DD  {ddAlive}/{ddTotal}", pos + new Vector2(12, rowY), 1.1f, c);
                for (int i = 0; i < ddTotal; i++)
                {
                    Vector4 boxC = i < ddAlive ? dimColor : new Vector4(0.2f, 0.2f, 0.2f, 0.5f);
                    _renderer.DrawUI(pos + new Vector2(140 + i * 14, rowY + 3), new Vector2(10, 12), boxC);
                }
                rowY += rowH;
            }
            
            // TB row
            if (tbTotal > 0)
            {
                Vector4 c = tbAlive > 0 ? dimColor : deadColor;
                _drawText($"TB  {tbAlive}/{tbTotal}", pos + new Vector2(12, rowY), 1.0f, c);
                rowY += rowH;
            }
            
            // SS row
            if (ssTotal > 0)
            {
                Vector4 c = ssAlive > 0 ? dimColor : deadColor;
                _drawText($"SS  {ssAlive}/{ssTotal}", pos + new Vector2(12, rowY), 1.0f, c);
                rowY += rowH;
            }
            
            // Aircraft count ✈️ (always show)
            {
                Vector4 airColor = aircraftCount > 0 
                    ? new Vector4(0.2f, 0.8f, 0.3f, 0.9f) 
                    : new Vector4(0.4f, 0.4f, 0.4f, 0.6f);
                _drawText($"AIR {aircraftCount}", pos + new Vector2(12, rowY), 1.0f, airColor);
                rowY += rowH;
            }
            
            // Total fleet status
            rowY += 4;
            _drawText($"SHIPS: {totalAlive}/{totalShips}", pos + new Vector2(12, rowY), 1.2f, new Vector4(1, 1, 1, 0.9f));
            
            // HP Bar
            rowY += 22;
            float barW = panelW - 24;
            float barH = 12;
            float hpFrac = totalMaxHP > 0 ? totalHP / totalMaxHP : 0;
            
            // Background
            _renderer.DrawUI(pos + new Vector2(12, rowY), new Vector2(barW, barH), new Vector4(0.15f, 0.15f, 0.15f, 0.8f));
            // Fill
            Vector4 hpColor = hpFrac > 0.5f ? new Vector4(0.1f, 0.9f, 0.3f, 0.9f) :
                              hpFrac > 0.25f ? new Vector4(1, 0.8f, 0, 0.9f) :
                              new Vector4(1, 0.2f, 0.1f, 0.9f);
            _renderer.DrawUI(pos + new Vector2(12, rowY), new Vector2(barW * hpFrac, barH), hpColor);
            
            // HP text
            _drawText($"{(int)totalHP}/{(int)totalMaxHP}", pos + new Vector2(barW / 2 - 30, rowY - 1), 0.9f, new Vector4(1, 1, 1, 0.8f));
        }

        private void _drawRadar(Vector2 screen, float dt)
        {
            // --- ZOOM INPUT (click zoom button on radar) ---
            _radarKeyDebounce -= dt;
            try {
                var mouse = GameEngine.Instance?.InputContext?.Mice?.FirstOrDefault();
                if (mouse != null && _radarKeyDebounce <= 0) {
                    var mousePos = mouse.Position;
                    // Zoom button area (matches rendering position below)
                    float _rcX = screen.X - 220, _rcY = screen.Y - 220, _rr = 200.0f;
                    Vector2 _zbPos = new Vector2(_rcX - _rr + 4, _rcY + _rr - 30);
                    Vector2 _zbSz = new Vector2(60, 24);
                    if (mouse.IsButtonPressed(Silk.NET.Input.MouseButton.Left)) {
                        if (mousePos.X >= _zbPos.X && mousePos.X <= _zbPos.X + _zbSz.X &&
                            mousePos.Y >= _zbPos.Y && mousePos.Y <= _zbPos.Y + _zbSz.Y) {
                            _radarZoom = (_radarZoom % 3) + 1;
                            _radarKeyDebounce = 0.3f;
                        }
                    }
                }
            } catch { }

            Vector2 radarCenter = new Vector2(screen.X - 220, screen.Y - 220);
            float radarRadius = 200.0f;
            float radarRange = _radarZoom switch { 1 => 2000.0f, 2 => 4000.0f, _ => 8000.0f };

            // 1. Background
            _renderer.DrawUI(radarCenter - new Vector2(radarRadius + 4), new Vector2((radarRadius + 4) * 2), new Vector4(0.02f, 0.05f, 0.1f, 0.9f));

            // 2. Range Rings (simple thin lines)
            for (int r = 1; r <= 3; r++)
            {
                float radius = (radarRadius / 3) * r;
                int segments = 60;
                for (int s = 0; s < segments; s++)
                {
                    float a1 = (MathF.PI * 2 / segments) * s;
                    Vector2 rPos = radarCenter + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius;
                    _renderer.DrawUI(rPos, new Vector2(1, 1), new Vector4(0, 0.3f, 0.4f, 0.25f));
                }
            }

            // 3. Crosshairs
            _renderer.DrawUI(radarCenter - new Vector2(radarRadius, 0.5f), new Vector2(radarRadius * 2, 1), new Vector4(0, 0.25f, 0.35f, 0.15f));
            _renderer.DrawUI(radarCenter - new Vector2(0.5f, radarRadius), new Vector2(1, radarRadius * 2), new Vector4(0, 0.25f, 0.35f, 0.15f));

            // 3b. 500m GRID LINES on radar 🗺️
            {
                float gridSpacing = 500.0f;
                float pixelsPerUnit = radarRadius / radarRange;
                Vector4 gridCol = new Vector4(0, 0.3f, 0.4f, 0.12f);
                // We don't know camera center yet, so draw grid centered on radar
                // Grid lines at fixed world intervals — offset by camera position calculated later
                // For now, draw uniform grid lines across the radar
                int lineCount = (int)(radarRange / gridSpacing) * 2 + 1;
                float halfRange = radarRange;
                for (int i = -lineCount; i <= lineCount; i++)
                {
                    float worldOffset = i * gridSpacing;
                    float px = worldOffset * pixelsPerUnit;
                    if (MathF.Abs(px) > radarRadius) continue;
                    // Vertical line
                    float lineTop = MathF.Sqrt(MathF.Max(0, radarRadius * radarRadius - px * px));
                    _renderer.DrawUI(radarCenter + new Vector2(px - 0.5f, -lineTop), new Vector2(1, lineTop * 2), gridCol);
                    // Horizontal line
                    float lineLeft = MathF.Sqrt(MathF.Max(0, radarRadius * radarRadius - px * px));
                    _renderer.DrawUI(radarCenter + new Vector2(-lineLeft, px - 0.5f), new Vector2(lineLeft * 2, 1), gridCol);
                }
            }

            // 4. Sweeper
            _radarSweepAngle += dt * 2.0f;
            if (_radarSweepAngle > MathF.PI * 2) _radarSweepAngle -= MathF.PI * 2;
            Vector2 beamDir = new Vector2(MathF.Cos(_radarSweepAngle), MathF.Sin(_radarSweepAngle));
            for(int i = 0; i < 25; i++)
            {
                float d = (radarRadius / 25) * i;
                float alpha = 0.3f * (1.0f - (float)i / 25);
                _renderer.DrawUI(radarCenter + beamDir * d, new Vector2(2, 2), new Vector4(0, 1.0f, 0.5f, alpha));
            }

            // 5. Find the follow-target position (the actual ship/entity the camera follows)
            Vector3 cameraCenter = Vector3.Zero;
            Vector3 camPos = Vector3.Zero;
            bool foundCenter = false;
            
            _world.Query(in _maritimeCameraQuery, (ref Transform camT, ref CameraFollow follow) => {
                if (foundCenter) return;
                
                camPos = camT.Position;

                // Use the followed entity's position, not the camera's (camera is offset high above)
                if (follow.Target != Entity.Null && _world.IsAlive(follow.Target) && _world.Has<Transform>(follow.Target)) {
                    cameraCenter = _world.Get<Transform>(follow.Target).Position;
                    foundCenter = true;
                } else {
                    // Fallback: use camera position projected onto water plane
                    cameraCenter = new Vector3(camT.Position.X, 0, camT.Position.Z);
                    foundCenter = true;
                }
            });
            if (!foundCenter) return;

            // 5b. Calculate View Rotation for Heading-Up Display 🧭
            // We construct the View Matrix (World -> Camera Space) from the LookAt vector.
            // This ensures alignment even if camT.Rotation is not updated properly.
            // Note: CameraCenter might need offset? Usually Camera looks slightly ahead?
            // If CameraFollow looks exactly at target center, then LookAt(camPos, targetPos) is correct.
            var viewMat = Matrix4x4.CreateLookAt(camPos, cameraCenter, Vector3.UnitY);
            Quaternion camRotInverse = Quaternion.CreateFromRotationMatrix(viewMat);
            
            // 6. Ship blips — colored by FACTION
            _world.Query(in _maritimeRadarShipQuery, 
                (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref Faction f) =>
            {
                if (h.IsDead) return;
                
                // 🌊 STEALTH: Submerged subs flicker on radar
                if (ship.IsSubmerged)
                {
                    // Only show if friendly or within detection range
                    float subFlicker = MathF.Sin(_radarSweepAngle * 5f + e.Id) * 0.5f + 0.5f;
                    if (subFlicker < 0.4f) return; // Intermittent blip
                }
                
                Vector3 worldRel = t.Position - cameraCenter;
                if (worldRel.LengthSquared() > radarRange * radarRange * 1.5f) return; // Coarse check

                // Rotate into Camera Space
                Vector3 rel = Vector3.Transform(worldRel, camRotInverse);
                
                Vector2 radarPos = new Vector2(rel.X, rel.Z) * (radarRadius / radarRange);
                
                if (radarPos.Length() > radarRadius - 6) return;

                // Differentiated blip sizes by ship class
                float blipSize = ship.Type switch
                {
                    ShipType.Carrier => 9.0f,        // Massive ✈️
                    ShipType.Battleship => 8.0f,     // Capital
                    ShipType.Cruiser => 6.0f,
                    ShipType.Destroyer => 5.0f,
                    ShipType.Submarine => 4.0f,
                    _ => 4.0f                        // TB etc
                };
                if (ship.Role == ShipRole.Flagship) blipSize = 10.0f;

                // Use actual Faction for color
                Vector4 col = f.Type switch {
                    FactionType.Red => new Vector4(1, 0.2f, 0.15f, 0.9f),
                    FactionType.Blue => new Vector4(0, 0.6f, 1, 0.9f),
                    _ => new Vector4(0, 0.9f, 0.4f, 0.9f)
                };

                Vector2 blipPos = radarCenter + radarPos;
                _renderer.DrawUI(blipPos - new Vector2(blipSize/2), new Vector2(blipSize), col);
            });
            
            // 6b. Aircraft blips ✈️ — small bright markers
            _world.Query(in _maritimeRadarAircraftQuery, 
                (ref AircraftComponent ac, ref Transform t, ref Health h) =>
            {
                if (h.IsDead) return;
                
                Vector3 worldRel = t.Position - cameraCenter;
                if (worldRel.LengthSquared() > radarRange * radarRange * 1.5f) return;
                
                Vector3 rel = Vector3.Transform(worldRel, camRotInverse);
                Vector2 radarPos = new Vector2(rel.X, rel.Z) * (radarRadius / radarRange);
                if (radarPos.Length() > radarRadius - 6) return;
                
                // Bright green/yellow marker for aircraft
                Vector4 col = ac.Faction switch {
                    FactionType.Red => new Vector4(1, 0.6f, 0.2f, 0.85f),   // Orange for red aircraft
                    FactionType.Blue => new Vector4(0.2f, 0.8f, 1, 0.85f),  // Cyan for blue aircraft
                    _ => new Vector4(0.5f, 1, 0.5f, 0.85f)
                };
                
                Vector2 blipPos = radarCenter + radarPos;
                _renderer.DrawUI(blipPos - new Vector2(2), new Vector2(4), col);  // Small blip
            });
            // 6c. Atoll markers 🏝️ — always visible, clamped to edge if out of range
            _world.Query(in _maritimeRadarAtollQuery, 
                (ref ShipComponent ship, ref Transform t, ref Health h, ref Faction f) =>
            {
                if (ship.Role != ShipRole.Atoll) return;
                
                Vector3 worldRel = t.Position - cameraCenter;
                Vector3 rel = Vector3.Transform(worldRel, camRotInverse);
                Vector2 radarPos = new Vector2(rel.X, rel.Z) * (radarRadius / radarRange);
                
                // Clamp to radar edge if out of range
                float dist = radarPos.Length();
                if (dist > radarRadius - 12)
                {
                    radarPos = Vector2.Normalize(radarPos) * (radarRadius - 12);
                }
                
                Vector4 col = f.Type switch {
                    FactionType.Red => new Vector4(1, 0.3f, 0.2f, 1.0f),
                    FactionType.Blue => new Vector4(0.2f, 0.5f, 1, 1.0f),
                    _ => new Vector4(0, 1, 0.5f, 1)
                };
                
                Vector2 blipPos = radarCenter + radarPos;
                // Draw diamond shape (4 small squares rotated)
                float s = 5;
                _renderer.DrawUI(blipPos - new Vector2(s, s/2), new Vector2(s*2, s), col);
                _renderer.DrawUI(blipPos - new Vector2(s/2, s), new Vector2(s, s*2), col);
            });

            // 7. Center marker (you) — bright green cross
            _renderer.DrawUI(radarCenter - new Vector2(8, 2), new Vector2(16, 4), new Vector4(0, 1, 0.5f, 1));
            _renderer.DrawUI(radarCenter - new Vector2(2, 8), new Vector2(4, 16), new Vector4(0, 1, 0.5f, 1));

            // 8. Clickable zoom button (bottom-left of radar)
            string zoomLabel = $"{_radarZoom}X";
            float rangeKm = radarRange / 1000f;
            Vector2 zoomBtnPos = radarCenter + new Vector2(-radarRadius + 4, radarRadius - 30);
            Vector2 zoomBtnSize = new Vector2(60, 24);
            // Button background
            _renderer.DrawUI(zoomBtnPos, zoomBtnSize, new Vector4(0, 0.3f, 0.4f, 0.7f));
            // Button border
            _renderer.DrawUI(zoomBtnPos, new Vector2(zoomBtnSize.X, 1), new Vector4(0, 0.6f, 0.7f, 0.6f));
            _renderer.DrawUI(zoomBtnPos + new Vector2(0, zoomBtnSize.Y - 1), new Vector2(zoomBtnSize.X, 1), new Vector4(0, 0.6f, 0.7f, 0.6f));
            // Button text
            _drawText(zoomLabel, zoomBtnPos + new Vector2(4, 4), 1.0f, new Vector4(0, 1, 0.6f, 1));
            _drawText($"{rangeKm:0.0}KM", zoomBtnPos + new Vector2(30, 7), 0.6f, new Vector4(0, 0.7f, 0.5f, 0.8f));

            // 9. Border
            float b = radarRadius + 4;
            _renderer.DrawUI(radarCenter - new Vector2(b, b), new Vector2(b * 2, 2), new Vector4(0, 0.4f, 0.5f, 0.5f));
            _renderer.DrawUI(radarCenter - new Vector2(b, b), new Vector2(2, b * 2), new Vector4(0, 0.4f, 0.5f, 0.5f));
            _renderer.DrawUI(radarCenter + new Vector2(b - 2, -b), new Vector2(2, b * 2), new Vector4(0, 0.4f, 0.5f, 0.5f));
            _renderer.DrawUI(radarCenter + new Vector2(-b, b - 2), new Vector2(b * 2, 2), new Vector4(0, 0.4f, 0.5f, 0.5f));
        }

        // ⚓ SHIP HP BARS — floating health indicators above each ship
        private void _drawShipHPBars()
        {
            // Determine which entity is currently followed
            Entity followedEntity = Entity.Null;
            _world.Query(in _maritimeHPBarCameraQuery, (ref CameraFollow follow) =>
            {
                followedEntity = follow.Target;
            });

            _world.Query(in _maritimeHPBarShipQuery, 
                (Entity e, ref ShipComponent ship, ref Transform t, ref Health h, ref Faction f) =>
            {
                if (h.IsDead || ship.IsSinking) return; // No HP bar for dead/sinking ships
                if (ship.IsSubmerged) return; // No HP bar for hidden subs

                // Project to screen
                Vector3 barWorldPos = t.Position + Vector3.UnitY * 6.0f;
                Vector2 screenPos = _renderer.WorldToScreen(barWorldPos);
                
                // Off-screen check
                if (screenPos.X < -200 || screenPos.X > 3000 || screenPos.Y < -200 || screenPos.Y > 2000) return;

                float hpPct = Math.Clamp(h.Current / h.Max, 0, 1);
                
                // Bar dimensions — tiny to avoid covering ship models
                float barWidth = ship.Type switch
                {
                    ShipType.Battleship => 20.0f,
                    ShipType.Carrier => 20.0f,
                    ShipType.Cruiser => 16.0f,
                    ShipType.Destroyer => 12.0f,
                    _ => 10.0f
                };
                float barHeight = 2.0f;
                float halfW = barWidth / 2;
                screenPos.Y += 20; // Push bar well below the ship model

                // === FACTION-COLORED HP BARS ===
                // Red fleet: warm red/orange tones. Blue fleet: cool blue/cyan tones.
                bool isRed = f.Type == FactionType.Red;

                // Background (dark, with faction tint)
                Vector4 bgTint = isRed
                    ? new Vector4(0.15f, 0.02f, 0.02f, 0.75f)  // Dark red bg
                    : new Vector4(0.02f, 0.05f, 0.15f, 0.75f); // Dark blue bg
                _renderer.DrawUI(new Vector2(screenPos.X - halfW - 1, screenPos.Y - 1), 
                    new Vector2(barWidth + 2, barHeight + 2), bgTint);

                // HP fill: faction-tinted, dims at low HP
                Vector4 hpColor;
                if (isRed)
                {
                    // Red fleet: bright orange-red (full HP) → dark red (low HP)
                    hpColor = hpPct > 0.6f
                        ? new Vector4(1.0f, 0.45f, 0.15f, 0.9f)   // Orange-red (healthy)
                        : hpPct > 0.3f
                            ? new Vector4(0.9f, 0.25f, 0.1f, 0.9f) // Red (damaged)
                            : new Vector4(0.6f, 0.1f, 0.05f, 0.9f); // Dark red (critical)
                }
                else
                {
                    // Blue fleet: bright cyan-blue (full HP) → dark blue (low HP)
                    hpColor = hpPct > 0.6f
                        ? new Vector4(0.15f, 0.75f, 1.0f, 0.9f)   // Bright cyan (healthy)
                        : hpPct > 0.3f
                            ? new Vector4(0.1f, 0.5f, 0.9f, 0.9f)  // Blue (damaged)
                            : new Vector4(0.05f, 0.25f, 0.6f, 0.9f); // Dark blue (critical)
                }

                _renderer.DrawUI(new Vector2(screenPos.X - halfW, screenPos.Y), 
                    new Vector2(barWidth * hpPct, barHeight), hpColor);

                // Faction accent strip on left edge (always visible as a quick ID color)
                Vector4 accentColor = isRed
                    ? new Vector4(1.0f, 0.3f, 0.15f, 1.0f)
                    : new Vector4(0.2f, 0.6f, 1.0f, 1.0f);
                _renderer.DrawUI(new Vector2(screenPos.X - halfW - 1, screenPos.Y - 1),
                    new Vector2(2, barHeight + 2), accentColor);

                // ⭐ Flagship marker
                if (ship.Role == ShipRole.Flagship)
                {
                    _drawText("★", new Vector2(screenPos.X - 6, screenPos.Y - 16), 1.4f, 
                        new Vector4(1.0f, 0.9f, 0.2f, 1.0f));
                }

                // 🌊 SUBMARINE X MARKER — visible crosshair when submerged
                if (ship.Type == ShipType.Submarine && ship.IsSubmerged)
                {
                    Vector4 xColor = isRed 
                        ? new Vector4(1.0f, 0.4f, 0.3f, 0.9f) 
                        : new Vector4(0.3f, 0.8f, 1.0f, 0.9f);
                    float xSize = 12;
                    // Draw X as two crossing lines using thin rectangles
                    for (int xi = 0; xi < (int)xSize; xi++)
                    {
                        _renderer.DrawUI(new Vector2(screenPos.X - xSize + xi * 2, screenPos.Y - xSize + xi * 2), 
                            new Vector2(3, 3), xColor);
                        _renderer.DrawUI(new Vector2(screenPos.X + xSize - xi * 2, screenPos.Y - xSize + xi * 2), 
                            new Vector2(3, 3), xColor);
                    }
                    _drawText("SUB", new Vector2(screenPos.X - 12, screenPos.Y + 14), 0.9f, xColor);
                }

                // 🚢 SHIP NAME LABEL — show type + fleet on ALL ships
                string shipTypeName = ship.Type switch
                {
                    ShipType.Battleship => "BB",
                    ShipType.Carrier => "CV",
                    ShipType.Cruiser => "CA",
                    ShipType.Destroyer => "DD",
                    ShipType.TorpedoBoat => "TB",
                    ShipType.Submarine => "SS",
                    _ => "??"
                };
                string fleetTag = f.Type == FactionType.Red ? "RED" : "BLU";
                Vector4 tagColor = f.Type == FactionType.Red 
                    ? new Vector4(1.0f, 0.4f, 0.3f, 0.85f) 
                    : new Vector4(0.3f, 0.7f, 1.0f, 0.85f);

                if (e == followedEntity)
                {
                    // Enhanced label for followed ship
                    string fullLabel = ship.Role == ShipRole.Flagship 
                        ? $"★ {fleetTag} {ship.Type.ToString().ToUpper()} ★"
                        : $"{fleetTag} {ship.Type.ToString().ToUpper()}";
                    float labelWidth = fullLabel.Length * 9 + 12;
                    
                    // Label background
                    _renderer.DrawUI(new Vector2(screenPos.X - labelWidth / 2, screenPos.Y - 35), 
                        new Vector2(labelWidth, 20), new Vector4(0.02f, 0.03f, 0.08f, 0.85f));
                    
                    // Label border (faction color)
                    _renderer.DrawUI(new Vector2(screenPos.X - labelWidth / 2, screenPos.Y - 35), 
                        new Vector2(labelWidth, 2), tagColor);
                    
                    // Label text
                    _drawText(fullLabel, new Vector2(screenPos.X - labelWidth / 2 + 6, screenPos.Y - 31), 
                        1.2f, tagColor);
                    
                    // Selection brackets ▸ ◂ flanking the HP bar
                    _drawText(".", new Vector2(screenPos.X - halfW - 18, screenPos.Y - 2), 1.6f, tagColor);
                    _drawText(".", new Vector2(screenPos.X + halfW + 6, screenPos.Y - 2), 1.6f, tagColor);
                }
                else
                {
                    // Compact label for all other ships: "RED BB" or "BLU DD"
                    string compactLabel = $"{fleetTag} {shipTypeName}";
                    float labelW = compactLabel.Length * 7 + 4;
                    _drawText(compactLabel, new Vector2(screenPos.X - labelW / 2, screenPos.Y - 18), 
                        0.9f, tagColor);
                }
            });
        }

        /// <summary>
        /// 📜 Real-time battle log — scrolling combat feed at bottom-center
        /// </summary>
        private void _drawBattleLog(Vector2 screen)
        {
            var entries = BattleLog.GetRecent(10);
            if (entries.Count == 0) return;

            float logW = 380;
            float logH = entries.Count * 18 + 12;
            float logX = screen.X / 2 - logW / 2;
            float logY = screen.Y - logH - 30;

            // Background
            _renderer.DrawUI(new Vector2(logX, logY), new Vector2(logW, logH), new Vector4(0, 0, 0, 0.6f));
            // Border
            _renderer.DrawUI(new Vector2(logX, logY), new Vector2(logW, 2), new Vector4(0.3f, 0.6f, 0.8f, 0.7f));

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                Vector4 color = entry.Type switch
                {
                    BattleLogType.Hit => new Vector4(1.0f, 0.8f, 0.3f, 0.9f),       // Yellow
                    BattleLogType.Sunk => new Vector4(1.0f, 0.3f, 0.1f, 1.0f),       // Red
                    BattleLogType.Launch => new Vector4(0.3f, 0.8f, 1.0f, 0.9f),     // Cyan
                    BattleLogType.Stealth => new Vector4(0.5f, 0.9f, 0.5f, 0.9f),    // Green
                    BattleLogType.Critical => new Vector4(1.0f, 0.1f, 0.1f, 1.0f),   // Bright red
                    _ => new Vector4(0.7f, 0.7f, 0.7f, 0.8f)                         // Grey
                };
                
                // Fade older entries
                float age = (float)(DateTime.Now - entry.Timestamp).TotalSeconds;
                if (age > 8) color.W *= 0.4f;
                else if (age > 5) color.W *= 0.7f;

                // Fleet-based color override — RED fleet = warm red, BLU fleet = cool blue
                if (entry.Message.Contains("RED", StringComparison.OrdinalIgnoreCase))
                    color = new Vector4(1f, 0.45f, 0.35f, color.W);
                else if (entry.Message.Contains("BLU", StringComparison.OrdinalIgnoreCase))
                    color = new Vector4(0.4f, 0.75f, 1f, color.W);

                _drawText(entry.Message, new Vector2(logX + 8, logY + 6 + i * 18), 1.2f, color);
            }
        }

        /// <summary>
        /// 🎯 Show currently followed ship/aircraft info
        /// </summary>
        private void _drawFollowingLabel(Vector2 screen)
        {
            Entity followTarget = Entity.Null;
            _world.Query(in _maritimeFollowLabelCamQuery, (ref CameraFollow follow) =>
            {
                followTarget = follow.Target;
            });

            if (followTarget == Entity.Null || !_world.IsAlive(followTarget)) return;

            string label = "";
            Vector4 labelColor = new Vector4(1, 1, 1, 0.9f);

            if (_world.Has<ShipComponent>(followTarget))
            {
                var ship = _world.Get<ShipComponent>(followTarget);
                var hp = _world.Has<Health>(followTarget) ? _world.Get<Health>(followTarget) : default;
                string fleet = FleetHelper.IsRedSide(ship.FleetId) ? "RED" : "BLUE";
                string typeName = ship.Role == ShipRole.Atoll ? "ATOLL AIRFIELD" : ship.Type.ToString();
                string role = ship.Role == ShipRole.Flagship ? " ★FLAGSHIP" : "";
                label = $"▶ {fleet} {typeName}{role}  HP: {(int)hp.Current}/{(int)hp.Max}";
                labelColor = FleetHelper.IsRedSide(ship.FleetId) 
                    ? new Vector4(1.0f, 0.4f, 0.3f, 1.0f) 
                    : new Vector4(0.4f, 0.7f, 1.0f, 1.0f);
            }
            else if (_world.Has<AircraftComponent>(followTarget))
            {
                var ac = _world.Get<AircraftComponent>(followTarget);
                var hp = _world.Has<Health>(followTarget) ? _world.Get<Health>(followTarget) : default;
                string fleet = FleetHelper.IsRedSide(ac.FleetId) ? "RED" : "BLUE";
                string acType = ac.IsFighter ? "Corsair Fighter" : (ac.IsTorpedoBomber ? "Torpedo Bomber" : "Dive Bomber");
                label = $"▶ {fleet} ✈ {acType} ({ac.State})  HP: {(int)hp.Current}/{(int)hp.Max}";
                labelColor = FleetHelper.IsRedSide(ac.FleetId) 
                    ? new Vector4(1.0f, 0.6f, 0.2f, 1.0f)  // Orange for Red aircraft
                    : new Vector4(0.3f, 0.8f, 1.0f, 1.0f);  // Cyan for Blue aircraft
            }

            if (label.Length > 0)
            {
                float labelW = label.Length * 10 + 20;
                float labelX = screen.X / 2 - labelW / 2;
                // Dark background behind label
                _renderer.DrawUI(new Vector2(labelX, 76), new Vector2(labelW, 22), new Vector4(0.02f, 0.03f, 0.08f, 0.8f));
                _drawText(label, new Vector2(labelX + 10, 79), 1.4f, labelColor);
            }

            // Controls hint at bottom
            _renderer.DrawUI(new Vector2(10, screen.Y - 80), new Vector2(220, 75), new Vector4(0.02f, 0.03f, 0.08f, 0.7f));
            _drawText("1/2: FLEET  |  M: MAP", new Vector2(15, screen.Y - 60), 1.0f, new Vector4(0.5f, 0.7f, 0.9f, 0.8f));
            _drawText("TAB/←/→: CYCLE SHIPS", new Vector2(15, screen.Y - 45), 1.0f, new Vector4(0.5f, 0.7f, 0.9f, 0.8f));
            _drawText("F: CYCLE AIRCRAFT ✈", new Vector2(15, screen.Y - 30), 1.0f, new Vector4(0.9f, 0.8f, 0.3f, 0.8f));
            _drawText("X: CYCLE SUBS 🌊", new Vector2(15, screen.Y - 15), 1.0f, new Vector4(0.3f, 0.9f, 0.7f, 0.8f));
        }
    }
}
