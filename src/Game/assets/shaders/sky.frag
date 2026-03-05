#version 330 core
in vec3 vWorldDir;

uniform float uTime;
uniform vec3 uSunDir;
uniform float uNightFactor;
uniform float uFogDensity;

out vec4 FragColor;

void main() {
    vec3 dir = normalize(vWorldDir);
    float y = dir.y;
    float nf = uNightFactor;
    
    // SKY GRADIENT (day/night blend)
    vec3 zenith  = mix(vec3(0.15, 0.35, 0.75), vec3(0.01, 0.02, 0.06), nf);
    vec3 horizon = mix(vec3(0.55, 0.65, 0.78), vec3(0.03, 0.04, 0.10), nf);
    vec3 below   = mix(vec3(0.08, 0.22, 0.42), vec3(0.01, 0.02, 0.04), nf);
    
    vec3 skyColor;
    if (y > 0.0) {
        skyColor = mix(horizon, zenith, clamp(y / 0.7, 0.0, 1.0));
    } else {
        skyColor = mix(horizon, below, clamp(-y * 3.0, 0.0, 1.0));
    }
    
    // SUN (disc + glow — removed aureole)
    float sunFade = (1.0 - nf) * (1.0 - uFogDensity * 0.8);
    float sunDot = max(dot(dir, uSunDir), 0.0);
    float sunDisc = smoothstep(0.9993, 0.9998, sunDot);
    skyColor += sunDisc * vec3(1.0, 0.95, 0.8) * 3.0 * sunFade;
    float sunGlow = pow(sunDot, 256.0);
    skyColor += sunGlow * vec3(1.0, 0.9, 0.6) * 0.8 * sunFade;
    
    // HORIZON GLOW
    float horizonGlow = exp(-abs(y) * 8.0);
    skyColor += horizonGlow * vec3(0.15, 0.12, 0.08) * 0.3 * sunFade * (1.0 - uFogDensity);
    
    // FOG/OVERCAST BLEND
    vec3 fogOvercast = mix(vec3(0.60, 0.63, 0.68), vec3(0.08, 0.09, 0.12), nf);
    skyColor = mix(skyColor, fogOvercast, uFogDensity * 0.7);
    
    FragColor = vec4(skyColor, 1.0);
}
