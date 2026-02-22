using System;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Deferred rendering pipeline. Separates geometry pass (G-Buffer fill)
/// from lighting pass, enabling many lights without per-object cost.
/// 
/// G-Buffer layout:
///   RT0: Albedo RGB + Metallic A     (RGBA8)
///   RT1: World Normal RGB + Roughness A  (RGBA16F)
///   RT2: World Position XYZ + AO A   (RGBA16F) 
///   Depth: 24-bit depth buffer
/// </summary>
public class DeferredRenderer : IDisposable
{
    private readonly GL _gl;
    
    // G-Buffer FBO and textures
    private uint _gBufferFbo;
    private uint _gAlbedoTex;      // RT0: albedo + metallic
    private uint _gNormalTex;      // RT1: world normal + roughness
    private uint _gPositionTex;    // RT2: world position + AO
    private uint _gDepthRbo;       // Depth renderbuffer
    
    // Lighting pass
    private uint _lightingShader;
    private uint _screenQuadVao;
    private uint _screenQuadVbo;
    
    private int _width;
    private int _height;
    private bool _initialized;
    
    public DeferredRenderer(GL gl)
    {
        _gl = gl;
    }
    
    /// <summary>
    /// Initialize G-Buffer and lighting pass resources.
    /// </summary>
    public unsafe void Initialize(int width, int height)
    {
        _width = width;
        _height = height;
        
        // Create G-Buffer FBO
        _gBufferFbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _gBufferFbo);
        
