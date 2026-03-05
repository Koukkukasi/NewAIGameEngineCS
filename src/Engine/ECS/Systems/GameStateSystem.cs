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

    // 🏰 DUNGEON DEPTH — tracks how deep the player has gone
    public static int DungeonDepth = 1;
    public static bool IsFloorTransition = false; // True when descending (not a full restart)
    public static float FloorTransitionTimer = 0; // For UI transition effect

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

        // Removed: Console round timer (perf)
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
                    Console.WriteLine(">>> 🏛️ EXIT POINT UNLOCKED! FIND THE PORTAL! 🏆 <<<");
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
                    Console.WriteLine(">>> 🏛️ EXIT POINT UNLOCKED! FIND THE PORTAL! 🏆 <<<");
                }
            });
        }
    }

    private void UpdateExitPoints()
    {
        // Exit detection is now handled by GameLogicSystem (co-op: either player triggers floor advance for both)
        // This method is kept for potential future use but the logic has moved.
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
        // Only reset depth on full restart (not floor transition)
        if (!IsFloorTransition)
        {
            DungeonDepth = 1;
            Console.WriteLine("[GameState] Full reset — back to Floor 1 🚀");
        }
        else
        {
            IsFloorTransition = false;
            Console.WriteLine($"[GameState] Floor transition — now on Floor {DungeonDepth} 🏰");
        }
        Console.WriteLine("[GameState] Round state reset 🚀");
    }
}
