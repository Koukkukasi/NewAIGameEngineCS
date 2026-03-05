#version 330 core
out vec4 FragColor;
in vec3 WorldPos;
uniform vec3 uCameraPos;
void main()
{
    float gridSize = 250.0;
    float subGridSize = 50.0;
    vec3 majorColor = vec3(0.0, 1.0, 1.0);
    vec3 minorColor = vec3(0.0, 0.4, 0.5);
    vec2 coord = WorldPos.xz;
    vec2 derivative = fwidth(coord);
    vec2 grid2 = abs(fract(coord/gridSize - 0.5) - 0.5) / (derivative/gridSize);
    float majorLine = 1.0 - min(min(grid2.x, grid2.y), 1.0);
    vec2 grid1 = abs(fract(coord/subGridSize - 0.5) - 0.5) / (derivative/subGridSize);
    float minorLine = 1.0 - min(min(grid1.x, grid1.y), 1.0);
    float lineStrength = max(majorLine * 0.7, minorLine * 0.25);
    vec3 lineColor = mix(minorColor, majorColor, majorLine);
    float dist = distance(uCameraPos, WorldPos);
    float gridFade = 1.0 - smoothstep(10000.0, 50000.0, dist);
    float alpha = lineStrength * gridFade;
    if (alpha < 0.01) discard;
    FragColor = vec4(lineColor, alpha);
}