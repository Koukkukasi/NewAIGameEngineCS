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

    // --- HEURISTICS (Declare early for use in logic) ---
    bool isOcean = (uColor.r < 0.15 && uColor.g > 0.15 && uColor.g < 0.35 && uColor.b > 0.30 && uColor.b < 0.55);
    bool isWall = (uColor.r > 0.8 && uColor.b > 0.5 && uColor.g < 0.4);
    bool isBorder = (uColor.b > 0.8 && uColor.g > 0.8 && uColor.r < 0.4);
    bool isSideGoal = (uColor.g > 0.9 && uColor.b > 0.3 && uColor.r < 0.1);
    bool isLockedExit = (uColor.r > 0.35 && uColor.r < 0.45 && uColor.g > 0.35 && uColor.g < 0.45);
    bool isExit = (uColor.r > 0.9 && uColor.g > 0.8 && uColor.b < 0.2);
    bool isShipComp = !isOcean && !isWall && !isBorder && !isSideGoal && !isExit && !isLockedExit;
    float deckFactor = max(dot(norm, vec3(0.0, 1.0, 0.0)), 0.0);

    // --- 3-POINT LIGHTING (V27: Maritime Detail Grade) ---
    // Key light angled laterally to cast shadows on deck structures
    vec3 keyDir = normalize(vec3(0.7, 0.6, 0.4));
    vec3 keyColor = vec3(1.15, 1.08, 0.95);  // Warm sunlight
    // Half-lambert wrap for softer shadow gradient on ships
    float keyRaw = dot(norm, keyDir);
    float keyDiff = isShipComp ? (keyRaw * 0.5 + 0.5) : max(keyRaw, 0.0);
    vec3 keyLight = keyDiff * keyColor * 1.6;

    // Fill light from opposite side (cooler, dimmer)
    vec3 fillDir = normalize(vec3(-0.5, 0.4, -0.6));
    vec3 fillColor = vec3(0.5, 0.55, 0.7);  // Cool blue fill
    float fillDiff = max(dot(norm, fillDir), 0.0);
    vec3 fillLight = fillDiff * fillColor * 0.5;

    // Stronger rim for silhouette definition
    float rim = 1.0 - max(dot(viewDir, norm), 0.0);
    rim = pow(rim, 2.5);
    vec3 rimLight = vec3(0.9, 0.9, 1.0) * rim * 0.7;

    // Bright enough to see detail, low enough for shadow contrast
    float ambientStrength = 0.55;
    vec3 ambient = ambientStrength * vec3(0.7, 0.72, 0.78);

    // PBR-driven Blinn-Phong specular
    float shininess = mix(256.0, 16.0, uRoughness);
    float specularStrength = mix(0.15, 1.5, uMetallic);
    vec3 halfDir = normalize(keyDir + viewDir);
    float spec = pow(max(dot(norm, halfDir), 0.0), shininess);
    vec3 specular = specularStrength * spec * keyColor * 1.2;
    
    // Shadow attenuation
    float shadow = 0.0;
    if (uUseShadows != 0) {
        shadow = ShadowCalculation(vFragPos);
    }

    vec3 lighting = ambient + (1.0 - shadow) * (keyLight + fillLight + specular) + rimLight;
    
    // MATERIAL COLOR
    vec3 baseColor;
    float baseAlpha = uColor.a;
    bool isTextured = (uUseTexture != 0);
    
    if (isTextured) {
        vec4 texColor = texture(uTexture, vTexCoord);
        // Use vertex color * texture, tint by uColor
        baseColor = texColor.rgb * vVertexColor.rgb * uColor.rgb;
        baseAlpha = texColor.a;
    } else {
        // Use vertex color (material base color from GLB) multiplied by uColor
        baseColor = vVertexColor.rgb * uColor.rgb;
    }
    
    // GLB models have baked textures -- no procedural overlay needed

    // Material colors from GLB provide the contrast -- no shader overrides needed

    if (uUseLighting != 0) {
        result = baseColor * lighting;
        
        // Ship detail: subtle saturation + brightness boost (NOT pink)
        if (isShipComp) {
            float luma = dot(result, vec3(0.299, 0.587, 0.114));
            result = mix(vec3(luma), result, 1.15);
            result *= 1.1;
        }
    } else {
        result = baseColor;
    }

    // OCEAN WATER EFFECT
    if (isOcean)
    {
        float wave1 = sin(vFragPos.x * 0.008 + uTime * 0.8) * sin(vFragPos.z * 0.006 + uTime * 0.5);
        float wave2 = sin(vFragPos.x * 0.015 - uTime * 0.3) * sin(vFragPos.z * 0.012 + uTime * 0.7);
        float waves = (wave1 + wave2) * 0.5;
        result += vec3(0.01, 0.03, 0.06) * waves;
        float fresnel = 1.0 - max(dot(viewDir, norm), 0.0);
        fresnel = pow(fresnel, 2.0);
        result += vec3(0.05, 0.08, 0.15) * fresnel;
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

    if (isWall || isBorder)
    {
        if (uUseLighting != 0) result *= 0.35;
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

    if (isSideGoal)
    {
        float pulse = (sin(uTime * 6.0) * 0.4) + 1.0;
        result += vec3(0.1, 1.0, 0.5) * pulse;
    }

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
    
    result += uEmissive;
    float fogDist = length(uViewPos - vFragPos);
    float fogFactor = 1.0 - clamp(exp(-fogDist * 0.000006), 0.0, 1.0);
    vec3 fogColor = vec3(0.55, 0.55, 0.58);  // Neutral grey fog
    result = mix(result, fogColor, fogFactor * 0.7);

    FragColor = vec4(result, baseAlpha);
}
