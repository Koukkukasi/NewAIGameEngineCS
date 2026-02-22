#version 330 core
in vec3 vWorldDir;

uniform float uTime;
uniform vec3 uSunDir;   // normalized sun direction

out vec4 FragColor;

void main() {
    vec3 dir = normalize(vWorldDir);
    float y = dir.y; // -1 (nadir) to +1 (zenith)
    
    // === SKY GRADIENT ===
    // Zenith: deep rich blue
    vec3 zenith = vec3(0.15, 0.35, 0.75);
    // Mid-sky: lighter blue  
    vec3 midSky = vec3(0.40, 0.60, 0.90);
    // Horizon: pale warm haze (matches fog color in shader.frag)
    vec3 horizon = vec3(0.55, 0.65, 0.78);
    // Below horizon: darker ocean reflection
    vec3 belowHorizon = vec3(0.08, 0.22, 0.42);
    
    vec3 skyColor;
    if (y > 0.0) {
        // Above horizon: blend from horizon -> mid -> zenith
        float t = y; // 0 at horizon, 1 at zenith
        if (t < 0.3) {
            // Horizon band (0 -> 0.3): horizon -> midSky
            skyColor = mix(horizon, midSky, t / 0.3);
        } else {
            // Upper sky (0.3 -> 1.0): midSky -> zenith
            skyColor = mix(midSky, zenith, (t - 0.3) / 0.7);
        }
    } else {
        // Below horizon: quick fade to ocean color
        float t = clamp(-y * 3.0, 0.0, 1.0);
        skyColor = mix(horizon, belowHorizon, t);
    }
    
    // === SUN DISC ===
    float sunDot = max(dot(dir, uSunDir), 0.0);
    // Sharp sun disc
    float sunDisc = smoothstep(0.9993, 0.9998, sunDot);
    vec3 sunColor = vec3(1.0, 0.95, 0.8);
    skyColor += sunDisc * sunColor * 3.0;
    
    // Sun glow (larger, softer halo)
    float sunGlow = pow(sunDot, 256.0);
    skyColor += sunGlow * vec3(1.0, 0.9, 0.6) * 0.8;
    
    // Wide sun aureole (atmospheric scattering effect)
    float aureole = pow(sunDot, 8.0);
    skyColor += aureole * vec3(0.3, 0.2, 0.1) * 0.15;
    
    // === HORIZON GLOW ===
    // Warm band at horizon (atmospheric scattering)
    float horizonGlow = exp(-abs(y) * 8.0);
    skyColor += horizonGlow * vec3(0.15, 0.12, 0.08) * 0.3;
    
    // === SUBTLE CLOUD WISPS ===
    // Very faint procedural cloud hints in upper sky
    if (y > 0.05) {
        float cloudU = dir.x * 2.0 + uTime * 0.002;
        float cloudV = dir.z * 2.0 - uTime * 0.001;
        float cloud = sin(cloudU * 3.0) * sin(cloudV * 2.5) * 0.5 + 0.5;
        cloud *= sin(cloudU * 7.1 + 1.3) * sin(cloudV * 6.3 + 2.1) * 0.5 + 0.5;
        cloud = smoothstep(0.55, 0.75, cloud);
        // Fade clouds near horizon and zenith
        float cloudMask = smoothstep(0.05, 0.2, y) * smoothstep(0.8, 0.4, y);
        skyColor = mix(skyColor, vec3(0.85, 0.88, 0.95), cloud * cloudMask * 0.15);
    }
    
    FragColor = vec4(skyColor, 1.0);
}
