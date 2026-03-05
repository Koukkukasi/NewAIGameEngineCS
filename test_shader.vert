#version 330 core
layout (location = 0) in vec3 aPos;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aTexCoord;
layout (location = 3) in vec4 aColor;
layout (location = 4) in vec3 aTangent;

uniform vec3 uPosition;
uniform vec4 uRotation;
uniform vec3 uScale;
uniform mat4 uView;
uniform mat4 uProj;

out vec3 vFragPos;
out vec3 vNormal;
out vec2 vTexCoord;
out vec4 vVertexColor;
out mat3 vTBN;   // Tangent-Bitangent-Normal matrix for normal mapping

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
    vec3 worldNormal = normalize(rotate_vector(aNormal, uRotation));
    vNormal = worldNormal;
    vTexCoord = aTexCoord;
    vVertexColor = aColor;
    
    // Build TBN matrix for normal mapping
    vec3 T = normalize(rotate_vector(aTangent, uRotation));
    // Re-orthogonalize T against N (Gram-Schmidt)
    T = normalize(T - dot(T, worldNormal) * worldNormal);
    vec3 B = cross(worldNormal, T);
    vTBN = mat3(T, B, worldNormal);

    // THE RESTORATION: Full Matrix Math
    gl_Position = uProj * uView * vec4(worldPos, 1.0);
}
