#version 330 core
in vec3 vFragPos;
in vec3 vNormal;
in vec2 vTexCoord;
in vec4 vVertexColor;
in mat3 vTBN;      // Tangent-Bitangent-Normal matrix

uniform vec4 uColor;
uniform vec3 uViewPos;
uniform float uTime;
uniform sampler2D uTexture;
uniform int uUseTexture;

// PBR material properties
uniform float uRoughness;  // 0.0 = mirror, 1.0 = diffuse
uniform float uMetallic;   // 0.0 = dielectric, 1.0 = metal
uniform vec3 uEmissive;    // Self-illumination

// Normal mapping
uniform sampler2D uNormalMap;
uniform int uUseNormalMap;  // 0 = off, 1 = on

// Shadow mapping
uniform sampler2D uShadowMap;
uniform mat4 uLightSpaceMatrix;
uniform float uShadowBias;
uniform int uUseShadows;       // 0 = off, 1 = on
uniform int uPCFSamples;       // PCF kernel half-size (e.g. 2 = 5x5)

out vec4 FragColor;

uniform int uUseLighting;

float ShadowCalculation(vec3 fragPos) {
    vec4 fragPosLightSpace = uLightSpaceMatrix * vec4(fragPos, 1.0);
    vec3 projCoords = fragPosLightSpace.xyz / fragPosLightSpace.w;
    projCoords = projCoords * 0.5 + 0.5;
    if (projCoords.z > 1.0) return 0.0;
    float currentDepth = projCoords.z;
    
    // PCF soft shadows
    float shadow = 0.0;
    vec2 texelSize = 1.0 / textureSize(uShadowMap, 0);
    int samples = max(uPCFSamples, 1);
    for (int x = -samples; x <= samples; ++x) {
        for (int y = -samples; y <= samples; ++y) {
            float pcfDepth = texture(uShadowMap, projCoords.xy + vec2(x, y) * texelSize).r;
            shadow += currentDepth - uShadowBias > pcfDepth ? 1.0 : 0.0;
        }
    }
    int total = (2 * samples + 1) * (2 * samples + 1);
    return shadow / float(total);
}

