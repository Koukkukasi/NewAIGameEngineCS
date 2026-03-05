using System;
using System.Numerics;
using Arch.Core;
using Engine.ECS.Systems;
using Shared.Components;

namespace MaritimeGame.Systems
{
    /// <summary>
    /// Naval Level-of-Detail system — reduces rendering cost for distant ships
    /// by culling detail entities (turrets, markers) and fading ship alpha at extreme range.
    /// </summary>
    public class NavalLODSystem : ISystem
    {
        private World _world;
        private QueryDescription _cameraQuery;
        private QueryDescription _shipQuery;
        private QueryDescription _detailQuery;
        private float _lodTimer = 0f;
        private const float LOD_UPDATE_INTERVAL = 0.5f; // Update LOD twice per second

        // LOD distance thresholds
        private const float LOD1_DISTANCE = 5000f;   // Hide turret detail meshes
        private const float LOD2_DISTANCE = 12000f;  // Hide all detail entities
        private const float FADE_START = 18000f;      // Begin alpha fade
        private const float FADE_END = 25000f;        // Fully invisible (cull)

        public NavalLODSystem(World world)
        {
            _world = world;
            _cameraQuery = new QueryDescription().WithAll<Camera, Transform>();
            _shipQuery = new QueryDescription().WithAll<ShipComponent, Transform, MeshRenderer>();
            _detailQuery = new QueryDescription().WithAll<ShipDetail, Transform, MeshRenderer>();
        }

        public void Update(float dt)
        {
            _lodTimer += dt;
            if (_lodTimer < LOD_UPDATE_INTERVAL) return;
            _lodTimer = 0f;
            // Get camera position
            Vector3 camPos = Vector3.Zero;
            bool foundCamera = false;
            _world.Query(in _cameraQuery, (ref Camera c, ref Transform ct) =>
            {
                if (!foundCamera)
                {
                    camPos = ct.Position;
                    foundCamera = true;
                }
            });
            if (!foundCamera) return;

            // ═══ LOD FOR SHIP HULLS ═══
            // Alpha fade at extreme distance
            _world.Query(in _shipQuery, (Entity e, ref ShipComponent ship, ref Transform t, ref MeshRenderer mr) =>
            {
                float dist = Vector3.Distance(camPos, t.Position);

                if (dist > FADE_START)
                {
                    // Fade alpha from 1.0 → 0.0 between FADE_START and FADE_END
                    float fadeAlpha = 1.0f - Math.Clamp((dist - FADE_START) / (FADE_END - FADE_START), 0f, 1f);
                    mr.Color = new Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, fadeAlpha);
                }
                else
                {
                    // Ensure full alpha for ships in range
                    if (mr.Color.W < 0.99f && mr.Color.W > 0f)
                        mr.Color = new Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, 1.0f);
                }
            });

            // ═══ LOD FOR DETAIL ENTITIES (turrets, markers) ═══
            // Hide detail entities at medium distance, all details at far distance
            _world.Query(in _detailQuery, (Entity e, ref ShipDetail detail, ref Transform t, ref MeshRenderer mr) =>
            {
                // Get parent ship position for distance check
                if (detail.ParentShip == Entity.Null || !_world.IsAlive(detail.ParentShip)) return;
                if (!_world.Has<Transform>(detail.ParentShip)) return;

                Vector3 parentPos = _world.Get<Transform>(detail.ParentShip).Position;
                float dist = Vector3.Distance(camPos, parentPos);

                if (dist > LOD2_DISTANCE)
                {
                    // Hide ALL details at extreme range
                    mr.Color = new Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, 0f);
                }
                else if (dist > LOD1_DISTANCE && detail.IsTurret)
                {
                    // Hide turret details at medium range (small geometry)
                    float fadeAlpha = 1.0f - Math.Clamp((dist - LOD1_DISTANCE) / (LOD2_DISTANCE - LOD1_DISTANCE), 0f, 1f);
                    mr.Color = new Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, fadeAlpha);
                }
                else
                {
                    // Restore visibility for close details
                    if (mr.Color.W < 0.01f)
                        mr.Color = new Vector4(mr.Color.X, mr.Color.Y, mr.Color.Z, 1.0f);
                }
            });
        }
    }
}
