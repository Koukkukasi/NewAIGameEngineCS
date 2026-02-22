#version 330 core
in vec3 vFragPos;
in vec3 vNormal;
in vec2 vTexCoord;

uniform vec4 uColor;
uniform vec3 uViewPos;
uniform float uTime;

out vec4 FragColor;

uniform int uUseLighting;

void main()
{
    vec3 viewDir = normalize(uViewPos - vFragPos);
    vec3 norm = normalize(vNormal);
    vec3 result;

    // --- 3-POINT LIGHTING (Two-Sided) ---
    vec3 keyDir = normalize(vec3(0.5, 0.8, 0.3));
    vec3 keyColor = vec3(1.0, 0.95, 0.9);
    float keyDiff = abs(dot(norm, keyDir)); // Two-sided lighting
    vec3 keyLight = keyDiff * keyColor;

    vec3 fillDir = normalize(vec3(-0.5, 0.2, -0.3));
    vec3 fillColor = vec3(0.3, 0.3, 0.5);
    float fillDiff = abs(dot(norm, fillDir)); // Two-sided lighting
    vec3 fillLight = fillDiff * fillColor * 0.8;

    float rim = 1.0 - max(dot(viewDir, norm), 0.0);
    rim = pow(rim, 4.0);
    vec3 rimLight = vec3(0.3) * rim;

    float ambientStrength = 0.55;
    vec3 ambient = ambientStrength * vec3(1.0);

    float specularStrength = 0.5;
    vec3 reflectDir = reflect(-keyDir, norm);
    float spec = pow(max(dot(viewDir, reflectDir), 0.0), 32.0);
    vec3 specular = specularStrength * spec * keyColor;

    vec3 lighting = ambient + keyLight + fillLight + rimLight + specular;
    result = lighting * uColor.rgb;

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

    FragColor = vec4(result, uColor.a);
}
