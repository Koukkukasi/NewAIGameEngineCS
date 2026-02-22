#version 330 core

in vec3 vFragPos;
in vec3 vNormal;
in vec2 vTexCoord;
in vec4 vSplatWeights;  // R=grass, G=dirt, B=rock, A=sand
in vec2 vDetailUV;

uniform vec3 uViewPos;
uniform float uTime;

// Terrain layer colors (procedural — no textures needed)
// These provide rich, natural-looking terrain without external assets.

out vec4 FragColor;

// --- Procedural noise for terrain detail ---

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f); // Smoothstep
    
    float a = hash(i);
    float b = hash(i + vec2(1.0, 0.0));
    float c = hash(i + vec2(0.0, 1.0));
    float d = hash(i + vec2(1.0, 1.0));
    
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
    float value = 0.0;
    float amplitude = 0.5;
    for (int i = 0; i < 4; i++) {
        value += amplitude * noise(p);
        p *= 2.0;
        amplitude *= 0.5;
    }
    return value;
}

// --- Terrain layer colors ---

vec3 getGrassColor(vec2 uv) {
    float n = fbm(uv * 8.0);
    vec3 grassDark = vec3(0.18, 0.35, 0.08);
    vec3 grassLight = vec3(0.30, 0.50, 0.12);
    vec3 grassYellow = vec3(0.45, 0.45, 0.15);
    
    vec3 base = mix(grassDark, grassLight, n);
    // Dry patches
    float dry = smoothstep(0.55, 0.65, fbm(uv * 3.0 + 42.0));
    return mix(base, grassYellow, dry * 0.4);
}

vec3 getDirtColor(vec2 uv) {
    float n = fbm(uv * 6.0 + 100.0);
    vec3 dirtDark = vec3(0.30, 0.22, 0.12);
    vec3 dirtLight = vec3(0.50, 0.40, 0.25);
    return mix(dirtDark, dirtLight, n);
}

vec3 getRockColor(vec2 uv) {
    float n = fbm(uv * 12.0 + 200.0);
    vec3 rockDark = vec3(0.28, 0.27, 0.25);
    vec3 rockLight = vec3(0.50, 0.48, 0.45);
    vec3 rockMoss = vec3(0.25, 0.35, 0.20);
    
    vec3 base = mix(rockDark, rockLight, n);
    // Moss in crevices
    float moss = smoothstep(0.4, 0.6, fbm(uv * 4.0 + 300.0));
    return mix(base, rockMoss, moss * 0.3);
}

vec3 getSandColor(vec2 uv) {
    float n = fbm(uv * 5.0 + 400.0);
    vec3 sandWet = vec3(0.60, 0.50, 0.30);
    vec3 sandDry = vec3(0.80, 0.72, 0.50);
    return mix(sandWet, sandDry, n);
}

void main() {
    vec3 norm = normalize(vNormal);
    vec3 viewDir = normalize(uViewPos - vFragPos);
    
    // Sample procedural terrain layers
    vec3 grass = getGrassColor(vDetailUV);
    vec3 dirt = getDirtColor(vDetailUV);
    vec3 rock = getRockColor(vDetailUV);
    vec3 sand = getSandColor(vDetailUV);
    
    // Blend layers using splatmap weights
    vec3 baseColor = grass * vSplatWeights.r
                   + dirt  * vSplatWeights.g
                   + rock  * vSplatWeights.b
                   + sand  * vSplatWeights.a;
    
    // --- 3-POINT LIGHTING ---
    vec3 keyDir = normalize(vec3(0.5, 0.8, 0.3));
    vec3 keyColor = vec3(1.0, 0.95, 0.9);
    float keyDiff = max(dot(norm, keyDir), 0.0);
    vec3 keyLight = keyDiff * keyColor * 1.6;

    vec3 fillDir = normalize(vec3(-0.5, 0.2, -0.3));
    vec3 fillColor = vec3(0.3, 0.35, 0.5);
    float fillDiff = max(dot(norm, fillDir), 0.0);
    vec3 fillLight = fillDiff * fillColor * 0.7;

    float ambientStrength = 0.45;
    vec3 ambient = ambientStrength * vec3(0.70, 0.75, 0.85);

    // Subtle specular for wet surfaces
    vec3 halfDir = normalize(keyDir + viewDir);
    float spec = pow(max(dot(norm, halfDir), 0.0), 16.0);
    vec3 specular = 0.15 * spec * keyColor;

    vec3 lighting = ambient + keyLight + fillLight + specular;
    vec3 result = baseColor * lighting;

    // Distance fog (atmospheric perspective)
    float dist = length(vFragPos - uViewPos);
    float fog = 1.0 - exp(-dist * 0.0003);
    vec3 fogColor = vec3(0.65, 0.72, 0.82);
    result = mix(result, fogColor, fog);

    FragColor = vec4(result, 1.0);
}
