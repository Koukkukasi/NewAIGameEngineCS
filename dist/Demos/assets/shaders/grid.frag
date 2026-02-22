#version 330 core

out vec4 FragColor;

in vec3 WorldPos;

uniform vec3 uCameraPos; // Required for the distance fading

void main()
{
    // --- SETTINGS ---
    float gridSize = 1.0;       // Grid square size
    float lineWidth = 0.05;     // Line thickness
    vec3 gridColor = vec3(0.5); // Grey lines
    vec3 axisXColor = vec3(0.8, 0.1, 0.1); // Red X Axis
    vec3 axisZColor = vec3(0.1, 0.1, 0.8); // Blue Z Axis

    // --- LOGIC ---
    
    // 1. Coordinates and derivatives for Anti-Aliasing
    // This makes lines look smooth, not pixelated
    vec2 coord = WorldPos.xz / gridSize;
    vec2 derivative = fwidth(coord);
    
    // 2. Calculate grid lines
    vec2 grid = abs(fract(coord - 0.5) - 0.5) / derivative;
    float line = min(grid.x, grid.y);
    
    // 3. Base Alpha (visibility)
    float minimumz = min(derivative.y, 1.0);
    float minimumx = min(derivative.x, 1.0);
    vec4 color = vec4(gridColor, 1.0 - min(line, 1.0));

    // 4. Color the main axes (X and Z)
    if(abs(WorldPos.x) < lineWidth * 2.0) color.rgb = axisZColor;
    if(abs(WorldPos.z) < lineWidth * 2.0) color.rgb = axisXColor;

    // 5. DISTANCE FADING (The "Realistic" Illusion)
    // Fades the grid out between 10 meters and 100 meters away from camera
    float dist = distance(uCameraPos, WorldPos);
    float alphaFade = 1.0 - smoothstep(10.0, 100.0, dist);
    
    color.a *= alphaFade;

    // 6. Output
    // Discard fully transparent pixels to save performance
    if(color.a <= 0.0) discard;
    
    FragColor = color;
}