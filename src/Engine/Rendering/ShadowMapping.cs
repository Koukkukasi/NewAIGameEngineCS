using System;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Dynamic shadow mapping system with cascaded shadow maps for directional light.
/// </summary>
public class ShadowMapping : IDisposable
{
    private readonly GL _gl;
    
    // Shadow map framebuffer and texture
    private uint _shadowMapFbo;
    private uint _shadowMapTexture;
    
    // Shadow map size (higher = better quality, more expensive)
    public int ShadowMapSize { get; set; } = 2048;
    
    // Depth shader for shadow pass
    private uint _depthShader;
    
    // Light-space matrix for shadow projection
    public Matrix4x4 LightSpaceMatrix { get; private set; }
    
    // Light direction (normalized, pointing from light to scene)
    public Vector3 LightDirection { get; set; } = Vector3.Normalize(new Vector3(-1, -2, -1));
    
    // Shadow settings
    public float ShadowBias { get; set; } = 0.005f;
    public float ShadowNear { get; set; } = 1.0f;
    public float ShadowFar { get; set; } = 200.0f;
    public float ShadowOrthoSize { get; set; } = 100.0f;
    
    // PCF (Percentage Closer Filtering) settings
    public bool UsePCF { get; set; } = true;
    public int PCFSamples { get; set; } = 4;
    
    private bool _initialized;
    
    public ShadowMapping(GL gl)
    {
        _gl = gl;
    }
    
    /// <summary>
    /// Initialize shadow mapping resources.
    /// </summary>
    public unsafe void Initialize()
    {
        // Create shadow map framebuffer
        _shadowMapFbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowMapFbo);
        
