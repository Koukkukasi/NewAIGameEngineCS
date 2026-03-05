using System;
using System.Numerics;
using Arch.Core;
using Arch.Core.Extensions;
using Shared.Components;
using Engine;
using Engine.ECS.Systems;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// Anti-Aircraft (AA) defense system — ships automatically fire at nearby enemy aircraft.
    /// Battleships and cruisers have heavy AA, destroyers have light AA.
    /// </summary>
    public class AntiAircraftSystem : ISystem
    {
        private readonly World _world;
        private readonly Random _rnd = new Random();
        private float _aaTimer = 0;

        public AntiAircraftSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            // Fire AA every 1.5 seconds — aircraft need time to survive approach runs
            _aaTimer -= dt;
            if (_aaTimer > 0) return;
            _aaTimer = 1.5f;

            // Collect all aircraft positions first
            var aircraftData = new System.Collections.Generic.List<(Entity entity, Vector3 pos, int fleetId)>();
            var aircraftQuery = new QueryDescription().WithAll<AircraftComponent, Transform>();
            _world.Query(in aircraftQuery, (Entity e, ref AircraftComponent ac, ref Transform at) =>
            {
                aircraftData.Add((e, at.Position, ac.FleetId));
            });

            if (aircraftData.Count == 0) return;

            // Each ship fires AA at nearest enemy aircraft in range
            var shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, Faction, Health>();
            _world.Query(in shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Faction faction, ref Health shipHealth) =>
            {
                // Dead/sinking ships don't fire AA
                if (ship.IsSinking || shipHealth.IsDead) return;
                // Submarines and torpedo boats don't have AA
                if (ship.Type == ShipType.Submarine) return;
                if (ship.Type == ShipType.TorpedoBoat) return;

                // AA range and damage based on ship type
                // Cruisers = AA powerhouse (Atlanta-class doctrine)
                // Carriers = weakest AA (rely on escort screen)
                float aaRange = ship.Type switch {
                    ShipType.Carrier => 200f,     // Carriers have minimal self-defense AA
                    ShipType.Battleship => 350f,  // BB has decent AA batteries
                    ShipType.Cruiser => 1200f,    // Cruisers = BEST AA escorts! Wide umbrella covers capital ships
                    ShipType.Destroyer => 300f,
                    _ => 200f
                };
                float aaDamage = ship.Type switch {
                    ShipType.Carrier => 8f,       // Carrier AA — light pom-poms only
                    ShipType.Battleship => 15f,   // BB 40mm Bofors
                    ShipType.Cruiser => 30f,      // Cruiser AA batteries — heaviest!
                    ShipType.Destroyer => 12f,
                    _ => 5f
                };

                // Find nearest enemy aircraft
                Entity nearestAircraft = Entity.Null;
                float nearestDist = float.MaxValue;
                Vector3 nearestPos = Vector3.Zero;

                foreach (var (ae, aPos, aFleet) in aircraftData)
                {
                    if (FleetHelper.IsAllied(aFleet, ship.FleetId)) continue; // Don't shoot allied aircraft
                    if (!_world.IsAlive(ae)) continue;

                    float dist = Vector3.Distance(t.Position, aPos);
                    if (dist < aaRange && dist < nearestDist)
                    {
                        nearestDist = dist;
                        nearestAircraft = ae;
                        nearestPos = aPos;
                    }
                }

                if (nearestAircraft == Entity.Null) return;

                // ALWAYS spawn tracer (visual), but only apply damage on hit
                Vector3 aaFirePos = t.Position + Vector3.UnitY * 15f;
                Vector3 dir = Vector3.Normalize(nearestPos - aaFirePos);
                float speed = 250f;

                // Tracer count and size based on ship type — cruisers = AA KING
                int tracerCount = ship.Type switch {
                    ShipType.Cruiser => 3,     // Heavy AA battery — burst of 3
                    ShipType.Battleship => 2,  // Moderate AA
                    _ => 1                     // Carrier/Destroyer — light
                };
                float tracerScale = ship.Type switch {
                    ShipType.Cruiser => 10f,    // Big red tracers
                    ShipType.Battleship => 8f,  // Medium orange
                    _ => 4f
                };
                Vector4 tracerColor = ship.Type switch {
                    ShipType.Cruiser => new Vector4(1f, 0.3f, 0.2f, 1f),    // RED tracers — distinct!
                    ShipType.Battleship => new Vector4(1f, 0.6f, 0.2f, 1f), // Orange
                    _ => new Vector4(1f, 0.85f, 0.2f, 1f)                   // Yellow
                };

                // Muzzle flash
                _world.Create(
                    new Transform(aaFirePos) { Scale = new Vector3(tracerScale * 1.5f) },
                    new MeshRenderer("sphere") { 
                        Color = new Vector4(1f, 0.9f, 0.4f, 0.8f),
                        ShaderId = "unlit" 
                    },
                    new Lifetime(0.12f)
                );

                // Tracer burst
                for (int i = 0; i < tracerCount; i++)
                {
                    Vector3 spread = new Vector3(
                        (float)(_rnd.NextDouble() - 0.5) * 0.06f,
                        (float)(_rnd.NextDouble() - 0.5) * 0.06f,
                        (float)(_rnd.NextDouble() - 0.5) * 0.06f
                    );
                    _world.Create(
                        new Transform(aaFirePos) { Scale = new Vector3(tracerScale) },
                        new MeshRenderer("sphere") { 
                            Color = tracerColor,
                            ShaderId = "unlit" 
                        },
                        new RigidBody(BodyType.Dynamic, 0.1f) { InitialVelocity = Vector3.Normalize(dir + spread) * speed },
                        new Lifetime(nearestDist / speed + 0.3f)
                    );
                }

                // Damage only on hit roll
                float hitChance = 0.5f - (nearestDist / aaRange) * 0.4f;
                if (_rnd.NextDouble() > hitChance) return; // Miss! (tracers still fly)

                if (_world.IsAlive(nearestAircraft) && _world.Has<Health>(nearestAircraft))
                {
                    ref var aircraftHealth = ref _world.Get<Health>(nearestAircraft);
                    aircraftHealth.Current -= aaDamage;
                }
            });
        }
    }
}
