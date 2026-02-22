#version 330 core
layout (location = 0) in vec3 aPos;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aTexCoord;

uniform vec3 uPosition;
uniform vec4 uRotation;
uniform vec3 uScale;
uniform mat4 uView;
uniform mat4 uProj;
uniform float uTime;

out vec3 vFragPos;
out vec3 vNormal;
out vec2 vTexCoord;

vec3 rotate_vector(vec3 v, vec4 q) {
    return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v);
}

// Gerstner Wave — realistic ocean displacement
vec3 gerstnerWave(vec3 pos, float amplitude, float wavelength, vec2 direction, float speed) {
    float k = 2.0 * 3.14159 / wavelength;
    float f = k * (dot(direction, pos.xz) - speed * uTime);
    float steepness = 0.4;

    return vec3(
        steepness * amplitude * direction.x * cos(f),
        amplitude * sin(f),
        steepness * amplitude * direction.y * cos(f)
    );
}

void main() {
    // 1. Scale
    vec3 scaledPos = aPos * uScale;

    // 2. Rotate
    vec3 rotatedPos = rotate_vector(scaledPos, uRotation);

    // 3. Translate
    vec3 worldPos = rotatedPos + uPosition;

    // 4. Gerstner wave displacement (multiple octaves)
    vec3 wave1 = gerstnerWave(worldPos, 2.5, 120.0, normalize(vec2(1.0, 0.3)), 15.0);
    vec3 wave2 = gerstnerWave(worldPos, 1.5, 80.0,  normalize(vec2(-0.4, 1.0)), 10.0);
    vec3 wave3 = gerstnerWave(worldPos, 0.8, 40.0,  normalize(vec2(0.7, -0.5)), 20.0);
    vec3 wave4 = gerstnerWave(worldPos, 0.3, 15.0,  normalize(vec2(-0.3, 0.8)), 8.0);

    worldPos += wave1 + wave2 + wave3 + wave4;

    // 5. Compute wave normal via cross product of partial derivatives
    float eps = 0.5;
    vec3 pX = worldPos + vec3(eps, 0, 0);
    vec3 pZ = worldPos + vec3(0, 0, eps);
    pX += gerstnerWave(pX, 2.5, 120.0, normalize(vec2(1.0, 0.3)), 15.0)
        + gerstnerWave(pX, 1.5, 80.0, normalize(vec2(-0.4, 1.0)), 10.0);
    pZ += gerstnerWave(pZ, 2.5, 120.0, normalize(vec2(1.0, 0.3)), 15.0)
        + gerstnerWave(pZ, 1.5, 80.0, normalize(vec2(-0.4, 1.0)), 10.0);

    vec3 tangentX = pX - worldPos;
    vec3 tangentZ = pZ - worldPos;
    vNormal = normalize(cross(tangentZ, tangentX));

    vFragPos = worldPos;
    vTexCoord = aTexCoord;

    gl_Position = uProj * uView * vec4(worldPos, 1.0);
}