        // Create depth texture
        _shadowMapTexture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _shadowMapTexture);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.DepthComponent, 
            (uint)ShadowMapSize, (uint)ShadowMapSize, 0, 
            PixelFormat.DepthComponent, PixelType.Float, null);
        
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToBorder);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToBorder);
        
        // Set border color to white (no shadow beyond shadow map)
        float[] borderColor = { 1.0f, 1.0f, 1.0f, 1.0f };
        fixed (float* bc = borderColor)
        {
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureBorderColor, bc);
        }
        
        // Attach depth texture to framebuffer
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, 
            TextureTarget.Texture2D, _shadowMapTexture, 0);
        
        // No color buffer needed
        _gl.DrawBuffer(DrawBufferMode.None);
        _gl.ReadBuffer(ReadBufferMode.None);
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        
        // Create depth shader
        CreateDepthShader();
        
        _initialized = true;
        Console.WriteLine($"[ShadowMapping] Initialized {ShadowMapSize}x{ShadowMapSize} shadow map");
    }
    
    private void CreateDepthShader()
    {
        string vertSource = @"
            #version 330 core
            layout (location = 0) in vec3 aPos;
            uniform mat4 lightSpaceMatrix;
            uniform mat4 model;
            void main() {
                gl_Position = lightSpaceMatrix * model * vec4(aPos, 1.0);
            }";
        
        string fragSource = @"
            #version 330 core
            void main() {
                // Depth is written automatically
            }";
        
        uint vert = _gl.CreateShader(ShaderType.VertexShader);
        _gl.ShaderSource(vert, vertSource);
        _gl.CompileShader(vert);
        
        uint frag = _gl.CreateShader(ShaderType.FragmentShader);
        _gl.ShaderSource(frag, fragSource);
        _gl.CompileShader(frag);
        
        _depthShader = _gl.CreateProgram();
        _gl.AttachShader(_depthShader, vert);
        _gl.AttachShader(_depthShader, frag);
        _gl.LinkProgram(_depthShader);
        
        _gl.DeleteShader(vert);
        _gl.DeleteShader(frag);
    }
    
    /// <summary>
    /// Get the GLSL code for shadow sampling in your main shader.
    /// </summary>
    public static string GetShadowSamplingGLSL() => @"
        // Shadow mapping uniforms (add to your fragment shader)
        uniform sampler2D shadowMap;
        uniform mat4 lightSpaceMatrix;
        uniform float shadowBias;
        uniform bool usePCF;
        uniform int pcfSamples;
        
        float ShadowCalculation(vec4 fragPosLightSpace) {
            // Perspective divide
            vec3 projCoords = fragPosLightSpace.xyz / fragPosLightSpace.w;
            projCoords = projCoords * 0.5 + 0.5;
            
            // Check bounds
            if (projCoords.z > 1.0)
                return 0.0;
            
            float currentDepth = projCoords.z;
            
            if (usePCF) {
                // PCF soft shadows
                float shadow = 0.0;
                vec2 texelSize = 1.0 / textureSize(shadowMap, 0);
                for (int x = -pcfSamples; x <= pcfSamples; ++x) {
                    for (int y = -pcfSamples; y <= pcfSamples; ++y) {
                        float pcfDepth = texture(shadowMap, projCoords.xy + vec2(x, y) * texelSize).r;
                        shadow += currentDepth - shadowBias > pcfDepth ? 1.0 : 0.0;
                    }
                }
                int total = (2 * pcfSamples + 1) * (2 * pcfSamples + 1);
                return shadow / float(total);
            } else {
                // Hard shadows
                float closestDepth = texture(shadowMap, projCoords.xy).r;
                return currentDepth - shadowBias > closestDepth ? 1.0 : 0.0;
            }
        }
    ";
    
    /// <summary>
    /// Update light-space matrix based on camera position and light direction.
    /// </summary>
    public void UpdateLightSpaceMatrix(Vector3 cameraTarget)
    {
        // Orthographic projection for directional light shadows
        var lightProjection = Matrix4x4.CreateOrthographic(
            ShadowOrthoSize * 2, ShadowOrthoSize * 2, 
            ShadowNear, ShadowFar);
        
        // Light view - looking at camera target from light's perspective
        var lightPosition = cameraTarget - LightDirection * (ShadowFar * 0.5f);
        var lightView = Matrix4x4.CreateLookAt(lightPosition, cameraTarget, Vector3.UnitY);
        
        LightSpaceMatrix = lightView * lightProjection;
    }
    
    /// <summary>
    /// Begin shadow pass - bind shadow FBO and shader.
    /// </summary>
    public void BeginShadowPass()
    {
        if (!_initialized) return;
        
        _gl.Viewport(0, 0, (uint)ShadowMapSize, (uint)ShadowMapSize);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowMapFbo);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        
        _gl.UseProgram(_depthShader);
        
        // Set light space matrix
        unsafe
        {
            var matrix = LightSpaceMatrix;
            _gl.UniformMatrix4(_gl.GetUniformLocation(_depthShader, "lightSpaceMatrix"), 1, false, (float*)&matrix);
        }
        
        // Cull front faces to reduce peter-panning
        _gl.CullFace(TriangleFace.Front);
    }
    
    /// <summary>
    /// Set model matrix for current object during shadow pass.
    /// </summary>
    public unsafe void SetModelMatrix(Matrix4x4 model)
    {
        if (!_initialized) return;
        _gl.UniformMatrix4(_gl.GetUniformLocation(_depthShader, "model"), 1, false, (float*)&model);
    }
    
    /// <summary>
    /// End shadow pass - unbind FBO.
    /// </summary>
    public void EndShadowPass()
    {
        if (!_initialized) return;
        
        _gl.CullFace(TriangleFace.Back);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }
    
    /// <summary>
    /// Bind shadow map texture for sampling in main render pass.
    /// </summary>
    public void BindShadowMap(uint textureUnit = 5)
    {
        if (!_initialized) return;
        
        _gl.ActiveTexture((TextureUnit)((int)TextureUnit.Texture0 + textureUnit));
        _gl.BindTexture(TextureTarget.Texture2D, _shadowMapTexture);
    }
    
    /// <summary>
    /// Get shadow map texture ID for custom rendering.
    /// </summary>
    public uint GetShadowMapTexture() => _shadowMapTexture;
    
    public void Dispose()
    {
        if (!_initialized) return;
        
        _gl.DeleteFramebuffer(_shadowMapFbo);
        _gl.DeleteTexture(_shadowMapTexture);
        _gl.DeleteProgram(_depthShader);
        
        _initialized = false;
    }
}
