#version 330 core
layout (location = 0) in vec3 aPos;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aTexCoord;

uniform vec3 uPosition;
uniform vec4 uRotation;
uniform vec3 uScale;
uniform mat4 uView;
uniform mat4 uProj;

out vec3 vFragPos;
out vec3 vNormal;
out vec2 vTexCoord;

vec3 rotate_vector(vec3 v, vec4 q) {
    return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v);
}

void main() {
    // 1. Scale
    vec3 scaledPos = aPos * uScale;
    
    // 2. Rotate
    vec3 rotatedPos = rotate_vector(scaledPos, uRotation);
    
    // 3. Translate
    vec3 worldPos = rotatedPos + uPosition;

    vFragPos = worldPos;
    vNormal = rotate_vector(aNormal, uRotation); 
    vTexCoord = aTexCoord;

    // THE RESTORATION: Full Matrix Math
    gl_Position = uProj * uView * vec4(worldPos, 1.0);
}