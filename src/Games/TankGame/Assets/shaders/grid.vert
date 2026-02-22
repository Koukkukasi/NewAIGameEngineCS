#version 330 core

layout (location = 0) in vec3 aPosition;
// We don't need normals/UVs for the math-based grid

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProj;

// Output to Fragment Shader
out vec3 WorldPos;
out vec3 NearPoint; // (Optional) unused in this simple version but good practice
out vec3 FarPoint;  // (Optional) unused

void main()
{
    // 1. Calculate the position in the world
    vec4 worldPos = uModel * vec4(aPosition, 1.0);
    WorldPos = worldPos.xyz;

    // 2. Project to screen
    gl_Position = uProj * uView * worldPos;
}