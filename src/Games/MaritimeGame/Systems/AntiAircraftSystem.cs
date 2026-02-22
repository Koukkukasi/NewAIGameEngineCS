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
            // Fire AA every 0.5 seconds to avoid excessive projectile spam
            _aaTimer -= dt;
            if (_aaTimer > 0) return;
            _aaTimer = 0.5f;

            // Collect all aircraft positions first
            var aircraftData = new System.Collections.Generic.List<(Entity entity, Vector3 pos, int fleetId)>();
            var aircraftQuery = new QueryDescription().WithAll<AircraftComponent, Transform>();
            _world.Query(in aircraftQuery, (Entity e, ref AircraftComponent ac, ref Transform at) =>
            {
                aircraftData.Add((e, at.Position, ac.FleetId));
            });

            if (aircraftData.Count == 0) return;

            // Each ship fires AA at nearest enemy aircraft in range
            var shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, Faction>();
            _world.Query(in shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Faction faction) =>
            {
                // Submarines and torpedo boats don't have AA
                if (ship.Type == ShipType.Submarine) return;
                if (ship.Type == ShipType.TorpedoBoat) return;

                // AA range and damage based on ship type
                float aaRange = ship.Type switch {
                    ShipType.Carrier => 800f,     // Carriers have BEST AA — self-defense priority!
                    ShipType.Battleship => 500f,
                    ShipType.Cruiser => 900f,     // Cruisers = BEST AA escorts (Atlanta-class!)
                    ShipType.Destroyer => 400f,
                    _ => 300f
                };
                float aaDamage = ship.Type switch {
                    ShipType.Carrier => 60f,      // Carrier AA batteries — heaviest!
                    ShipType.Battleship => 40f,
                    ShipType.Cruiser => 75f,      // Cruiser AA batteries — heaviest in fleet!
                    ShipType.Destroyer => 25f,
                    _ => 15f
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

                // AA hit chance based on range (closer = higher chance)
                float hitChance = 1.0f - (nearestDist / aaRange) * 0.7f; // 30-100% based on range
                if (_rnd.NextDouble() > hitChance) return; // Miss!

                // HITSCAN: Apply damage DIRECTLY to the aircraft 🎯
                if (_world.IsAlive(nearestAircraft) && _world.Has<Health>(nearestAircraft))
                {
                    ref var aircraftHealth = ref _world.Get<Health>(nearestAircraft);
                    aircraftHealth.Current -= aaDamage;
                }

                // Spawn tracer projectile for VISUAL EFFECT only (no collision damage)
                Vector3 aaFirePos = t.Position + Vector3.UnitY * 15f; // Fire from above deck
                Vector3 dir = Vector3.Normalize(nearestPos - aaFirePos);
                float speed = 400f;

                // Small bright yellow tracer
                _world.Create(
                    new Transform(aaFirePos) { Scale = new Vector3(2f) },
                    new MeshRenderer("sphere") { 
                        Color = new Vector4(1f, 0.9f, 0.3f, 1f), // Bright yellow tracer
                        ShaderId = "unlit" 
                    },
                    new RigidBody(BodyType.Dynamic, 0.1f) { InitialVelocity = dir * speed },
                    new Lifetime(nearestDist / speed + 0.3f) // Tracer lifetime
                );
            });
        }
    }
}
