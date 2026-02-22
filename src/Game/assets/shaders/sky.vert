#version 330 core
layout (location = 0) in vec3 aPos;
layout (location = 1) in vec3 aNormal;
layout (location = 2) in vec2 aTexCoord;
layout (location = 3) in vec4 aColor;

uniform mat4 uView;
uniform mat4 uProj;
uniform vec3 uCameraPos;

out vec3 vWorldDir;  // normalized direction from camera

void main() {
    // Sky dome: position vertex relative to camera so sky always surrounds viewer
    // Scale large enough that it's always behind everything
    vec3 worldPos = aPos * 50000.0 + uCameraPos;
    
    // Pass the direction for fragment shader gradient
    vWorldDir = normalize(aPos);
    
    // Render with full depth — force Z to far plane so sky is always behind everything
    vec4 pos = uProj * uView * vec4(worldPos, 1.0);
    gl_Position = pos.xyww; // z = w => depth = 1.0 (far plane)
}
