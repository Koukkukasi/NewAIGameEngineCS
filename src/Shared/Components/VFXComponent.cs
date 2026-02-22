using System.Numerics;
using MemoryPack;

namespace Shared.Components
{
    [MemoryPackable]
    public partial struct VFXComponent
    {
        public Vector4 BaseColor;
        public float LastFlashTime;

        public VFXComponent(Vector4 baseColor)
        {
            BaseColor = baseColor;
            LastFlashTime = -1f;
        }
    }
}
