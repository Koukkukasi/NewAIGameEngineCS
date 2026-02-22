#version 330 core
layout (location = 0) in vec3 aPos;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aTexCoord;
layout (location = 3) in vec4 aColor;
layout (location = 4) in vec3 aTangent;

// Skinning attributes (if available)
layout (location = 5) in ivec4 aBoneIds;     // 4 bone indices
layout (location = 6) in vec4 aBoneWeights;  // 4 bone weights

// Uniforms
uniform vec3 uPosition;
uniform vec4 uRotation;
uniform vec3 uScale;
uniform mat4 uView;
uniform mat4 uProj;

// Bone matrices (max 128 bones)
const int MAX_BONES = 128;
uniform mat4 uBones[MAX_BONES];
uniform int uUseSkinning;  // 0 = no skinning, 1 = skeletal animation

out vec3 vFragPos;
out vec3 vNormal;
out vec2 vTexCoord;
out vec4 vColor;
out mat3 vTBN;

vec3 rotate_vector(vec3 v, vec4 q) {
    return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v);
}

void main() {
    vec3 position = aPos;
    vec3 normal = aNormal;
    
    // Apply GPU skinning if enabled
    if (uUseSkinning != 0) {
        mat4 skinMatrix = uBones[aBoneIds[0]] * aBoneWeights[0]
                        + uBones[aBoneIds[1]] * aBoneWeights[1]
                        + uBones[aBoneIds[2]] * aBoneWeights[2]
                        + uBones[aBoneIds[3]] * aBoneWeights[3];
        
        position = (skinMatrix * vec4(aPos, 1.0)).xyz;
        normal = mat3(skinMatrix) * aNormal;
    }
    
    vec3 scaledPos = position * uScale;
    vec3 rotatedPos = rotate_vector(scaledPos, uRotation);
    vec3 worldPos = rotatedPos + uPosition;

    vFragPos = worldPos;
    vNormal = normalize(rotate_vector(normal, uRotation));
    vTexCoord = aTexCoord;
    vColor = aColor;
    
    // TBN matrix for normal mapping
    vec3 worldNormal = vNormal;
    vec3 T = normalize(rotate_vector(aTangent, uRotation));
    T = normalize(T - dot(T, worldNormal) * worldNormal);
    vec3 B = cross(worldNormal, T);
    vTBN = mat3(T, B, worldNormal);
    
    gl_Position = uProj * uView * vec4(worldPos, 1.0);
}
