using System.Numerics;
using MemoryPack;

namespace Shared.Components
{
    public partial struct FloatingText
    {
        public string? Text;
        public Vector3 WorldPos;
        public Vector4 Color;
        public float Lifetime;
        public float MaxLifetime;

        public FloatingText(string text, Vector3 worldPos, Vector4 color, float lifetime = 1.0f)
        {
            Text = text;
            WorldPos = worldPos;
            Color = color;
            MaxLifetime = lifetime;
            Lifetime = lifetime;
        }
    }
}
