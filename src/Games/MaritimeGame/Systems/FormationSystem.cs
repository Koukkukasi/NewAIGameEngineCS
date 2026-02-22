using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.ECS.Systems; // For ISystem

namespace MaritimeGame.Systems
{
    /// <summary>
    /// FormationSystem - Enables pack hunting and tactical formations for AI agents.
    /// Creates emergent group behavior where AI coordinate attacks on objectives.
    /// </summary>
    public class FormationSystem : ISystem
    {
        private World _world;
        public bool Enabled { get; set; } = true;

        // Formation types
        public enum FormationType { None, Wedge, Line, Surround, PackHunt }

        // Squad tracking
        private Dictionary<int, Squad> _squads = new Dictionary<int, Squad>();
        private float _formationUpdateTimer = 0f;
        private const float FORMATION_UPDATE_INTERVAL = 0.5f; // Update every 500ms

        public class Squad
        {
            public int Id;
            public Entity Leader;
            public List<Entity> Members = new List<Entity>();
            public FormationType Formation = FormationType.PackHunt;
            public Vector3 TargetPosition;
            public Entity TargetEntity = Entity.Null;
            public float CohesionRadius = 25f;
        }

        public FormationSystem(World world)
        {
            _world = world;
        }

        public void Update(float dt)
        {
            if (!Enabled) return;

            _formationUpdateTimer += dt;
            if (_formationUpdateTimer < FORMATION_UPDATE_INTERVAL) return;
            _formationUpdateTimer = 0f;

            lock (_world)
            {
                // 1. Gather all ships grouped by FleetId
                var fleetShips = new Dictionary<int, List<(Entity Ent, Vector3 Pos, ShipRole Role)>>();
                var shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, Health>();
                
                _world.Query(in shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref Health h) =>
                {
                    if (h.IsDead) return;
                    if (!fleetShips.ContainsKey(ship.FleetId)) fleetShips[ship.FleetId] = new List<(Entity Ent, Vector3 Pos, ShipRole Role)>();
                    fleetShips[ship.FleetId].Add((e, t.Position, ship.Role));
                });

                // 2. Process each fleet
                foreach (var fleet in fleetShips)
                {
                    int fleetId = fleet.Key;
                    var ships = fleet.Value;
                    var flagships = ships.Where(s => s.Role == ShipRole.Flagship).ToList();
                    var escorts = ships.Where(s => s.Role == ShipRole.Escort).ToList();
                    var stickers = ships.Where(s => s.Role == ShipRole.Sticker).ToList();

                    if (flagships.Count == 0) continue; // No leader, no formation
                    var flagshipEnt = flagships[0].Ent;
                    var flagshipPos = flagships[0].Pos;
                    var flagshipRot = _world.Get<Transform>(flagshipEnt).Rotation;
                    Vector3 forward = Vector3.Transform(Vector3.UnitZ, flagshipRot);
                    Vector3 right = Vector3.Transform(Vector3.UnitX, flagshipRot);

                    // 3. APPLY FORMATIONS
                    
                    // ESCORTS: Line of Battle (Behind Flagship)
                    for (int i = 0; i < escorts.Count; i++)
                    {
                        var escort = escorts[i];
                        ref var ai = ref _world.Get<AIBehavior>(escort.Ent);
                        
                        // Position ships 15 units apart in a column behind flagship
                        Vector3 targetPos = flagshipPos - forward * (15.0f * (i + 1));
                        ai.FormationTarget = targetPos;
                        ai.HasFormationTarget = true;
                        ai.IsInFormation = true;
                    }

                    // STICKERS (Torpedo Boats): Screening Circle / Flanking
                    // Position them in a wider perimeter or flanking wings
                    for (int i = 0; i < stickers.Count; i++)
                    {
                        var sticker = stickers[i];
                        ref var ai = ref _world.Get<AIBehavior>(sticker.Ent);
                        
                        // Wings: Left/Right of flagship
                        float side = (i % 2 == 0) ? 1.0f : -1.0f;
                        Vector3 targetPos = flagshipPos + (right * side * 25.0f) + (forward * 10.0f);
                        ai.FormationTarget = targetPos;
                        ai.HasFormationTarget = true;
                        ai.IsInFormation = true;
                    }

                    // SCREENING (Destroyers): Forward ASW Picket
                    var screeners = ships.Where(s => s.Role == ShipRole.Screening).ToList();
                    for (int i = 0; i < screeners.Count; i++)
                    {
                        var screener = screeners[i];
                        if (!_world.Has<AIBehavior>(screener.Ent)) continue;
                        ref var ai = ref _world.Get<AIBehavior>(screener.Ent);
                        
                        // Arc ahead of flagship
                        float angle = ((float)i / Math.Max(screeners.Count - 1, 1) - 0.5f) * 1.2f; // -0.6 to 0.6 radians
                        float arcRadius = 200.0f;
                        Vector3 targetPos = flagshipPos + forward * (arcRadius * MathF.Cos(angle)) + right * (arcRadius * MathF.Sin(angle));
                        ai.FormationTarget = targetPos;
                        ai.HasFormationTarget = true;
                        ai.IsInFormation = true;
                    }
                }
            }
        }

        public Entity? GetSquadTarget(int squadId)
        {
            if (_squads.TryGetValue(squadId, out var squad))
                return squad.TargetEntity;
            return null;
        }
    }
}