void main()
{
    vec3 viewDir = normalize(uViewPos - vFragPos);
    vec3 norm = normalize(vNormal);
    
    // Normal mapping -- perturb normal using tangent-space normal map
    if (uUseNormalMap != 0) {
        vec3 mapNormal = texture(uNormalMap, vTexCoord).rgb;
        mapNormal = mapNormal * 2.0 - 1.0;  // Unpack [0,1] -> [-1,1]
        norm = normalize(vTBN * mapNormal);  // Transform to world space
    }
    vec3 result;

    // --- 3-POINT LIGHTING ---
    vec3 keyDir = normalize(vec3(0.5, 0.8, 0.3));
    vec3 keyColor = vec3(1.0, 0.95, 0.9);
    float keyDiff = max(dot(norm, keyDir), 0.0);
    vec3 keyLight = keyDiff * keyColor * 1.8;

    vec3 fillDir = normalize(vec3(-0.5, 0.2, -0.3));
    vec3 fillColor = vec3(0.3, 0.35, 0.5);
    float fillDiff = max(dot(norm, fillDir), 0.0);
    vec3 fillLight = fillDiff * fillColor * 0.9;

    float rim = 1.0 - max(dot(viewDir, norm), 0.0);
    rim = pow(rim, 3.0);
    vec3 rimLight = vec3(0.25, 0.28, 0.35) * rim;

    float ambientStrength = 0.80;
    vec3 ambient = ambientStrength * vec3(0.80, 0.85, 0.95);

    // PBR-driven Blinn-Phong specular
    // Roughness controls shininess: 0 = sharp mirror (256), 1 = totally diffuse (4)
    float shininess = mix(256.0, 4.0, uRoughness);
    // Metallic controls specular intensity: 0 = subtle (0.3), 1 = full (1.0)
    float specularStrength = mix(0.3, 1.0, uMetallic);
    vec3 halfDir = normalize(keyDir + viewDir);
    float spec = pow(max(dot(norm, halfDir), 0.0), shininess);
    vec3 specular = specularStrength * spec * keyColor;
    
    // Shadow attenuation -- darken diffuse+specular, keep ambient
    float shadow = 0.0;
    if (uUseShadows != 0) {
        shadow = ShadowCalculation(vFragPos);
    }

    vec3 lighting = ambient + (1.0 - shadow) * (keyLight + fillLight + specular) + rimLight;
    
    // MATERIAL COLOR: determine base color from texture, vertex color, or uniform
    vec3 baseColor;
    float baseAlpha = uColor.a;
    bool isTextured = (uUseTexture != 0);
    float hasTint = 1.0 - step(0.95, uColor.r) * step(0.95, uColor.g) * step(0.95, uColor.b);
    
    if (isTextured) {
        // Sample texture using UV coordinates
        vec4 texColor = texture(uTexture, vTexCoord);
        baseColor = texColor.rgb;
        baseAlpha = texColor.a;
        
        // Apply uColor tint to textured models (faction coloring for tanks etc.)
        if (hasTint > 0.5) {
            // Faction tint: LERP blend so faction color overrides dark baked textures
            baseColor = mix(baseColor, uColor.rgb, 0.20); // Subtle tint — preserves model details
        } else {
            // No faction tint: apply vertex colors normally for non-tank objects
            float useVertColor = 1.0 - step(0.95, vVertexColor.r) * step(0.95, vVertexColor.g) * step(0.95, vVertexColor.b);
            if (useVertColor > 0.5) {
                baseColor *= vVertexColor.rgb;
            }
        }
    } else {
        // No texture: use uColor (faction tint) when present, vertex color as fallback
        float useVertColor = 1.0 - step(0.95, vVertexColor.r) * step(0.95, vVertexColor.g) * step(0.95, vVertexColor.b);
        if (hasTint > 0.5) {
            // Faction tint present - use it directly for uniform tank coloring
            baseColor = uColor.rgb;
        } else if (useVertColor > 0.5) {
            baseColor = vVertexColor.rgb;
        } else {
            baseColor = uColor.rgb;
        }
    }
    
    // Apply ship-specific styling ONLY to non-textured grey/bluish objects
    bool isShip = !isTextured && (uColor.r > 0.4 && uColor.r < 0.8 && uColor.g > 0.4 && uColor.g < 0.7 && uColor.b > 0.4 && uColor.b < 0.8);
    
    if (isShip)
    {
        // 1. Height-based shading: subtle darker below waterline, lighter above
        float heightFactor = clamp(vFragPos.y * 0.05 + 0.5, 0.0, 1.0);
        baseColor *= mix(0.90, 1.15, heightFactor); 
        
        // 2. Normal-based variation: upward-facing surfaces (deck) are lighter
        float deckFactor = max(dot(norm, vec3(0.0, 1.0, 0.0)), 0.0);
        baseColor = mix(baseColor * 0.95, baseColor * 1.1, deckFactor);
        
        // 3. Procedural Metallic Noise (Simulate steel texture)
        float noise = fract(sin(dot(vFragPos.xz * 0.5, vec2(12.9898, 78.233))) * 43758.5453);
        float noise2 = fract(sin(dot(vFragPos.xz * 2.0, vec2(34.123, 12.003))) * 23421.631);
        baseColor += (noise * 0.03 + noise2 * 0.02) * vec3(1.0);

        // 4. Edge Highlighting (Makes low-poly look "Tech/CAD" instead of "Blocky")
        vec3 dNormal = fwidth(vNormal);
        float edge = length(dNormal);
        if (edge > 0.1) 
        {
            baseColor += vec3(0.15, 0.2, 0.25) * smoothstep(0.1, 0.5, edge);
        }
    }

    if (uUseLighting != 0) {
        if (hasTint > 0.5) {
            // Faction-tinted models (tanks) - all sub-meshes use same soft lighting
            float diffuse = max(dot(norm, keyDir), 0.0) * 0.6 + 0.4;
            float fillContrib = max(dot(norm, fillDir), 0.0) * 0.2;
            float rimContrib = rim * 0.1;
            float specContrib = spec * 0.15;
            result = baseColor * (diffuse + fillContrib + rimContrib) + vec3(specContrib);
        } else if (isTextured) {
            // Non-tank textured models - brighter lighting
            float diffuse = max(dot(norm, keyDir), 0.0) * 0.8 + 0.5;
            float fillContrib = max(dot(norm, fillDir), 0.0) * 0.25;
            float rimContrib = rim * 0.15;
            float specContrib = spec * 0.25;
            result = baseColor * (diffuse + fillContrib + rimContrib) + vec3(specContrib);
        } else {
            // Original bright lighting for untextured/procedural objects
            result = lighting * baseColor;
        }
    } else {
        result = baseColor; // True flat color - no lighting artifacts
    }

    // OCEAN WATER EFFECT - animated shimmer for dark blue surfaces
    bool isOcean = (uColor.r < 0.15 && uColor.g > 0.15 && uColor.g < 0.35 && uColor.b > 0.30 && uColor.b < 0.55);
    if (isOcean)
    {
        // Wave pattern - two overlapping sine waves
        float wave1 = sin(vFragPos.x * 0.008 + uTime * 0.8) * sin(vFragPos.z * 0.006 + uTime * 0.5);
        float wave2 = sin(vFragPos.x * 0.015 - uTime * 0.3) * sin(vFragPos.z * 0.012 + uTime * 0.7);
        float waves = (wave1 + wave2) * 0.5;

        // Subtle color variation from waves
        result += vec3(0.01, 0.03, 0.06) * waves;

        // Sun glint - specular highlight on water
        float fresnel = 1.0 - max(dot(viewDir, norm), 0.0);
        fresnel = pow(fresnel, 2.0);
        result += vec3(0.05, 0.08, 0.15) * fresnel;

        // Specular sun reflection on wave peaks
        vec3 sunDir = normalize(vec3(0.5, 0.8, 0.3));
        vec3 halfV = normalize(sunDir + viewDir);
        float sunSpec = pow(max(dot(norm, halfV), 0.0), 128.0);
        result += vec3(1.0, 0.95, 0.8) * sunSpec * 0.4 * (1.0 + waves);
    }

    // Mood identification
    bool isAggro = (uColor.r > 0.8 && uColor.g < 0.4);
    bool isPanic = (uColor.b > 0.8 && uColor.r < 0.4);

    // Collectible Glow
    bool isHealth = (uColor.r < 0.2 && uColor.g > 0.8 && uColor.b > 0.8);
    bool isAmmo = (uColor.r > 0.8 && uColor.g > 0.8 && uColor.b < 0.2);

    if (isHealth || isAmmo)
    {
        float p = (sin(uTime * 5.0) * 0.25) + 0.75;
        result *= p * 1.5;
    }

    if (isAggro)
    {
        float rimA = 1.0 - max(dot(viewDir, norm), 0.0);
        rimA = pow(rimA, 3.0);
        float pulse = (sin(uTime * 10.0) * 0.5) + 0.5;
        result += vec3(1.0, 0.2, 0.2) * rimA * pulse * 2.0;
    }

    if (isPanic)
    {
        float scanline = sin(vFragPos.y * 30.0 - uTime * 8.0);
        float noise = fract(sin(dot(vFragPos.xy, vec2(12.9898, 78.233))) * 43758.5453);
        result += vec3(0.0, 0.4, 1.0) * noise * 0.3;
        result *= 1.5;
        if (scanline < 0.0) result *= 0.7;
    }

    bool isWall = (uColor.r > 0.8 && uColor.b > 0.5 && uColor.g < 0.4);
    bool isBorder = (uColor.b > 0.8 && uColor.g > 0.8 && uColor.r < 0.4);

    if (isWall || isBorder)
    {
        if (uUseLighting != 0) result *= 0.15;
        else result *= 0.6;

        float wallGridSize = 3.0;
        vec3 wallCoord = vFragPos * (1.0 / wallGridSize);
        vec3 gridLines = abs(fract(wallCoord - 0.5) - 0.5);
        float lineWeight = 0.08;
        bool onGrid = (gridLines.x < lineWeight || gridLines.y < lineWeight || gridLines.z < lineWeight);

        if (onGrid)
        {
            float pulse = (sin(uTime * 3.0) * 0.2) + 1.1;
            vec3 gridColor = isWall ? vec3(1.0, 0.4, 1.0) : vec3(0.4, 1.0, 1.0);
            result += gridColor * 1.5 * pulse;
        }
    }

    bool isSideGoal = (uColor.g > 0.9 && uColor.b > 0.3 && uColor.r < 0.1);
    if (isSideGoal)
    {
        float pulse = (sin(uTime * 6.0) * 0.4) + 1.0;
        result += vec3(0.1, 1.0, 0.5) * pulse;
    }

    bool isExit = (uColor.r > 0.9 && uColor.g > 0.8 && uColor.b < 0.2);
    bool isLockedExit = (uColor.r > 0.35 && uColor.r < 0.45 && uColor.g > 0.35 && uColor.g < 0.45);

    if (isExit)
    {
        float pulse = (sin(uTime * 5.0) * 0.4) + 1.2;
        float rimE = 1.0 - max(dot(viewDir, norm), 0.0);
        rimE = pow(rimE, 2.0);
        result += vec3(1.0, 0.9, 0.1) * pulse * (1.0 + rimE * 3.0);
    }

    if (isLockedExit)
    {
        float pulse = (sin(uTime * 2.0) * 0.2) + 0.4;
        result += vec3(0.8, 0.1, 0.1) * pulse;
    }
    // PBR EMISSIVE -- self-illumination added before fog
    result += uEmissive;

    // DISTANCE FOG (Exponential, Navy Atmosphere)
    float fogDist = length(uViewPos - vFragPos);
    float fogFactor = 1.0 - clamp(exp(-fogDist * 0.000006), 0.0, 1.0);
    vec3 fogColor = vec3(0.45, 0.55, 0.70); // Bright hazy horizon
    result = mix(result, fogColor, fogFactor * 0.7); // Cap at 70% fog max

    FragColor = vec4(result, baseAlpha);
}
