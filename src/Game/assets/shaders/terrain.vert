#version 330 core
layout (location = 0) in vec3 aPos;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aTexCoord;
layout (location = 3) in vec4 aColor;       // Splatmap weights: R=grass, G=dirt, B=rock, A=sand
layout (location = 4) in vec3 aTangent;

uniform vec3 uPosition;
uniform vec4 uRotation;
uniform vec3 uScale;
uniform mat4 uView;
uniform mat4 uProj;

out vec3 vFragPos;
out vec3 vNormal;
out vec2 vTexCoord;
out vec4 vSplatWeights;  // Terrain layer weights
out vec2 vDetailUV;      // Tiled UV for detail textures

vec3 rotate_vector(vec3 v, vec4 q) {
    return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v);
}

void main() {
    vec3 scaledPos = aPos * uScale;
    vec3 rotatedPos = rotate_vector(scaledPos, uRotation);
    vec3 worldPos = rotatedPos + uPosition;

    vFragPos = worldPos;
    vNormal = normalize(rotate_vector(aNormal, uRotation));
    vTexCoord = aTexCoord;
    vSplatWeights = aColor;
    
    // Detail UV: tile textures at higher frequency for close-up detail
    vDetailUV = worldPos.xz * 0.05;  // ~20m per texture tile
    
    gl_Position = uProj * uView * vec4(worldPos, 1.0);
}
