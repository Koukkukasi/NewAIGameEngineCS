using System;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems;

namespace TankGame.Systems;

/// <summary>
/// Battle phase management, win/loss detection, restart after round ends.
/// </summary>
public class TankBattleSystem : ISystem
{
    private readonly World _world;
    private float _diagTimer = 0f;
    private float _wreckTimer = 0f;
    private bool _battleEnded = false;
    private float _restartTimer = -1f;
    private string _winner = "";
    private bool _initialCountSet = false;
    
    // Persistent across rounds
    public static int RoundNumber => BattleState.RoundNumber;
    public static int AxisWins => BattleState.AxisRoundWins;
    public static int AlliedWins => BattleState.AlliedRoundWins;
    private int _initialAxisCount = 0;
    private int _initialAlliesCount = 0;
    
    /// <summary>Set this callback to respawn all forces when a round restarts.</summary>
    public static Action? OnRestartRound { get; set; }

    public enum BattlePhase { Approach, Engagement, Decisive, Mopup }
    public BattlePhase Phase { get; private set; } = BattlePhase.Approach;
    private float _phaseTimer = 0f;

    public TankBattleSystem(World world) => _world = world;

    public void Update(float dt)
    {
        if (dt <= 0 || dt > 0.5f) return;

        // === RESTART COUNTDOWN ===
        if (_restartTimer > 0f)
        {
            _restartTimer -= dt;
            if (_restartTimer <= 0f)
            {
                RestartBattle();
            }
            return;
        }

        if (_battleEnded) return;

        _phaseTimer += dt;
        _diagTimer += dt;
        _wreckTimer += dt;

        if (_diagTimer >= 2.0f) { _diagTimer = 0f; RunDiagnostics(); }
        if (_wreckTimer >= 10.0f) { _wreckTimer = 0f; CleanupWrecks(); }
        UpdatePhase();
    }

    private void RunDiagnostics()
    {
        int axisAlive = 0, alliesAlive = 0;

        var tankQuery = new QueryDescription().WithAll<TankComponent, Health>();
        _world.Query(in tankQuery, (ref TankComponent tank, ref Health h) =>
        {
            if (!h.IsDead && !tank.IsDestroyed)
            {
                if (tank.IsAxis) axisAlive++; else alliesAlive++;
            }
        });

        // Capture initial counts on first diagnostic run
        if (!_initialCountSet && (axisAlive > 0 || alliesAlive > 0))
        {
            _initialAxisCount = axisAlive;
            _initialAlliesCount = alliesAlive;
            _initialCountSet = true;
            Console.WriteLine($"[BATTLE] Initial forces — Axis:{_initialAxisCount} Allies:{_initialAlliesCount}");
        }

        Console.WriteLine($"[DIAG] Axis:{axisAlive}/{_initialAxisCount} | Allies:{alliesAlive}/{_initialAlliesCount} | Phase:{Phase}");

        // Victory detection: one side has 0 alive AND the other had tanks initially
        if (_initialCountSet)
        {
            if (axisAlive == 0 && _initialAxisCount > 0)
            {
                _winner = "ALLIES";
                BattleState.AlliedRoundWins++;
                BattleState.IsBattleOver = true;
                BattleState.WinnerName = "ALLIES";
                Console.WriteLine($"[BATTLE] 🏆 ALLIES WIN Round {RoundNumber}! (Axis {AxisWins} - Allies {AlliedWins})");
                _battleEnded = true;
                _restartTimer = 5.0f;
            }
            else if (alliesAlive == 0 && _initialAlliesCount > 0)
            {
                _winner = "AXIS";
                BattleState.AxisRoundWins++;
                BattleState.IsBattleOver = true;
                BattleState.WinnerName = "AXIS";
                Console.WriteLine($"[BATTLE] 🏆 AXIS WINS Round {RoundNumber}! (Axis {AxisWins} - Allies {AlliedWins})");
                _battleEnded = true;
                _restartTimer = 5.0f;
            }
        }

        if (_battleEnded) PrintBattleSummary();
    }

    private void RestartBattle()
    {
        Console.WriteLine("[BATTLE] 🔄 RESTARTING ROUND...");
        
        // Destroy all tank entities + children + projectiles + VFX
        var entitiesToDestroy = new System.Collections.Generic.List<Entity>();
        
        var tankQuery = new QueryDescription().WithAll<TankComponent>();
        _world.Query(in tankQuery, (Entity e, ref TankComponent _) => entitiesToDestroy.Add(e));
        
        var detailQuery = new QueryDescription().WithAll<TankDetail>();
        _world.Query(in detailQuery, (Entity e, ref TankDetail _) => entitiesToDestroy.Add(e));
        
        var projQuery = new QueryDescription().WithAll<Projectile>();
        _world.Query(in projQuery, (Entity e, ref Projectile _) => entitiesToDestroy.Add(e));
        
        // Destroy VFX (things with Lifetime, like track trails, explosions)
        var vfxQuery = new QueryDescription().WithAll<Lifetime>();
        _world.Query(in vfxQuery, (Entity e, ref Lifetime _) => entitiesToDestroy.Add(e));
        
        foreach (var e in entitiesToDestroy)
            if (_world.IsAlive(e)) _world.Destroy(e);
        
        Console.WriteLine($"[BATTLE] Cleaned up {entitiesToDestroy.Count} entities");
        
        // Reset state
        BattleState.RoundNumber++;
        _battleEnded = false;
        _restartTimer = -1f;
        _phaseTimer = 0f;
        _diagTimer = 0f;
        _wreckTimer = 0f;
        Phase = BattlePhase.Approach;
        _winner = "";
        _initialCountSet = false;
        _initialAxisCount = 0;
        _initialAlliesCount = 0;
        BattleState.IsBattleOver = false;
        BattleState.WinnerName = "";
        
        // Respawn all forces via callback
        OnRestartRound?.Invoke();
        
        Console.WriteLine("[BATTLE] ⚔️ New round started!");
    }

    private void UpdatePhase()
    {
        var oldPhase = Phase;
        Phase = _phaseTimer switch
        {
            < 15f  => BattlePhase.Approach,
            < 60f  => BattlePhase.Engagement,
            < 180f => BattlePhase.Decisive,
            _      => BattlePhase.Mopup
        };
        if (Phase != oldPhase)
        {
            Console.WriteLine($"[BATTLE] Phase: {oldPhase} → {Phase}");
            BattleState.CurrentPhase = Phase.ToString().ToUpper();
        }
    }

    private void CleanupWrecks()
    {
        // Only darken wrecks visually, don't destroy them (to preserve total count)
        var query = new QueryDescription().WithAll<TankComponent, Health>();
        _world.Query(in query, (Entity e, ref TankComponent tank, ref Health h) =>
        {
            if (tank.IsDestroyed && _world.Has<MeshRenderer>(e))
            {
                ref var mesh = ref _world.Get<MeshRenderer>(e);
                mesh.Color = new Vector4(0.15f, 0.12f, 0.10f, 0.8f);
            }
        });
    }

    private void PrintBattleSummary()
    {
        Console.WriteLine("════════════════════════════════════");
        Console.WriteLine($"  {_winner} VICTORY — BATTLE REPORT");
        Console.WriteLine("════════════════════════════════════");
        var query = new QueryDescription().WithAll<TankComponent>();
        _world.Query(in query, (ref TankComponent tank) =>
        {
            if (tank.KillCount > 0)
                Console.WriteLine($"  🎖️ {tank.CommanderName}'s {tank.Type} — {tank.KillCount} kills");
        });
        Console.WriteLine("════════════════════════════════════");
    }
}
