using System;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Post-processing effects pipeline with Bloom, Tonemapping, and more.
/// </summary>
public class PostProcessing : IDisposable
{
    private readonly GL _gl;
    
    // Framebuffers for multi-pass rendering
    private uint _hdrFramebuffer;
    private uint _hdrColorTexture;
    private uint _hdrDepthRenderbuffer;
    
    private uint _bloomPingPongFbo0, _bloomPingPongFbo1;
    private uint _bloomPingPongTex0, _bloomPingPongTex1;
    
    // Shaders
    private uint _bloomExtractShader;
    private uint _bloomBlurShader;
    private uint _tonemapShader;
    
    // Screen quad VAO
    private uint _quadVao, _quadVbo;
    
    // Settings — defaults tuned to prevent over-brightness (see regression tests)
    public bool BloomEnabled { get; set; } = true;
    public float BloomThreshold { get; set; } = 1.0f;
    public float BloomIntensity { get; set; } = 0.35f;
    public int BloomPasses { get; set; } = 4;
    public float Exposure { get; set; } = 1.0f;
    public float Gamma { get; set; } = 2.2f;
    public float VignetteStrength { get; set; } = 0.25f;
    
    private int _width, _height;
    private bool _initialized;
    
    public PostProcessing(GL gl)
    {
        _gl = gl;
    }
    
    /// <summary>
    /// Initialize framebuffers and shaders for the given screen size.
    /// </summary>
    public void Initialize(int width, int height)
    {
        _width = width;
        _height = height;
        
        CreateFramebuffers();
        CreateShaders();
        CreateScreenQuad();
        
        _initialized = true;
        Console.WriteLine($"[PostProcessing] Initialized {width}x{height} with Bloom enabled");
    }
    
    private unsafe void CreateFramebuffers()
    {
        // Main HDR framebuffer
        _hdrFramebuffer = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _hdrFramebuffer);
        
