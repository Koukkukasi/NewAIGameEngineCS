using System;
using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// Procedural skybox with atmospheric scattering, sun/moon, clouds, and time-of-day.
/// Renders as a fullscreen quad with a ray-direction-based fragment shader.
/// </summary>
public class SkyboxRenderer : IDisposable
{
    private readonly GL _gl;
    
    private uint _shader;
    private uint _vao, _vbo;
    private bool _initialized;
    
    // Time of day (0-24 hours)
    public float TimeOfDay { get; set; } = 12f;
    
    /// <summary>Auto-advance time at this rate (hours per second). 0 = static.</summary>
    public float TimeSpeed { get; set; } = 0f;
    
    // Sky colors
    public Vector3 ZenithDay { get; set; } = new(0.15f, 0.35f, 0.75f);
    public Vector3 HorizonDay { get; set; } = new(0.55f, 0.7f, 0.85f);
    public Vector3 ZenithNight { get; set; } = new(0.01f, 0.02f, 0.06f);
    public Vector3 HorizonNight { get; set; } = new(0.02f, 0.04f, 0.1f);
    
    // Sun
    public Vector3 SunColor { get; set; } = new(1f, 0.95f, 0.8f);
    public float SunSize { get; set; } = 0.03f;
    public float SunIntensity { get; set; } = 3f;
    
    // Clouds
    public float CloudCoverage { get; set; } = 0.4f;
    public float CloudSpeed { get; set; } = 0.02f;
    public float CloudHeight { get; set; } = 0.3f;
    
    // Fog
    public Vector3 FogColor { get; set; } = new(0.7f, 0.75f, 0.8f);
    public float FogDensity { get; set; } = 0.001f;
    
    public SkyboxRenderer(GL gl)
    {
        _gl = gl;
    }
    