        // RT0: Albedo + Metallic (RGBA8)
        _gAlbedoTex = CreateGBufferTexture(InternalFormat.Rgba8, PixelFormat.Rgba, PixelType.UnsignedByte);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, _gAlbedoTex, 0);
        
        // RT1: Normal + Roughness (RGBA16F for precision)
        _gNormalTex = CreateGBufferTexture(InternalFormat.Rgba16f, PixelFormat.Rgba, PixelType.Float);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment1,
            TextureTarget.Texture2D, _gNormalTex, 0);
        
        // RT2: Position + AO (RGBA16F)
        _gPositionTex = CreateGBufferTexture(InternalFormat.Rgba16f, PixelFormat.Rgba, PixelType.Float);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment2,
            TextureTarget.Texture2D, _gPositionTex, 0);
        
        // Set draw buffers
        DrawBufferMode[] attachments = { DrawBufferMode.ColorAttachment0, DrawBufferMode.ColorAttachment1, DrawBufferMode.ColorAttachment2 };
        fixed (DrawBufferMode* ptr = attachments)
        {
            _gl.DrawBuffers(3, ptr);
        }
        
        // Depth renderbuffer
        _gDepthRbo = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _gDepthRbo);
        _gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24,
            (uint)width, (uint)height);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment,
            RenderbufferTarget.Renderbuffer, _gDepthRbo);
        
        // Verify completeness
        var status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete)
        {
            Console.WriteLine($"[DeferredRenderer] ⚠️ G-Buffer incomplete: {status}");
        }
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        
        // Create screen quad for lighting pass
        CreateScreenQuad();
        
        // Create lighting shader
        CreateLightingShader();
        
        _initialized = true;
        Console.WriteLine($"[DeferredRenderer] Initialized {width}x{height} G-Buffer (3 MRT + depth)");
    }
    
    private unsafe uint CreateGBufferTexture(InternalFormat internalFormat, PixelFormat format, PixelType type)
    {
        uint tex = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, tex);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, internalFormat,
            (uint)_width, (uint)_height, 0, format, type, null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        return tex;
    }
    
    private unsafe void CreateScreenQuad()
    {
        float[] quadVertices = {
            // Position (XY)    UV
            -1.0f,  1.0f,  0.0f, 1.0f,
            -1.0f, -1.0f,  0.0f, 0.0f,
             1.0f, -1.0f,  1.0f, 0.0f,
             
            -1.0f,  1.0f,  0.0f, 1.0f,
             1.0f, -1.0f,  1.0f, 0.0f,
             1.0f,  1.0f,  1.0f, 1.0f,
        };
        
        _screenQuadVao = _gl.GenVertexArray();
        _screenQuadVbo = _gl.GenBuffer();
        
        _gl.BindVertexArray(_screenQuadVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _screenQuadVbo);
        
        fixed (float* ptr = quadVertices)
        {
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(quadVertices.Length * sizeof(float)),
                ptr, BufferUsageARB.StaticDraw);
        }
        
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)0);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)(2 * sizeof(float)));
        
        _gl.BindVertexArray(0);
    }
    
    private void CreateLightingShader()
    {
        string vertSrc = @"
            #version 330 core
            layout (location = 0) in vec2 aPos;
            layout (location = 1) in vec2 aTexCoord;
            out vec2 vTexCoord;
            void main() {
                vTexCoord = aTexCoord;
                gl_Position = vec4(aPos, 0.0, 1.0);
            }
        ";
        
        string fragSrc = @"
            #version 330 core
            in vec2 vTexCoord;
            out vec4 FragColor;
            
            uniform sampler2D gAlbedo;     // RT0
            uniform sampler2D gNormal;     // RT1
            uniform sampler2D gPosition;   // RT2
            
            uniform vec3 uViewPos;
            uniform vec3 uLightDir;
            uniform vec3 uLightColor;
            uniform float uAmbientStrength;
            
            void main() {
                // Sample G-Buffer
                vec4 albedoMetal = texture(gAlbedo, vTexCoord);
                vec4 normalRough = texture(gNormal, vTexCoord);
                vec4 positionAO = texture(gPosition, vTexCoord);
                
                vec3 albedo = albedoMetal.rgb;
                float metallic = albedoMetal.a;
                vec3 normal = normalRough.xyz;
                float roughness = normalRough.a;
                vec3 fragPos = positionAO.xyz;
                float ao = positionAO.a;
                
                // Skip empty fragments
                if (length(normal) < 0.1) {
                    discard;
                }
                normal = normalize(normal);
                
                // Simple PBR-ish lighting
                vec3 viewDir = normalize(uViewPos - fragPos);
                vec3 lightDir = normalize(-uLightDir);
                
                // Diffuse
                float diff = max(dot(normal, lightDir), 0.0);
                vec3 diffuse = diff * uLightColor * albedo;
                
                // Specular (Blinn-Phong with roughness)
                vec3 halfDir = normalize(lightDir + viewDir);
                float shininess = mix(256.0, 4.0, roughness);
                float spec = pow(max(dot(normal, halfDir), 0.0), shininess);
                float specStrength = mix(0.3, 1.0, metallic);
                vec3 specular = specStrength * spec * uLightColor;
                
                // Ambient
                vec3 ambient = uAmbientStrength * albedo * ao;
                
                vec3 result = ambient + diffuse + specular;
                FragColor = vec4(result, 1.0);
            }
        ";
        
        uint vert = _gl.CreateShader(ShaderType.VertexShader);
        _gl.ShaderSource(vert, vertSrc);
        _gl.CompileShader(vert);
        
        uint frag = _gl.CreateShader(ShaderType.FragmentShader);
        _gl.ShaderSource(frag, fragSrc);
        _gl.CompileShader(frag);
        
        _lightingShader = _gl.CreateProgram();
        _gl.AttachShader(_lightingShader, vert);
        _gl.AttachShader(_lightingShader, frag);
        _gl.LinkProgram(_lightingShader);
        
        _gl.DeleteShader(vert);
        _gl.DeleteShader(frag);
    }
    
    /// <summary>
    /// Bind G-Buffer for geometry pass rendering.
    /// </summary>
    public void BeginGeometryPass()
    {
        if (!_initialized) return;
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _gBufferFbo);
        _gl.Viewport(0, 0, (uint)_width, (uint)_height);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
    }
    
    /// <summary>
    /// End geometry pass and begin lighting pass.
    /// </summary>
    public void BeginLightingPass(Vector3 viewPos, Vector3 lightDir, Vector3 lightColor, float ambientStrength = 0.3f)
    {
        if (!_initialized) return;
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        
        _gl.UseProgram(_lightingShader);
        
        // Bind G-Buffer textures
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _gAlbedoTex);
        _gl.Uniform1(_gl.GetUniformLocation(_lightingShader, "gAlbedo"), 0);
        
        _gl.ActiveTexture(TextureUnit.Texture1);
        _gl.BindTexture(TextureTarget.Texture2D, _gNormalTex);
        _gl.Uniform1(_gl.GetUniformLocation(_lightingShader, "gNormal"), 1);
        
        _gl.ActiveTexture(TextureUnit.Texture2);
        _gl.BindTexture(TextureTarget.Texture2D, _gPositionTex);
        _gl.Uniform1(_gl.GetUniformLocation(_lightingShader, "gPosition"), 2);
        
        // Set uniforms
        _gl.Uniform3(_gl.GetUniformLocation(_lightingShader, "uViewPos"), viewPos.X, viewPos.Y, viewPos.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_lightingShader, "uLightDir"), lightDir.X, lightDir.Y, lightDir.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_lightingShader, "uLightColor"), lightColor.X, lightColor.Y, lightColor.Z);
        _gl.Uniform1(_gl.GetUniformLocation(_lightingShader, "uAmbientStrength"), ambientStrength);
        
        // Render screen quad 
        _gl.BindVertexArray(_screenQuadVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        _gl.BindVertexArray(0);
    }
    
    /// <summary>
    /// Resize G-Buffer textures (call on window resize).
    /// </summary>
    public void Resize(int width, int height)
    {
        if (!_initialized) return;
        _width = width;
        _height = height;
        
        // Recreate textures at new size
        Dispose();
        Initialize(width, height);
    }
    
    /// <summary>Get G-Buffer texture IDs for debug visualization.</summary>
    public uint GetAlbedoTexture() => _gAlbedoTex;
    public uint GetNormalTexture() => _gNormalTex;
    public uint GetPositionTexture() => _gPositionTex;
    
    public void Dispose()
    {
        if (!_initialized) return;
        
        _gl.DeleteFramebuffer(_gBufferFbo);
        _gl.DeleteTexture(_gAlbedoTex);
        _gl.DeleteTexture(_gNormalTex);
        _gl.DeleteTexture(_gPositionTex);
        _gl.DeleteRenderbuffer(_gDepthRbo);
        _gl.DeleteProgram(_lightingShader);
        _gl.DeleteVertexArray(_screenQuadVao);
        _gl.DeleteBuffer(_screenQuadVbo);
        
        _initialized = false;
    }
}
