using System.Numerics;

namespace Shared.Components
{
    public struct Particle
    {
        public Vector3 Velocity;
        public Vector4 StartColor;
        public Vector4 EndColor;
        public float MaxLifetime;
        public float Gravity; // 0 for space sparks, 9.8 for falling debris

        public Particle(Vector3 velocity, Vector4 startColor, float lifetime, float gravity = 0f)
        {
            Velocity = velocity;
            StartColor = startColor;
            EndColor = new Vector4(startColor.X, startColor.Y, startColor.Z, 0); // Fade to alpha 0
            MaxLifetime = lifetime;
            Gravity = gravity;
        }
    }
}