    public unsafe void Initialize()
    {
        // Fullscreen triangle (covers screen with a single triangle, no clipping needed)
        float[] verts = { -1, -1, 3, -1, -1, 3 };
        
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = verts)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(verts.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), null);
        _gl.BindVertexArray(0);
        
        CreateShader();
        _initialized = true;
        Console.WriteLine("[SkyboxRenderer] Initialized");
    }
    
    /// <summary>
    /// Get the current sun direction based on time of day.
    /// </summary>
    public Vector3 GetSunDirection()
    {
        float angle = (TimeOfDay / 24f) * MathF.PI * 2f - MathF.PI / 2f;
        return Vector3.Normalize(new Vector3(
            MathF.Cos(angle),
            MathF.Sin(angle),
            MathF.Cos(angle) * 0.3f
        ));
    }
    
    /// <summary>
    /// Get ambient light color based on time of day.
    /// </summary>
    public Vector3 GetAmbientColor()
    {
        float dayFactor = MathF.Max(0, GetSunDirection().Y);
        return Vector3.Lerp(new Vector3(0.05f, 0.05f, 0.1f), new Vector3(0.4f, 0.45f, 0.5f), dayFactor);
    }
    
    public unsafe void Render(Matrix4x4 invViewProj, Vector3 cameraPos, float time)
    {
        if (!_initialized) return;
        
        if (TimeSpeed > 0)
            TimeOfDay = (TimeOfDay + TimeSpeed * 0.016f) % 24f;
        
        var sunDir = GetSunDirection();
        float dayFactor = MathF.Max(0, sunDir.Y);
        
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        
        _gl.UseProgram(_shader);
        _gl.UniformMatrix4(_gl.GetUniformLocation(_shader, "uInvViewProj"), 1, false, (float*)&invViewProj);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uCameraPos"), cameraPos.X, cameraPos.Y, cameraPos.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uSunDir"), sunDir.X, sunDir.Y, sunDir.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uSunColor"), SunColor.X, SunColor.Y, SunColor.Z);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uSunSize"), SunSize);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uSunIntensity"), SunIntensity);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uDayFactor"), dayFactor);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uZenithDay"), ZenithDay.X, ZenithDay.Y, ZenithDay.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uHorizonDay"), HorizonDay.X, HorizonDay.Y, HorizonDay.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uZenithNight"), ZenithNight.X, ZenithNight.Y, ZenithNight.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_shader, "uHorizonNight"), HorizonNight.X, HorizonNight.Y, HorizonNight.Z);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uCloudCoverage"), CloudCoverage);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uCloudSpeed"), CloudSpeed);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uCloudHeight"), CloudHeight);
        _gl.Uniform1(_gl.GetUniformLocation(_shader, "uTime"), time);
        
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);
        
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
    }
    
    /// <summary>
    /// Apply a sky preset.
    /// </summary>
    public void ApplyPreset(string preset)
    {
        switch (preset.ToLowerInvariant())
        {
            case "clear_day":
                TimeOfDay = 14f; CloudCoverage = 0.2f;
                ZenithDay = new(0.15f, 0.35f, 0.75f); HorizonDay = new(0.55f, 0.7f, 0.85f);
                break;
            case "overcast":
                TimeOfDay = 12f; CloudCoverage = 0.8f;
                ZenithDay = new(0.35f, 0.38f, 0.42f); HorizonDay = new(0.5f, 0.52f, 0.53f);
                break;
            case "sunset":
                TimeOfDay = 18.5f; CloudCoverage = 0.35f;
                SunColor = new(1f, 0.6f, 0.3f); HorizonDay = new(0.9f, 0.5f, 0.3f);
                break;
            case "dawn":
                TimeOfDay = 6f; CloudCoverage = 0.3f;
                SunColor = new(1f, 0.7f, 0.5f); HorizonDay = new(0.8f, 0.6f, 0.5f);
                break;
            case "night":
                TimeOfDay = 2f; CloudCoverage = 0.15f;
                break;
            case "overcast_cold":
                TimeOfDay = 11f; CloudCoverage = 0.85f;
                ZenithDay = new(0.4f, 0.42f, 0.5f); HorizonDay = new(0.6f, 0.62f, 0.65f);
                SunColor = new(0.7f, 0.72f, 0.8f);
                break;
            case "hazy":
                TimeOfDay = 13f; CloudCoverage = 0.5f;
                HorizonDay = new(0.65f, 0.6f, 0.55f); FogDensity = 0.003f;
                break;
            case "clear_hot":
                TimeOfDay = 14f; CloudCoverage = 0.1f;
                ZenithDay = new(0.2f, 0.4f, 0.85f); HorizonDay = new(0.7f, 0.75f, 0.8f);
                SunIntensity = 4f;
                break;
        }
        Console.WriteLine($"[SkyboxRenderer] Applied preset: {preset}");
    }
    
    private void CreateShader()
    {
        string vert = @"#version 330 core
            layout(location=0) in vec2 aPos;
            out vec2 vUV;
            void main() {
                vUV = aPos * 0.5 + 0.5;
                gl_Position = vec4(aPos, 0.9999, 1.0);
            }";
        
        string frag = @"#version 330 core
            in vec2 vUV;
            out vec4 FragColor;
            
            uniform mat4 uInvViewProj;
            uniform vec3 uCameraPos;
            uniform vec3 uSunDir;
            uniform vec3 uSunColor;
            uniform float uSunSize;
            uniform float uSunIntensity;
            uniform float uDayFactor;
            uniform vec3 uZenithDay, uHorizonDay;
            uniform vec3 uZenithNight, uHorizonNight;
            uniform float uCloudCoverage;
            uniform float uCloudSpeed;
            uniform float uCloudHeight;
            uniform float uTime;
            
            // Simple hash-based noise
            float hash(vec2 p) {
                return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
            }
            
            float noise(vec2 p) {
                vec2 i = floor(p);
                vec2 f = fract(p);
                f = f * f * (3.0 - 2.0 * f);
                return mix(
                    mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x),
                    mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x),
                    f.y);
            }
            
            float fbm(vec2 p) {
                float value = 0.0;
                float amplitude = 0.5;
                for (int i = 0; i < 4; i++) {
                    value += amplitude * noise(p);
                    p *= 2.0;
                    amplitude *= 0.5;
                }
                return value;
            }
            
            void main() {
                // Reconstruct ray direction from screen UV
                vec4 clipPos = vec4(vUV * 2.0 - 1.0, 1.0, 1.0);
                vec4 worldPos = uInvViewProj * clipPos;
                vec3 rayDir = normalize(worldPos.xyz / worldPos.w - uCameraPos);
                
                float elevation = rayDir.y;
                
                // Sky gradient (day/night blend)
                vec3 zenith = mix(uZenithNight, uZenithDay, uDayFactor);
                vec3 horizon = mix(uHorizonNight, uHorizonDay, uDayFactor);
                float gradientT = max(0.0, elevation);
                vec3 skyColor = mix(horizon, zenith, pow(gradientT, 0.5));
                
                // Sunset/sunrise glow near horizon
                float sunsetGlow = pow(max(0.0, 1.0 - abs(elevation) * 3.0), 3.0);
                float sunAlign = pow(max(0.0, dot(rayDir, uSunDir)), 4.0);
                skyColor += uSunColor * sunsetGlow * sunAlign * 0.5 * uDayFactor;
                
                // Sun disc
                float sunAngle = acos(max(0.0, dot(rayDir, uSunDir)));
                float sunDisc = smoothstep(uSunSize, uSunSize * 0.5, sunAngle);
                skyColor += uSunColor * sunDisc * uSunIntensity;
                
                // Sun halo
                float halo = pow(max(0.0, dot(rayDir, uSunDir)), 128.0);
                skyColor += uSunColor * halo * 0.3;
                
                // Stars (night only)
                float starField = step(0.997, hash(floor(rayDir.xz * 500.0 + rayDir.y * 200.0)));
                skyColor += vec3(starField * 0.5) * (1.0 - uDayFactor) * step(0.1, elevation);
                
                // Clouds
                if (elevation > 0.0 && uCloudCoverage > 0.0) {
                    vec2 cloudUV = rayDir.xz / (rayDir.y + 0.1) * 3.0;
                    cloudUV += uTime * uCloudSpeed;
                    float cloudNoise = fbm(cloudUV * 2.0);
                    float clouds = smoothstep(1.0 - uCloudCoverage, 1.0, cloudNoise);
                    
                    vec3 cloudColor = mix(vec3(0.9, 0.92, 0.95), uSunColor * 0.8, 
                        pow(max(0.0, dot(normalize(vec3(cloudUV.x, uCloudHeight, cloudUV.y)), uSunDir)), 2.0));
                    
                    // Darken cloud undersides
                    cloudColor *= 0.7 + 0.3 * uDayFactor;
                    
                    skyColor = mix(skyColor, cloudColor, clouds * 0.7);
                }
                
                // Below horizon: darken
                if (elevation < 0.0) {
                    skyColor *= 0.3 + 0.7 * max(0.0, 1.0 + elevation * 5.0);
                }
                
                FragColor = vec4(skyColor, 1.0);
            }";
        
        uint vs = _gl.CreateShader(ShaderType.VertexShader); _gl.ShaderSource(vs, vert); _gl.CompileShader(vs);
        uint fs = _gl.CreateShader(ShaderType.FragmentShader); _gl.ShaderSource(fs, frag); _gl.CompileShader(fs);
        _shader = _gl.CreateProgram(); _gl.AttachShader(_shader, vs); _gl.AttachShader(_shader, fs); _gl.LinkProgram(_shader);
        _gl.DeleteShader(vs); _gl.DeleteShader(fs);
    }
    
    public void Dispose()
    {
        if (!_initialized) return;
        _gl.DeleteProgram(_shader);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteBuffer(_vbo);
        _initialized = false;
    }
}
