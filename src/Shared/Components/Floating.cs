namespace Shared.Components;

public struct Floating
{
    public float BaseY;
    public float Amplitude;
    public float Frequency;
    public float RotationSpeed;
    public float TimeOffset;

    public Floating(float baseY, float amplitude = 0.5f, float frequency = 2.0f, float rotationSpeed = 1.5f)
    {
        BaseY = baseY;
        Amplitude = amplitude;
        Frequency = frequency;
        RotationSpeed = rotationSpeed;
        TimeOffset = 0;
    }
}
