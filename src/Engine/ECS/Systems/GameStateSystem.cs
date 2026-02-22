using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Handles round management, win conditions, and game state transitions.
/// Extracted from GameLogicSystem to isolate game flow logic.
/// </summary>
public class GameStateSystem : ISystem
{
    private readonly World _world;
    private float _accumulatedTime;

    // Round Management State
    public static float RoundTimer = 180.0f;
    public static bool EliminationMode = true;
    public static int RedTeamKills = 0;
    public static int BlueTeamKills = 0;
    public static bool RoundEnded = false;
    public static string WinMessage = "";

    private readonly QueryDescription _playerQuery = new QueryDescription().WithAll<Player, Transform, RigidBody>();
    private readonly QueryDescription _voidCrystalQuery = new QueryDescription().WithAll<Transform, VoidCrystal, Health>();
    private readonly QueryDescription _sideGoalQuery = new QueryDescription().WithAll<Transform, SideGoal>();
    private readonly QueryDescription _exitQuery = new QueryDescription().WithAll<Transform, ExitPoint, MeshRenderer>();

    public GameStateSystem(World world)
    {
        _world = world;
    }

    public void Update(float dt)
    {
        _accumulatedTime += dt;

        UpdateRoundTimer(dt);
        UpdateCrystals(dt);
        UpdateSideGoals();
        UpdateExitPoints();
    }

    private void UpdateRoundTimer(float dt)
    {
        if (RoundEnded) return;

        RoundTimer -= dt;

        // Count surviving players per team
        int redAlive = 0, blueAlive = 0;
        _world.Query(in _playerQuery, (ref Player p, ref Health h, ref Faction f) =>
        {
            if (h.Current > 0)
            {
                if (f.Type == FactionType.Red) redAlive++;
                else if (f.Type == FactionType.Blue) blueAlive++;
            }
        });

        // WIN CONDITION 1: Time Up!
        if (RoundTimer <= 0)
        {
            RoundEnded = true;
            if (RedTeamKills > BlueTeamKills)
                WinMessage = $"⏰ TIME UP! RED TEAM WINS! ({RedTeamKills} vs {BlueTeamKills} kills)";
            else if (BlueTeamKills > RedTeamKills)
                WinMessage = $"⏰ TIME UP! BLUE TEAM WINS! ({BlueTeamKills} vs {RedTeamKills} kills)";
            else
                WinMessage = $"⏰ TIME UP! IT'S A TIE! ({RedTeamKills} kills each)";
            Console.WriteLine($"\n🏆🏆🏆 {WinMessage} 🏆🏆🏆\n");
        }
        // WIN CONDITION 2: Last Team Standing!
        else if (EliminationMode && _accumulatedTime > 5.0f)
        {
            if (redAlive == 0 && blueAlive > 0)
            {
                RoundEnded = true;
                WinMessage = $"💀 BLUE TEAM WINS! All red players eliminated!";
                Console.WriteLine($"\n🏆🏆🏆 {WinMessage} 🏆🏆🏆\n");
            }
            else if (blueAlive == 0 && redAlive > 0)
            {
                RoundEnded = true;
                WinMessage = $"💀 RED TEAM WINS! All blue players eliminated!";
                Console.WriteLine($"\n🏆🏆🏆 {WinMessage} 🏆🏆🏆\n");
            }
        }

        // Log timer every 30 seconds
        if ((int)RoundTimer % 30 == 0 && (int)(RoundTimer + dt) % 30 != 0)
            Console.WriteLine($"[Round] ⏱️ {RoundTimer:F0}s remaining | Red: {RedTeamKills} kills | Blue: {BlueTeamKills} kills");
    }

