#version 330 core
out vec4 FragColor;
in vec3 WorldPos;
uniform vec3 uCameraPos;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash(i);
    float b = hash(i + vec2(1.0, 0.0));
    float c = hash(i + vec2(0.0, 1.0));
    float d = hash(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void main()
{
    vec2 coord = WorldPos.xz;
    float dist = distance(uCameraPos, WorldPos);

    // Clean steppe grassland
    vec3 baseGrass = vec3(0.32, 0.42, 0.18);

    // Very subtle fine-grain variation only
    float grain = vnoise(coord * 0.3) * 0.03;
    vec3 ground = baseGrass + vec3(grain, grain * 0.5, -grain * 0.3);

    // Subtle grid lines
    float gridSize = 20.0;
    vec2 derivative = fwidth(coord);
    vec2 grid2 = abs(fract(coord / gridSize - 0.5) - 0.5) / (derivative / gridSize);
    float line = 1.0 - min(min(grid2.x, grid2.y), 1.0);
    float gridFade = 1.0 - smoothstep(100.0, 400.0, dist);
    ground = mix(ground, ground * 0.90, line * 0.15 * gridFade);

    // Atmospheric haze at long distance
    vec3 hazeColor = vec3(0.55, 0.62, 0.65);
    float hazeFactor = smoothstep(1500.0, 6000.0, dist);
    vec3 finalColor = mix(ground, hazeColor, hazeFactor * 0.5);

    FragColor = vec4(finalColor, 1.0);
}