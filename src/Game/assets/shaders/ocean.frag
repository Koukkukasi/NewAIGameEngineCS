#version 330 core
in vec3 vFragPos;
in vec3 vNormal;
in vec2 vTexCoord;

uniform vec4 uColor;
uniform vec3 uViewPos;
uniform float uTime;
uniform float uNightFactor;
uniform float uFogDensity;
uniform float uSeaState;

out vec4 FragColor;

void main()
{
    vec3 viewDir = normalize(uViewPos - vFragPos);
    vec3 norm = normalize(vNormal);
    float nf = uNightFactor;
    float dayFactor = 1.0 - nf;

    // OCEAN DEPTH COLOR
    vec3 baseColor = uColor.rgb * (1.0 - nf * 0.7);
    vec3 deepColor = baseColor * 0.7;
    vec3 shallowColor = baseColor * 1.4 + vec3(0.02, 0.06, 0.10) * dayFactor;

    // Single animated depth variation (was 2 sin calls — now 1)
    float depthFactor = clamp((vFragPos.y + 5.0) / 10.0 + 
        sin(vFragPos.x * 0.008 + uTime * 0.8) * 0.3, 0.0, 1.0);
    vec3 waterBase = mix(deepColor, shallowColor, depthFactor);

    // SUN LIGHT (single specular — removed second broad specular)
    vec3 sunDir = normalize(vec3(0.5, 0.8, 0.3));
    vec3 sunColor = vec3(1.0, 0.95, 0.85) * dayFactor;
    float NdotL = dot(norm, sunDir);
    float wrapDiffuse = max((NdotL + 0.3) / 1.3, 0.0);
    vec3 diffuse = wrapDiffuse * sunColor * 0.5;

    // Single specular (removed second broad spec)
    vec3 halfDir = normalize(sunDir + viewDir);
    float spec = pow(max(dot(norm, halfDir), 0.0), 256.0);
    vec3 specular = spec * sunColor * 2.0;

    // FRESNEL (simplified)
    float fresnel = pow(1.0 - max(dot(viewDir, norm), 0.0), 4.0);
    vec3 fresnelColor = baseColor * fresnel * 0.4;

    // SIMPLE FOAM (1 sin instead of 3 + smoothstep)
    float foam = smoothstep(1.5, 3.5, vFragPos.y) * 
        (0.5 + 0.5 * sin(vFragPos.x * 0.15 + uTime * 2.0)) * 0.2 * dayFactor;
    vec3 foamColor = vec3(0.6, 0.7, 0.75) * foam;

    // AMBIENT
    vec3 ambient = mix(vec3(0.02, 0.04, 0.08), vec3(0.005, 0.01, 0.02), nf);

    // COMBINE (removed moon, whitecaps, second specular)
    vec3 result = waterBase + ambient + diffuse * waterBase + specular + fresnelColor + foamColor;

    // DISTANCE FOG
    float fogDist = length(uViewPos - vFragPos);
    float baseFogRate = 0.00005 + uFogDensity * 0.0003;
    float fogFactor = 1.0 - clamp(exp(-fogDist * baseFogRate), 0.0, 1.0);
    vec3 fogColor = mix(
        mix(vec3(0.55, 0.6, 0.65), vec3(0.35, 0.38, 0.42), uFogDensity),
        vec3(0.01, 0.02, 0.04), nf);
    result = mix(result, fogColor, fogFactor);

    FragColor = vec4(result, 0.96);
}
