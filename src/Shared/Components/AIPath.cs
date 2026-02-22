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

        public AIPath(Vector3 target)
        {
            Nodes = new List<Vector3>();
            CurrentNodeIndex = 0;
            TargetPosition = target;
            NeedsRecalculation = true;
            StuckTimer = 0;
        }
    }
}
