#version 330 core
in vec3 vFragPos;
in vec3 vNormal;
in vec2 vTexCoord;

uniform vec4 uColor;
uniform vec3 uViewPos;
uniform float uTime;

out vec4 FragColor;

void main()
{
    vec3 viewDir = normalize(uViewPos - vFragPos);
    vec3 norm = normalize(vNormal);

    // OCEAN DEPTH COLOR (uses uColor as base)
    vec3 baseColor = uColor.rgb;
    vec3 deepColor = baseColor * 0.7;
    vec3 shallowColor = baseColor * 1.4 + vec3(0.02, 0.06, 0.10);

    // Animated depth variation - creates wave-like color movement
    float waveX = sin(vFragPos.x * 0.008 + uTime * 0.8) * 0.5 + 0.5;
    float waveZ = sin(vFragPos.z * 0.006 + uTime * 0.6) * 0.5 + 0.5;
    float depthFactor = clamp((vFragPos.y + 5.0) / 10.0 + waveX * 0.3 + waveZ * 0.2, 0.0, 1.0);
    vec3 waterBase = mix(deepColor, shallowColor, depthFactor);

    // DIRECTIONAL LIGHT (Sun)
    vec3 sunDir = normalize(vec3(0.5, 0.8, 0.3));
    vec3 sunColor = vec3(1.0, 0.95, 0.85);

    // Diffuse (subsurface-like wrap lighting)
    float NdotL = dot(norm, sunDir);
    float wrapDiffuse = max((NdotL + 0.3) / 1.3, 0.0);
    vec3 diffuse = wrapDiffuse * sunColor * 0.5;

    // SPECULAR (Sun glint)
    vec3 halfDir = normalize(sunDir + viewDir);
    float spec = pow(max(dot(norm, halfDir), 0.0), 256.0);
    vec3 specular = spec * sunColor * 2.0;

    // Secondary broader specular
    float spec2 = pow(max(dot(norm, halfDir), 0.0), 32.0);
    vec3 specular2 = spec2 * sunColor * 0.25;

    // FRESNEL (ocean-toned, not sky-colored)
    float fresnel = pow(1.0 - max(dot(viewDir, norm), 0.0), 4.0);
    vec3 reflectColor = baseColor * 1.3 + vec3(0.02, 0.04, 0.08);
    vec3 fresnelColor = mix(vec3(0.0), reflectColor, fresnel * 0.3);

    // ANIMATED FOAM / WAVE CRESTS
    float foam = smoothstep(1.5, 3.5, vFragPos.y);
    float ripple1 = sin(vFragPos.x * 0.15 + uTime * 2.0) * sin(vFragPos.z * 0.15 + uTime * 1.5);
    float ripple2 = sin(vFragPos.x * 0.08 - uTime * 1.2) * sin(vFragPos.z * 0.12 + uTime * 0.9);
    foam *= (0.5 + 0.3 * ripple1 + 0.2 * ripple2);
    vec3 foamColor = vec3(0.6, 0.7, 0.75) * foam * 0.3;

    // AMBIENT
    vec3 ambient = vec3(0.02, 0.04, 0.08);

    // COMBINE
    vec3 result = waterBase + ambient + diffuse * waterBase + specular + specular2 + fresnelColor + foamColor;

    // DISTANCE FOG (dark, ocean-toned)
    float fogDist = length(uViewPos - vFragPos);
    float fogFactor = 1.0 - clamp(exp(-fogDist * 0.00005), 0.0, 1.0);
    vec3 fogColor = baseColor * 0.5;
    result = mix(result, fogColor, fogFactor);

    // Mostly opaque ocean
    FragColor = vec4(result, 0.96);
}
