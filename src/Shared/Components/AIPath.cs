using System.Collections.Generic;
using System.Numerics;

namespace Shared.Components
{
    public partial struct AIPath
    {
        public List<Vector3>? Nodes;
        public int CurrentNodeIndex;
        public Vector3 TargetPosition;
        public bool NeedsRecalculation;
        public float StuckTimer; // Added for Anti-Stuck logic 🛡️🏗️
        public Vector3 LastSavedPosition; // For position-based stuck detection
        public Vector3 SpawnPosition; // 🏠 Original spawn location for room tethering

        public AIPath(Vector3 target)
        {
            Nodes = new List<Vector3>();
            CurrentNodeIndex = 0;
            TargetPosition = target;
            NeedsRecalculation = true;
            StuckTimer = 0;
            LastSavedPosition = Vector3.Zero;
            SpawnPosition = target; // Remember where we spawned!
        }
    }
}
