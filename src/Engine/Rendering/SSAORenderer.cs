using System;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Screen-Space Ambient Occlusion (SSAO). Samples hemisphere kernel around each
/// fragment using G-Buffer position + normal to darken crevices and contact areas.
/// Plugs into DeferredRenderer's G-Buffer textures.
/// </summary>
public class SSAORenderer : IDisposable
{
    private readonly GL _gl;
    
    // SSAO pass
    private uint _ssaoFbo;
    private uint _ssaoTex;         // Raw SSAO result (single channel)
    private uint _ssaoShader;
    
    // Blur pass (bilateral blur to remove noise)
    private uint _blurFbo;
    private uint _blurTex;
    private uint _blurShader;
    
    // Noise texture (4x4 random rotations)
    private uint _noiseTex;
    
    // Kernel samples
    private Vector3[] _kernel = null!;
    
    // Screen quad
    private uint _quadVao;
    private uint _quadVbo;
    
    private int _width;
    private int _height;
    private bool _initialized;
    
    /// <summary>Number of hemisphere samples (16-64 typical).</summary>
    public int KernelSize { get; set; } = 32;
    
    /// <summary>Sampling radius in world units.</summary>
    public float Radius { get; set; } = 1.5f;
    
    /// <summary>Occlusion power (higher = darker shadows).</summary>
    public float Power { get; set; } = 2.0f;
    
    /// <summary>Bias to prevent self-occlusion on flat surfaces.</summary>
    public float Bias { get; set; } = 0.025f;
    
    public SSAORenderer(GL gl)
    {
        _gl = gl;
    }
    
    public unsafe void Initialize(int width, int height)
    {
        _width = width;
        _height = height;
        
        // Generate hemisphere kernel
        GenerateKernel();
        
        // Create noise texture
        CreateNoiseTexture();
        
        // --- SSAO FBO ---
        _ssaoFbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _ssaoFbo);
        
