using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Convoy protection scenario system for maritime mode.
/// Manages escort/intercept objectives with merchant ships and waypoint navigation. ⚓🚢
/// </summary>
public class ConvoySystem : ISystem
{
    private readonly World _world;
    private float _spawnTimer = 0;
    private int _merchantsSaved = 0;
    private int _merchantsSunk = 0;
    private bool _convoyActive = false;
    private readonly List<Vector3> _convoyWaypoints = new();

    public int MerchantsSaved => _merchantsSaved;
    public int MerchantsSunk => _merchantsSunk;
    public bool IsActive => _convoyActive;

    public ConvoySystem(World world)
    {
        _world = world;
        
        // Default convoy route — straight across theater
        _convoyWaypoints.Add(new Vector3(-3000, 0, 0));
        _convoyWaypoints.Add(new Vector3(-1000, 0, 500));
        _convoyWaypoints.Add(new Vector3(1000, 0, -500));
        _convoyWaypoints.Add(new Vector3(3000, 0, 0));
    }

    public void StartConvoy(int merchantCount = 3)
    {
        _convoyActive = true;
        _merchantsSaved = 0;
        _merchantsSunk = 0;

        for (int i = 0; i < merchantCount; i++)
        {
            SpawnMerchant(i);
        }
        
        BattleLog.Add("⚓ CONVOY SCENARIO: Protect the merchant ships!", BattleLogType.Info);
    }

    public void Update(float dt)
    {
        if (!_convoyActive) return;

        // Update merchant ship navigation along waypoints
        var merchantQuery = new QueryDescription().WithAll<MerchantShip, Transform, Health>();
        int aliveCount = 0;

        _world.Query(in merchantQuery, (Entity e, ref MerchantShip merchant, ref Transform t, ref Health h) =>
        {
            if (h.IsDead)
            {
                if (!merchant.Counted)
                {
                    _merchantsSunk++;
                    merchant.Counted = true;
                    BattleLog.Add($"💥 Merchant ship SUNK! ({_merchantsSunk} lost)", BattleLogType.Sunk);
                }
                return;
            }

            aliveCount++;

            // Navigate to current waypoint
            if (merchant.CurrentWaypointIndex < _convoyWaypoints.Count)
            {
                var target = _convoyWaypoints[merchant.CurrentWaypointIndex];
                var dir = target - t.Position;
                
                if (dir.Length() < 100f)
                {
                    merchant.CurrentWaypointIndex++;
                    if (merchant.CurrentWaypointIndex >= _convoyWaypoints.Count)
                    {
                        // Merchant reached destination!
                        _merchantsSaved++;
                        merchant.Counted = true;
                        h.Current = 0; // Remove from play
                        BattleLog.Add($"✅ Merchant ship arrived safely! ({_merchantsSaved} saved)", BattleLogType.Info);
                        return;
                    }
                }
                else
                {
                    // Move toward waypoint
                    var moveDir = Vector3.Normalize(dir);
                    t.Position += moveDir * merchant.Speed * dt;
                }
            }
        });

        // Check if convoy scenario is complete
        if (aliveCount == 0 && (_merchantsSaved + _merchantsSunk) > 0)
        {
            _convoyActive = false;
            float successRate = (float)_merchantsSaved / (_merchantsSaved + _merchantsSunk);
            string result = successRate >= 0.5f ? "VICTORY" : "DEFEAT";
            BattleLog.Add($"⚓ CONVOY {result}! {_merchantsSaved} saved, {_merchantsSunk} lost ({successRate:P0})", BattleLogType.Info);
        }
    }

    private void SpawnMerchant(int index)
    {
        var startPos = _convoyWaypoints[0] + new Vector3(0, 0, index * 150f);
        _world.Create(
            new Transform(startPos) { Scale = new Vector3(80, 30, 200) },
            new MeshRenderer("cube") { Color = new Vector4(0.6f, 0.5f, 0.3f, 1) }, // Brown merchant hull
            new Health(500f),
            new Faction(FactionType.Blue),
            new MerchantShip { Speed = 8f, CargoValue = 100f, CurrentWaypointIndex = 1 }
        );
    }
}

/// <summary>Merchant ship component for convoy scenarios.</summary>
public struct MerchantShip
{
    public float Speed;
    public float CargoValue;
    public int CurrentWaypointIndex;
    public bool Counted; // Whether this ship has been tallied in results

    public MerchantShip()
    {
        Speed = 8f;
        CargoValue = 100f;
        CurrentWaypointIndex = 0;
        Counted = false;
    }
}
