#version 330 core
out vec4 FragColor;

in vec2 TexCoords;
in vec3 Normal; // Need to verify Vertex Shader passes this!
in vec3 FragPos;

uniform vec4 uColor;
uniform vec3 uLightDir; // Direction TO the light
uniform vec3 uViewPos;

void main()
{
    // Simple Directional Light (Sun)
    vec3 lightDir = normalize(vec3(0.5, 1.0, 0.3));
    vec3 norm = normalize(Normal);
    
    // Ambient + Diffuse mix
    float diff = max(dot(norm, lightDir), 0.5); // Minimum 0.5 for visibility in shade
    
    // Final color: Apply lighting to the uniform color
    FragColor = vec4(uColor.rgb * diff, uColor.a);
}