        _ssaoTex = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _ssaoTex);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8,
            (uint)width, (uint)height, 0, PixelFormat.Red, PixelType.UnsignedByte, null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, _ssaoTex, 0);
        
        // --- Blur FBO ---
        _blurFbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _blurFbo);
        
        _blurTex = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _blurTex);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8,
            (uint)width, (uint)height, 0, PixelFormat.Red, PixelType.UnsignedByte, null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, _blurTex, 0);
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        
        // Create screen quad
        CreateScreenQuad();
        
        // Create shaders
        CreateSSAOShader();
        CreateBlurShader();
        
        _initialized = true;
        Console.WriteLine($"[SSAO] Initialized {width}x{height}, {KernelSize} samples, radius={Radius}");
    }
    
    /// <summary>
    /// Render SSAO using G-Buffer position and normal textures.
    /// Returns the blurred SSAO texture ID for use in lighting.
    /// </summary>
    public uint Render(uint gPositionTex, uint gNormalTex, Matrix4x4 projection)
    {
        if (!_initialized) return 0;
        
        // --- Pass 1: SSAO ---
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _ssaoFbo);
        _gl.Clear(ClearBufferMask.ColorBufferBit);
        _gl.UseProgram(_ssaoShader);
        
        // Bind G-Buffer textures
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, gPositionTex);
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "gPosition"), 0);
        
        _gl.ActiveTexture(TextureUnit.Texture1);
        _gl.BindTexture(TextureTarget.Texture2D, gNormalTex);
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "gNormal"), 1);
        
        _gl.ActiveTexture(TextureUnit.Texture2);
        _gl.BindTexture(TextureTarget.Texture2D, _noiseTex);
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "texNoise"), 2);
        
        // Set kernel samples
        for (int i = 0; i < _kernel.Length; i++)
        {
            _gl.Uniform3(_gl.GetUniformLocation(_ssaoShader, $"samples[{i}]"),
                _kernel[i].X, _kernel[i].Y, _kernel[i].Z);
        }
        
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "kernelSize"), KernelSize);
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "radius"), Radius);
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "bias"), Bias);
        _gl.Uniform1(_gl.GetUniformLocation(_ssaoShader, "power"), Power);
        _gl.Uniform2(_gl.GetUniformLocation(_ssaoShader, "noiseScale"),
            (float)_width / 4f, (float)_height / 4f);
        
        // Set projection matrix
        unsafe
        {
            _gl.UniformMatrix4(_gl.GetUniformLocation(_ssaoShader, "projection"),
                1, false, (float*)&projection);
        }
        
        DrawQuad();
        
        // --- Pass 2: Bilateral Blur ---
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _blurFbo);
        _gl.Clear(ClearBufferMask.ColorBufferBit);
        _gl.UseProgram(_blurShader);
        
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _ssaoTex);
        _gl.Uniform1(_gl.GetUniformLocation(_blurShader, "ssaoInput"), 0);
        
        DrawQuad();
        
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        
        return _blurTex;
    }
    
    /// <summary>Get the blurred SSAO texture for compositing.</summary>
    public uint GetSSAOTexture() => _blurTex;
    
    private void GenerateKernel()
    {
        var rng = new Random(42);
        _kernel = new Vector3[KernelSize];
        
        for (int i = 0; i < KernelSize; i++)
        {
            // Random point in hemisphere (tangent space, Z-up)
            var sample = new Vector3(
                (float)(rng.NextDouble() * 2 - 1),
                (float)(rng.NextDouble() * 2 - 1),
                (float)rng.NextDouble() // Z >= 0 (hemisphere)
            );
            sample = Vector3.Normalize(sample);
            sample *= (float)rng.NextDouble();
            
            // Accelerating interpolation: bias samples closer to origin
            float scale = (float)i / KernelSize;
            scale = 0.1f + scale * scale * 0.9f; // Lerp(0.1, 1.0, scale²)
            sample *= scale;
            
            _kernel[i] = sample;
        }
    }
    
    private unsafe void CreateNoiseTexture()
    {
        var rng = new Random(123);
        var noise = new float[16 * 3]; // 4x4 rotation vectors (XY only, Z=0)
        
        for (int i = 0; i < 16; i++)
        {
            noise[i * 3 + 0] = (float)(rng.NextDouble() * 2 - 1);
            noise[i * 3 + 1] = (float)(rng.NextDouble() * 2 - 1);
            noise[i * 3 + 2] = 0f;
        }
        
        _noiseTex = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _noiseTex);
        fixed (float* ptr = noise)
        {
            _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba16f,
                4, 4, 0, PixelFormat.Rgb, PixelType.Float, ptr);
        }
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.Repeat);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.Repeat);
    }
    
    private unsafe void CreateScreenQuad()
    {
        float[] verts = {
            -1f,  1f, 0f, 1f,  -1f, -1f, 0f, 0f,  1f, -1f, 1f, 0f,
            -1f,  1f, 0f, 1f,   1f, -1f, 1f, 0f,  1f,  1f, 1f, 1f,
        };
        
        _quadVao = _gl.GenVertexArray();
        _quadVbo = _gl.GenBuffer();
        _gl.BindVertexArray(_quadVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _quadVbo);
        fixed (float* ptr = verts)
        {
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(verts.Length * sizeof(float)), ptr, BufferUsageARB.StaticDraw);
        }
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)0);
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 4 * sizeof(float), (void*)(2 * sizeof(float)));
        _gl.BindVertexArray(0);
    }
    
    private void DrawQuad()
    {
        _gl.BindVertexArray(_quadVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 6);
        _gl.BindVertexArray(0);
    }
    
    private void CreateSSAOShader()
    {
        string vert = @"#version 330 core
            layout(location=0) in vec2 aPos;
            layout(location=1) in vec2 aUV;
            out vec2 vUV;
            void main() { vUV = aUV; gl_Position = vec4(aPos, 0, 1); }";
        
        string frag = $@"#version 330 core
            in vec2 vUV;
            out float FragColor;
            
            uniform sampler2D gPosition;
            uniform sampler2D gNormal;
            uniform sampler2D texNoise;
            
            uniform vec3 samples[{KernelSize}];
            uniform int kernelSize;
            uniform float radius;
            uniform float bias;
            uniform float power;
            uniform vec2 noiseScale;
            uniform mat4 projection;
            
            void main() {{
                vec3 fragPos = texture(gPosition, vUV).xyz;
                vec3 normal = normalize(texture(gNormal, vUV).xyz);
                vec3 randomVec = normalize(texture(texNoise, vUV * noiseScale).xyz);
                
                // Gram-Schmidt: create TBN from normal and random vector
                vec3 tangent = normalize(randomVec - normal * dot(randomVec, normal));
                vec3 bitangent = cross(normal, tangent);
                mat3 TBN = mat3(tangent, bitangent, normal);
                
                float occlusion = 0.0;
                for (int i = 0; i < kernelSize; i++) {{
                    vec3 samplePos = fragPos + TBN * samples[i] * radius;
                    
                    // Project sample to screen space
                    vec4 offset = projection * vec4(samplePos, 1.0);
                    offset.xy = offset.xy / offset.w * 0.5 + 0.5;
                    
                    float sampleDepth = texture(gPosition, offset.xy).z;
                    float rangeCheck = smoothstep(0.0, 1.0, radius / abs(fragPos.z - sampleDepth));
                    occlusion += (sampleDepth >= samplePos.z + bias ? 1.0 : 0.0) * rangeCheck;
                }}
                
                occlusion = 1.0 - (occlusion / float(kernelSize));
                FragColor = pow(occlusion, power);
            }}";
        
        _ssaoShader = CompileProgram(vert, frag);
    }
    
    private void CreateBlurShader()
    {
        string vert = @"#version 330 core
            layout(location=0) in vec2 aPos;
            layout(location=1) in vec2 aUV;
            out vec2 vUV;
            void main() { vUV = aUV; gl_Position = vec4(aPos, 0, 1); }";
        
        string frag = @"#version 330 core
            in vec2 vUV;
            out float FragColor;
            uniform sampler2D ssaoInput;
            
            void main() {
                vec2 texelSize = 1.0 / vec2(textureSize(ssaoInput, 0));
                float result = 0.0;
                for (int x = -2; x <= 2; x++) {
                    for (int y = -2; y <= 2; y++) {
                        vec2 offset = vec2(float(x), float(y)) * texelSize;
                        result += texture(ssaoInput, vUV + offset).r;
                    }
                }
                FragColor = result / 25.0;
            }";
        
        _blurShader = CompileProgram(vert, frag);
    }
    
    private uint CompileProgram(string vertSrc, string fragSrc)
    {
        uint v = _gl.CreateShader(ShaderType.VertexShader);
        _gl.ShaderSource(v, vertSrc);
        _gl.CompileShader(v);
        
        uint f = _gl.CreateShader(ShaderType.FragmentShader);
        _gl.ShaderSource(f, fragSrc);
        _gl.CompileShader(f);
        
        uint p = _gl.CreateProgram();
        _gl.AttachShader(p, v);
        _gl.AttachShader(p, f);
        _gl.LinkProgram(p);
        
        _gl.DeleteShader(v);
        _gl.DeleteShader(f);
        return p;
    }
    
    public void Dispose()
    {
        if (!_initialized) return;
        _gl.DeleteFramebuffer(_ssaoFbo);
        _gl.DeleteFramebuffer(_blurFbo);
        _gl.DeleteTexture(_ssaoTex);
        _gl.DeleteTexture(_blurTex);
        _gl.DeleteTexture(_noiseTex);
        _gl.DeleteProgram(_ssaoShader);
        _gl.DeleteProgram(_blurShader);
        _gl.DeleteVertexArray(_quadVao);
        _gl.DeleteBuffer(_quadVbo);
        _initialized = false;
    }
}