    private void UpdateCrystals(float dt)
    {
        int crystalsDestroyed = 0;
        int numRedOuter = 0;
        int numBlueOuter = 0;
        var ancients = new System.Collections.Generic.List<(Entity Ent, int TeamId)>();
        var crystalsToRemove = new System.Collections.Generic.List<Entity>();

        _world.Query(in _voidCrystalQuery, (Entity e, ref VoidCrystal vc, ref Health h, ref Transform t) =>
        {
            if (h.Current <= 0)
            {
                crystalsToRemove.Add(e);
                crystalsDestroyed++;
                GameEngine.Instance?.SpawnExplosion(t.Position, 3.0f, new Vector4(0.8f, 0, 1, 1));
                Console.WriteLine($"[Objective] VOID CRYSTAL DESTROYED at {t.Position}! 🔮💥");
            }
            else
            {
                if (vc.IsMainCrystal)
                    ancients.Add((e, vc.TeamId));
                else
                {
                    if (vc.TeamId == 0) numRedOuter++;
                    else if (vc.TeamId == 1) numBlueOuter++;
                }
            }
        });

        // Unlock ancients if defenses are down
        foreach (var ancient in ancients)
        {
            ref var vc = ref _world.Get<VoidCrystal>(ancient.Ent);
            bool shouldBeVulnerable = (ancient.TeamId == 0 && numRedOuter == 0) ||
                                      (ancient.TeamId == 1 && numBlueOuter == 0);

            if (vc.IsVulnerable != shouldBeVulnerable)
            {
                vc.IsVulnerable = shouldBeVulnerable;
                if (shouldBeVulnerable)
                {
                    Console.WriteLine($"[GameState] TEAM {ancient.TeamId} ANCIENT IS NOW VULNERABLE! 🔥💀");
                    _world.Get<MeshRenderer>(ancient.Ent).Color = new Vector4(1, 1, 1, 1);
                }
            }
        }

        foreach (var e in crystalsToRemove)
        {
            // Massive reward to all players
            _world.Query(in _playerQuery, (ref Player p) =>
            {
                p.LastReward += 1000.0f;
                p.CumulativeReward += 1000.0f;
            });
            _world.Destroy(e);
        }

        // If crystals were destroyed, check exit activation
        if (crystalsDestroyed > 0 && (GameEngine.Instance == null || !GameEngine.Instance.DisableAutoRespawn))
        {
            _world.Query(in _exitQuery, (Entity exitEnt, ref ExitPoint ep, ref MeshRenderer mr) =>
            {
                ep.ActivatedGoals += crystalsDestroyed;
                if (ep.ActivatedGoals >= ep.RequiredGoals)
                {
                    ep.IsActive = true;
                    mr.Color = new Vector4(1.0f, 0.84f, 0.0f, 1.0f);
                    Console.WriteLine(">>> 🏛️ EXIT POINT UNLOCKED! GO TO CENTER! 🏆 <<<");
                }
            });
        }
    }

    private void UpdateSideGoals()
    {
        var players = new System.Collections.Generic.List<Vector3>();
        _world.Query(in _playerQuery, (ref Transform tp) => { players.Add(tp.Position); });

        int goalsTriggered = 0;
        var goalsToRemove = new System.Collections.Generic.List<Entity>();

        _world.Query(in _sideGoalQuery, (Entity sideGoalEnt, ref Transform tGoal) =>
        {
            foreach (var pPos in players)
            {
                if (Vector3.Distance(tGoal.Position, pPos) < 4.0f)
                {
                    goalsTriggered++;
                    goalsToRemove.Add(sideGoalEnt);
                    break;
                }
            }
        });

        foreach (var e in goalsToRemove) _world.Destroy(e);

        if (goalsTriggered > 0 && (GameEngine.Instance == null || !GameEngine.Instance.DisableAutoRespawn))
        {
            _world.Query(in _exitQuery, (Entity exitEnt, ref ExitPoint ep, ref MeshRenderer mr) =>
            {
                ep.ActivatedGoals += goalsTriggered;
                if (ep.ActivatedGoals >= ep.RequiredGoals)
                {
                    ep.IsActive = true;
                    mr.Color = new Vector4(1.0f, 0.84f, 0.0f, 1.0f);
                    Console.WriteLine(">>> 🏛️ EXIT POINT UNLOCKED! GO TO CENTER! 🏆 <<<");
                }
            });
        }
    }

    private void UpdateExitPoints()
    {
        var activeExits = new System.Collections.Generic.List<(Entity Ent, Vector3 Pos)>();
        _world.Query(in _exitQuery, (Entity e, ref Transform t, ref ExitPoint ep) =>
        {
            if (ep.IsActive) activeExits.Add((e, t.Position));
        });

        foreach (var exit in activeExits)
        {
            bool exitTriggered = false;
            Vector3 exitPos = exit.Pos;

            _world.Query(in _playerQuery, (Entity pEnt, ref Player p, ref Transform tp) =>
            {
                if (exitTriggered) return;
                float dist = Vector3.Distance(
                    new Vector3(tp.Position.X, 0, tp.Position.Z),
                    new Vector3(exitPos.X, 0, exitPos.Z));
                if (dist < 8.0f)
                {
                    Console.WriteLine(">>> 🏆 EXIT REACHED! VICTORY! 🏆 <<<");
                    p.LastReward += 1000.0f;
                    p.CumulativeReward += 1000.0f;
                    Console.WriteLine($"[Victory] Player {p.Name} reached the exit!");
                    exitTriggered = true;
                }
            });

            if (exitTriggered)
            {
                GameEngine.Instance?.TriggerReset();
                if (_world.IsAlive(exit.Ent) && _world.Has<ExitPoint>(exit.Ent))
                {
                    ref var ep = ref _world.Get<ExitPoint>(exit.Ent);
                    ep.IsActive = false;
                }
            }
        }
    }

    /// <summary>
    /// Reset state for a new round.
    /// </summary>
    public void ResetRound()
    {
        RoundTimer = 180.0f;
        RoundEnded = false;
        RedTeamKills = 0;
        BlueTeamKills = 0;
        WinMessage = "";
        _accumulatedTime = 0;
        Console.WriteLine("[GameState] Round state reset 🚀");
    }
}