        // HDR color texture (RGBA16F for high dynamic range)
        _hdrColorTexture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _hdrColorTexture);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba16f, (uint)_width, (uint)_height, 0, PixelFormat.Rgba, PixelType.Float, null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _hdrColorTexture, 0);
        
        // Depth buffer
        _hdrDepthRenderbuffer = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _hdrDepthRenderbuffer);
        _gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)_width, (uint)_height);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _hdrDepthRenderbuffer);
        
        // Ping-pong framebuffers for Gaussian blur (half resolution for performance)
        int bloomWidth = _width / 2;
        int bloomHeight = _height / 2;
        
        _bloomPingPongFbo0 = _gl.GenFramebuffer();
        _bloomPingPongTex0 = CreateBloomTexture(bloomWidth, bloomHeight);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _bloomPingPongFbo0);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _bloomPingPongTex0, 0);
        
        _bloomPingPongFbo1 = _gl.GenFramebuffer();
        _bloomPingPongTex1 = CreateBloomTexture(bloomWidth, bloomHeight);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _bloomPingPongFbo1);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _bloomPingPongTex1, 0);
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }
    
    private unsafe uint CreateBloomTexture(int width, int height)
    {
        uint tex = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, tex);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba16f, (uint)width, (uint)height, 0, PixelFormat.Rgba, PixelType.Float, null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        return tex;
    }
    
    private void CreateShaders()
    {
        // Bloom extract shader - extracts bright pixels
        string bloomExtractVert = @"
            #version 330 core
            layout (location = 0) in vec2 aPos;
            layout (location = 1) in vec2 aTexCoords;
            out vec2 TexCoords;
            void main() {
                TexCoords = aTexCoords;
                gl_Position = vec4(aPos, 0.0, 1.0);
            }";
        
        string bloomExtractFrag = @"
            #version 330 core
            in vec2 TexCoords;
            out vec4 FragColor;
            uniform sampler2D scene;
            uniform float threshold;
            void main() {
                vec3 color = texture(scene, TexCoords).rgb;
                float brightness = dot(color, vec3(0.2126, 0.7152, 0.0722));
                if (brightness > threshold)
                    FragColor = vec4(color, 1.0);
                else
                    FragColor = vec4(0.0, 0.0, 0.0, 1.0);
            }";
        
        _bloomExtractShader = CompileShader(bloomExtractVert, bloomExtractFrag);
        
        // Gaussian blur shader
        string blurFrag = @"
            #version 330 core
            in vec2 TexCoords;
            out vec4 FragColor;
            uniform sampler2D image;
            uniform bool horizontal;
            void main() {
                float weight0 = 0.227027;
                float weight1 = 0.1945946;
                float weight2 = 0.1216216;
                float weight3 = 0.054054;
                float weight4 = 0.016216;
                vec2 tex_offset = 1.0 / textureSize(image, 0);
                vec3 result = texture(image, TexCoords).rgb * weight0;
                if (horizontal) {
                    result += texture(image, TexCoords + vec2(tex_offset.x * 1.0, 0.0)).rgb * weight1;
                    result += texture(image, TexCoords - vec2(tex_offset.x * 1.0, 0.0)).rgb * weight1;
                    result += texture(image, TexCoords + vec2(tex_offset.x * 2.0, 0.0)).rgb * weight2;
                    result += texture(image, TexCoords - vec2(tex_offset.x * 2.0, 0.0)).rgb * weight2;
                    result += texture(image, TexCoords + vec2(tex_offset.x * 3.0, 0.0)).rgb * weight3;
                    result += texture(image, TexCoords - vec2(tex_offset.x * 3.0, 0.0)).rgb * weight3;
                    result += texture(image, TexCoords + vec2(tex_offset.x * 4.0, 0.0)).rgb * weight4;
                    result += texture(image, TexCoords - vec2(tex_offset.x * 4.0, 0.0)).rgb * weight4;
                } else {
                    result += texture(image, TexCoords + vec2(0.0, tex_offset.y * 1.0)).rgb * weight1;
                    result += texture(image, TexCoords - vec2(0.0, tex_offset.y * 1.0)).rgb * weight1;
                    result += texture(image, TexCoords + vec2(0.0, tex_offset.y * 2.0)).rgb * weight2;
                    result += texture(image, TexCoords - vec2(0.0, tex_offset.y * 2.0)).rgb * weight2;
                    result += texture(image, TexCoords + vec2(0.0, tex_offset.y * 3.0)).rgb * weight3;
                    result += texture(image, TexCoords - vec2(0.0, tex_offset.y * 3.0)).rgb * weight3;
                    result += texture(image, TexCoords + vec2(0.0, tex_offset.y * 4.0)).rgb * weight4;
                    result += texture(image, TexCoords - vec2(0.0, tex_offset.y * 4.0)).rgb * weight4;
                }
                FragColor = vec4(result, 1.0);
            }";
        
        _bloomBlurShader = CompileShader(bloomExtractVert, blurFrag);
        
        // Final tonemap + bloom combine shader with vignette
        string tonemapFrag = @"
            #version 330 core
            in vec2 TexCoords;
            out vec4 FragColor;
            uniform sampler2D scene;
            uniform sampler2D bloomBlur;
            uniform float bloomIntensity;
            uniform float exposure;
            uniform float gamma;
            uniform bool bloomEnabled;
            uniform float vignetteStrength;
            void main() {
                vec3 hdrColor = texture(scene, TexCoords).rgb;
                vec3 bloomColor = texture(bloomBlur, TexCoords).rgb;
                
                if (bloomEnabled)
                    hdrColor += bloomColor * bloomIntensity;
                
                // Reinhard tonemapping
                vec3 mapped = vec3(1.0) - exp(-hdrColor * exposure);
                
                // Gamma correction
                mapped = pow(mapped, vec3(1.0 / gamma));
                
                // Vignette — darken edges for cinematic feel
                vec2 uv = TexCoords * 2.0 - 1.0;
                float vignette = 1.0 - dot(uv, uv) * vignetteStrength;
                vignette = clamp(vignette, 0.0, 1.0);
                mapped *= vignette;
                
                FragColor = vec4(mapped, 1.0);
            }";
        
        _tonemapShader = CompileShader(bloomExtractVert, tonemapFrag);
    }
    
    private uint CompileShader(string vertSource, string fragSource)
    {
        uint vert = _gl.CreateShader(ShaderType.VertexShader);
        _gl.ShaderSource(vert, vertSource);
        _gl.CompileShader(vert);
        string vertLog = _gl.GetShaderInfoLog(vert);
        if (!string.IsNullOrWhiteSpace(vertLog))
            Console.WriteLine($"[PostProcessing] VertexShader error: {vertLog}");
        
        uint frag = _gl.CreateShader(ShaderType.FragmentShader);
        _gl.ShaderSource(frag, fragSource);
        _gl.CompileShader(frag);
        string fragLog = _gl.GetShaderInfoLog(frag);
        if (!string.IsNullOrWhiteSpace(fragLog))
            Console.WriteLine($"[PostProcessing] FragmentShader error: {fragLog}");
        
        uint program = _gl.CreateProgram();
        _gl.AttachShader(program, vert);
        _gl.AttachShader(program, frag);
        _gl.LinkProgram(program);
        
        _gl.GetProgram(program, GLEnum.LinkStatus, out var status);
        if (status == 0)
        {
            string linkLog = _gl.GetProgramInfoLog(program);
            throw new Exception($"PostProcessing shader link failed: {linkLog}");
        }
        
        _gl.DeleteShader(vert);
        _gl.DeleteShader(frag);
        
        return program;
    }
    
    private unsafe void CreateScreenQuad()
    {
        float[] quadVertices = {
            // positions   // texCoords
            -1.0f,  1.0f,  0.0f, 1.0f,
            -1.0f, -1.0f,  0.0f, 0.0f,
             1.0f, -1.0f,  1.0f, 0.0f,
            -1.0f,  1.0f,  0.0f, 1.0f,
             1.0f, -1.0f,  1.0f, 0.0f,
             1.0f,  1.0f,  1.0f, 1.0f
        };
        
        _quadVao = _gl.GenVertexArray();
        _quadVbo = _gl.GenBuffer();
        
        _gl.BindVertexArray(_quadVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _quadVbo);
        
        fixed (float* v = quadVertices)
        {
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(quadVertices.Length * sizeof(float)), v, BufferUsageARB.StaticDraw);
        }
        
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)0);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)(2 * sizeof(float)));
        
        _gl.BindVertexArray(0);
    }
    
    /// <summary>
    /// Bind HDR framebuffer for scene rendering.
    /// </summary>
    public void BeginScene()
    {
        if (!_initialized) return;
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _hdrFramebuffer);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
    }
    
    /// <summary>
    /// Apply post-processing and render to screen.
    /// </summary>
    public void EndScene()
    {
        if (!_initialized) return;
        
        // 1. Extract bright pixels for bloom
        if (BloomEnabled)
        {
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _bloomPingPongFbo0);
            _gl.Viewport(0, 0, (uint)(_width / 2), (uint)(_height / 2));
            _gl.UseProgram(_bloomExtractShader);
            _gl.Uniform1(_gl.GetUniformLocation(_bloomExtractShader, "scene"), 0);
            _gl.Uniform1(_gl.GetUniformLocation(_bloomExtractShader, "threshold"), BloomThreshold);
            _gl.ActiveTexture(TextureUnit.Texture0);
            _gl.BindTexture(TextureTarget.Texture2D, _hdrColorTexture);
            RenderQuad();
            
            // 2. Ping-pong Gaussian blur
            bool horizontal = true;
            for (int i = 0; i < BloomPasses * 2; i++)
            {
                _gl.BindFramebuffer(FramebufferTarget.Framebuffer, horizontal ? _bloomPingPongFbo1 : _bloomPingPongFbo0);
                _gl.UseProgram(_bloomBlurShader);
                _gl.Uniform1(_gl.GetUniformLocation(_bloomBlurShader, "image"), 0);
                _gl.Uniform1(_gl.GetUniformLocation(_bloomBlurShader, "horizontal"), horizontal ? 1 : 0);
                _gl.ActiveTexture(TextureUnit.Texture0);
                _gl.BindTexture(TextureTarget.Texture2D, horizontal ? _bloomPingPongTex0 : _bloomPingPongTex1);
                RenderQuad();
                horizontal = !horizontal;
            }
        }
        
        // 3. Final pass - combine bloom with scene and apply tonemapping
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Viewport(0, 0, (uint)_width, (uint)_height);
        _gl.Clear(ClearBufferMask.ColorBufferBit);
        
        _gl.UseProgram(_tonemapShader);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "scene"), 0);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "bloomBlur"), 1);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "bloomIntensity"), BloomIntensity);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "exposure"), Exposure);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "gamma"), Gamma);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "bloomEnabled"), BloomEnabled ? 1 : 0);
        _gl.Uniform1(_gl.GetUniformLocation(_tonemapShader, "vignetteStrength"), VignetteStrength);
        
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _hdrColorTexture);
        _gl.ActiveTexture(TextureUnit.Texture1);
        _gl.BindTexture(TextureTarget.Texture2D, _bloomPingPongTex0);
        
        RenderQuad();
    }
    
    private void RenderQuad()
    {
        _gl.BindVertexArray(_quadVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        _gl.BindVertexArray(0);
    }
    
    public void Resize(int width, int height)
    {
        if (!_initialized) return;
        
        _width = width;
        _height = height;
        
        // Only recreate framebuffer textures — keep shaders and quad intact
        _gl.DeleteFramebuffer(_hdrFramebuffer);
        _gl.DeleteTexture(_hdrColorTexture);
        _gl.DeleteRenderbuffer(_hdrDepthRenderbuffer);
        _gl.DeleteFramebuffer(_bloomPingPongFbo0);
        _gl.DeleteFramebuffer(_bloomPingPongFbo1);
        _gl.DeleteTexture(_bloomPingPongTex0);
        _gl.DeleteTexture(_bloomPingPongTex1);
        CreateFramebuffers();
    }
    
    public void Dispose()
    {
        if (!_initialized) return;
        
        _gl.DeleteFramebuffer(_hdrFramebuffer);
        _gl.DeleteTexture(_hdrColorTexture);
        _gl.DeleteRenderbuffer(_hdrDepthRenderbuffer);
        _gl.DeleteFramebuffer(_bloomPingPongFbo0);
        _gl.DeleteFramebuffer(_bloomPingPongFbo1);
        _gl.DeleteTexture(_bloomPingPongTex0);
        _gl.DeleteTexture(_bloomPingPongTex1);
        _gl.DeleteProgram(_bloomExtractShader);
        _gl.DeleteProgram(_bloomBlurShader);
        _gl.DeleteProgram(_tonemapShader);
        _gl.DeleteVertexArray(_quadVao);
        _gl.DeleteBuffer(_quadVbo);
        
        _initialized = false;
    }
}
