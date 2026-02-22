// ═══════════════════════════════════════════════════════════════
// Shader Library — Phase 50
// Centralized shader management with embedded GLSL and hot-reload
// ═══════════════════════════════════════════════════════════════

using Silk.NET.OpenGL;
using System.Numerics;

namespace Engine.Rendering;

// ─────────────────────────────────────────────────
// Shader Library
// ─────────────────────────────────────────────────

public class ShaderLibrary : IDisposable
{
    private readonly GL _gl;
    private readonly Dictionary<string, Shader> _shaders = new();
    private readonly Dictionary<string, (string vert, string frag)> _sources = new();
    private FileSystemWatcher? _watcher;
    private string? _shaderDirectory;
    private readonly Queue<string> _reloadQueue = new();

    public static ShaderLibrary? Instance { get; private set; }

    public ShaderLibrary(GL gl)
    {
        _gl = gl;
        Instance = this;
        RegisterBuiltinShaders();
        Console.WriteLine($"[SHADER_LIB] Initialized with {_sources.Count} built-in shaders");
    }

    // ─── Shader Access ───

    /// <summary>Get a compiled shader by name. Compiles on first access.</summary>
    public Shader Get(string name)
    {
        if (_shaders.TryGetValue(name, out var cached))
            return cached;

        if (_sources.TryGetValue(name, out var source))
        {
            var shader = CompileFromSource(source.vert, source.frag, name);
            _shaders[name] = shader;
            return shader;
        }

        Console.WriteLine($"[SHADER_LIB] Shader '{name}' not found, returning default");
        return Get("default");
    }

    /// <summary>Check if a shader exists.</summary>
    public bool Has(string name) => _sources.ContainsKey(name) || _shaders.ContainsKey(name);

    /// <summary>Register a custom shader from source strings.</summary>
    public void Register(string name, string vertexSource, string fragmentSource)
    {
        _sources[name] = (vertexSource, fragmentSource);
        // Invalidate cached compiled version
        if (_shaders.TryGetValue(name, out var old))
        {
            old.Dispose();
            _shaders.Remove(name);
        }
    }

    /// <summary>Register a shader from file paths.</summary>
    public void RegisterFromFiles(string name, string vertexPath, string fragmentPath)
    {
        if (File.Exists(vertexPath) && File.Exists(fragmentPath))
        {
            var vert = File.ReadAllText(vertexPath);
            var frag = File.ReadAllText(fragmentPath);
            Register(name, vert, frag);
        }
        else
        {
            Console.WriteLine($"[SHADER_LIB] Shader files not found for '{name}'");
        }
    }

    // ─── Hot-Reload ───

    /// <summary>Enable file watching for shader hot-reload.</summary>
    public void EnableHotReload(string shaderDirectory)
    {
        _shaderDirectory = shaderDirectory;
        if (!Directory.Exists(shaderDirectory))
        {
            Directory.CreateDirectory(shaderDirectory);
            return;
        }

        _watcher = new FileSystemWatcher(shaderDirectory, "*.glsl")
        {
            IncludeSubdirectories = true,
            EnableRaisingEvents = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
        };

        _watcher.Changed += (_, e) =>
        {
            lock (_reloadQueue)
                _reloadQueue.Enqueue(e.FullPath);
        };

        Console.WriteLine($"[SHADER_LIB] Hot-reload watching: {shaderDirectory}");
    }

    /// <summary>Process pending hot-reload. Call once per frame.</summary>
    public void ProcessHotReload()
    {
        lock (_reloadQueue)
        {
            while (_reloadQueue.Count > 0)
            {
                var path = _reloadQueue.Dequeue();
                var name = Path.GetFileNameWithoutExtension(path);

                // Convention: name.vert.glsl / name.frag.glsl
                var baseName = name.Replace(".vert", "").Replace(".frag", "");
                var vertPath = Path.Combine(_shaderDirectory!, $"{baseName}.vert.glsl");
                var fragPath = Path.Combine(_shaderDirectory!, $"{baseName}.frag.glsl");

                if (File.Exists(vertPath) && File.Exists(fragPath))
                {
                    try
                    {
                        RegisterFromFiles(baseName, vertPath, fragPath);
                        Console.WriteLine($"[SHADER_LIB] Hot-reloaded: {baseName}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[SHADER_LIB] Hot-reload failed for {baseName}: {ex.Message}");
                    }
                }
            }
        }
    }

    // ─── Compilation ───

    private Shader CompileFromSource(string vertexSource, string fragmentSource, string name)
    {
        try
        {
            uint vertHandle = CompileStage(ShaderType.VertexShader, vertexSource, name);
            uint fragHandle = CompileStage(ShaderType.FragmentShader, fragmentSource, name);

            uint program = _gl.CreateProgram();
            _gl.AttachShader(program, vertHandle);
            _gl.AttachShader(program, fragHandle);
            _gl.LinkProgram(program);

            _gl.GetProgram(program, GLEnum.LinkStatus, out var status);
            if (status == 0)
            {
                string log = _gl.GetProgramInfoLog(program);
                throw new Exception($"Link failed for '{name}': {log}");
            }

            _gl.DetachShader(program, vertHandle);
            _gl.DetachShader(program, fragHandle);
            _gl.DeleteShader(vertHandle);
            _gl.DeleteShader(fragHandle);

            // Use reflection to create Shader without file paths
            // We create a wrapper that holds the program handle
            return new ShaderFromProgram(_gl, program);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SHADER_LIB] Compilation failed for '{name}': {ex.Message}");
            throw;
        }
    }

    private uint CompileStage(ShaderType type, string source, string name)
    {
        uint handle = _gl.CreateShader(type);
        _gl.ShaderSource(handle, source);
        _gl.CompileShader(handle);

        string log = _gl.GetShaderInfoLog(handle);
        if (!string.IsNullOrWhiteSpace(log))
            Console.WriteLine($"[SHADER_LIB] {type} warning for '{name}': {log}");

        return handle;
    }

    // ─── Built-in Shaders ───

    private void RegisterBuiltinShaders()
    {
        // 1. Default (simple lit)
        Register("default", DefaultVertexShader, DefaultFragmentShader);

        // 2. PBR Lit
        Register("pbr_lit", PBRVertexShader, PBRFragmentShader);

        // 3. Terrain
        Register("terrain", TerrainVertexShader, TerrainFragmentShader);

        // 4. Water
        Register("water", WaterVertexShader, WaterFragmentShader);

        // 5. Particle Billboard
        Register("particle", ParticleVertexShader, ParticleFragmentShader);

        // 6. Skybox
        Register("skybox", SkyboxVertexShader, SkyboxFragmentShader);

        // 7. Shadow depth
        Register("shadow", ShadowVertexShader, ShadowFragmentShader);

        // 8. UI
        Register("ui", UIVertexShader, UIFragmentShader);
    }

    // ─── GLSL Source Strings ───

    public static readonly string DefaultVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec2 aTexCoord;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProj;

out vec3 vWorldPos;
out vec3 vNormal;
out vec2 vTexCoord;

void main()
{
    vec4 worldPos = uModel * vec4(aPosition, 1.0);
    vWorldPos = worldPos.xyz;
    vNormal = mat3(transpose(inverse(uModel))) * aNormal;
    vTexCoord = aTexCoord;
    gl_Position = uProj * uView * worldPos;
}";

    public static readonly string DefaultFragmentShader = @"#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;
in vec2 vTexCoord;

uniform vec4 uColor;
uniform vec3 uLightDir;
uniform vec3 uLightColor;
uniform vec3 uAmbient;

out vec4 FragColor;

void main()
{
    vec3 N = normalize(vNormal);
    vec3 L = normalize(-uLightDir);
    float NdotL = max(dot(N, L), 0.0);
    vec3 diffuse = uLightColor * NdotL;
    vec3 lighting = uAmbient + diffuse;
    FragColor = vec4(lighting * uColor.rgb, uColor.a);
}";

    public static readonly string PBRVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec2 aTexCoord;
layout(location = 3) in vec4 aTangent;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProj;

out vec3 vWorldPos;
out vec3 vNormal;
out vec2 vTexCoord;
out mat3 vTBN;

void main()
{
    vec4 worldPos = uModel * vec4(aPosition, 1.0);
    vWorldPos = worldPos.xyz;
    mat3 normalMatrix = mat3(transpose(inverse(uModel)));
    vNormal = normalMatrix * aNormal;
    vTexCoord = aTexCoord;

    vec3 T = normalize(normalMatrix * aTangent.xyz);
    vec3 N = normalize(vNormal);
    vec3 B = cross(N, T) * aTangent.w;
    vTBN = mat3(T, B, N);

    gl_Position = uProj * uView * worldPos;
}";

    public static readonly string PBRFragmentShader = @"#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;
in vec2 vTexCoord;
in mat3 vTBN;

uniform sampler2D u_albedoMap;
uniform sampler2D u_normalMap;
uniform sampler2D u_metallicRoughnessMap;
uniform sampler2D u_aoMap;
uniform sampler2D u_emissiveMap;
uniform vec4 u_albedoColor;
uniform vec3 u_emissiveColor;
uniform float u_metallic;
uniform float u_roughness;
uniform int u_hasAlbedoTex;
uniform int u_hasNormalTex;
uniform int u_hasMetallicRoughnessTex;
uniform int u_hasAOTex;
uniform int u_hasEmissiveTex;
uniform vec3 uCameraPos;
uniform vec3 uLightDir;
uniform vec3 uLightColor;

out vec4 FragColor;

const float PI = 3.14159265359;

float DistributionGGX(vec3 N, vec3 H, float roughness)
{
    float a = roughness * roughness;
    float a2 = a * a;
    float NdotH = max(dot(N, H), 0.0);
    float denom = (NdotH * NdotH * (a2 - 1.0) + 1.0);
    return a2 / (PI * denom * denom);
}

float GeometrySchlickGGX(float NdotV, float roughness)
{
    float r = roughness + 1.0;
    float k = (r * r) / 8.0;
    return NdotV / (NdotV * (1.0 - k) + k);
}

vec3 FresnelSchlick(float cosTheta, vec3 F0)
{
    return F0 + (1.0 - F0) * pow(clamp(1.0 - cosTheta, 0.0, 1.0), 5.0);
}

void main()
{
    vec4 albedo = u_hasAlbedoTex == 1 ? texture(u_albedoMap, vTexCoord) * u_albedoColor : u_albedoColor;
    vec3 N = u_hasNormalTex == 1 ? normalize(vTBN * (texture(u_normalMap, vTexCoord).rgb * 2.0 - 1.0)) : normalize(vNormal);
    float metallic = u_hasMetallicRoughnessTex == 1 ? texture(u_metallicRoughnessMap, vTexCoord).b * u_metallic : u_metallic;
    float roughness = u_hasMetallicRoughnessTex == 1 ? texture(u_metallicRoughnessMap, vTexCoord).g * u_roughness : u_roughness;
    float ao = u_hasAOTex == 1 ? texture(u_aoMap, vTexCoord).r : 1.0;
    vec3 emissive = u_hasEmissiveTex == 1 ? texture(u_emissiveMap, vTexCoord).rgb * u_emissiveColor : u_emissiveColor;

    vec3 V = normalize(uCameraPos - vWorldPos);
    vec3 L = normalize(-uLightDir);
    vec3 H = normalize(V + L);

    vec3 F0 = mix(vec3(0.04), albedo.rgb, metallic);
    float NDF = DistributionGGX(N, H, roughness);
    float G = GeometrySchlickGGX(max(dot(N, V), 0.0), roughness) * GeometrySchlickGGX(max(dot(N, L), 0.0), roughness);
    vec3 F = FresnelSchlick(max(dot(H, V), 0.0), F0);

    vec3 specular = (NDF * G * F) / max(4.0 * max(dot(N, V), 0.0) * max(dot(N, L), 0.0), 0.0001);
    vec3 kD = (1.0 - F) * (1.0 - metallic);
    float NdotL = max(dot(N, L), 0.0);

    vec3 Lo = (kD * albedo.rgb / PI + specular) * uLightColor * NdotL;
    vec3 ambient = vec3(0.35) * albedo.rgb * ao;
    vec3 color = ambient + Lo + emissive;

    // Tone mapping (Reinhard)
    color = color / (color + vec3(1.0));
    // Gamma correction
    color = pow(color, vec3(1.0 / 2.2));

    FragColor = vec4(color, albedo.a);
}";

    public static readonly string TerrainVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec2 aTexCoord;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProj;

out vec3 vWorldPos;
out vec3 vNormal;
out vec2 vTexCoord;
out float vHeight;

void main()
{
    vec4 worldPos = uModel * vec4(aPosition, 1.0);
    vWorldPos = worldPos.xyz;
    vNormal = mat3(transpose(inverse(uModel))) * aNormal;
    vTexCoord = aTexCoord;
    vHeight = aPosition.y;
    gl_Position = uProj * uView * worldPos;
}";

    public static readonly string TerrainFragmentShader = @"#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;
in vec2 vTexCoord;
in float vHeight;

uniform sampler2D u_splatMap;
uniform sampler2D u_texGrass;
uniform sampler2D u_texRock;
uniform sampler2D u_texSand;
uniform sampler2D u_texSnow;
uniform vec3 uLightDir;
uniform vec3 uLightColor;
uniform float u_texScale;

out vec4 FragColor;

void main()
{
    vec4 splat = texture(u_splatMap, vTexCoord);
    vec2 tiledUV = vWorldPos.xz * u_texScale;

    vec3 grass = texture(u_texGrass, tiledUV).rgb;
    vec3 rock = texture(u_texRock, tiledUV).rgb;
    vec3 sand = texture(u_texSand, tiledUV).rgb;
    vec3 snow = texture(u_texSnow, tiledUV).rgb;

    vec3 albedo = grass * splat.r + rock * splat.g + sand * splat.b + snow * splat.a;

    vec3 N = normalize(vNormal);
    vec3 L = normalize(-uLightDir);
    float NdotL = max(dot(N, L), 0.0);
    vec3 lighting = vec3(0.2) + uLightColor * NdotL;

    FragColor = vec4(albedo * lighting, 1.0);
}";

    public static readonly string WaterVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec2 aTexCoord;

uniform mat4 uModel;
uniform mat4 uView;
uniform mat4 uProj;
uniform float uTime;
uniform float u_waveHeight;
uniform float u_waveFrequency;

out vec3 vWorldPos;
out vec3 vNormal;
out vec2 vTexCoord;
out float vWaveHeight;

void main()
{
    vec3 pos = aPosition;
    // Gerstner-like wave displacement
    float wave1 = sin(pos.x * u_waveFrequency + uTime * 1.5) * u_waveHeight;
    float wave2 = sin(pos.z * u_waveFrequency * 0.7 + uTime * 1.2) * u_waveHeight * 0.6;
    float wave3 = sin((pos.x + pos.z) * u_waveFrequency * 0.5 + uTime * 0.8) * u_waveHeight * 0.3;
    pos.y += wave1 + wave2 + wave3;
    vWaveHeight = wave1 + wave2 + wave3;

    // Recalculate normal from wave derivatives
    float dx = cos(pos.x * u_waveFrequency + uTime * 1.5) * u_waveHeight * u_waveFrequency;
    float dz = cos(pos.z * u_waveFrequency * 0.7 + uTime * 1.2) * u_waveHeight * 0.6 * u_waveFrequency * 0.7;
    vNormal = normalize(vec3(-dx, 1.0, -dz));

    vec4 worldPos = uModel * vec4(pos, 1.0);
    vWorldPos = worldPos.xyz;
    vTexCoord = aTexCoord;
    gl_Position = uProj * uView * worldPos;
}";

    public static readonly string WaterFragmentShader = @"#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;
in vec2 vTexCoord;
in float vWaveHeight;

uniform vec3 uCameraPos;
uniform vec3 uLightDir;
uniform vec3 uLightColor;
uniform float uTime;
uniform vec4 u_shallowColor;
uniform vec4 u_deepColor;
uniform float u_fresnelPower;
uniform sampler2D u_normalMap1;
uniform sampler2D u_normalMap2;

out vec4 FragColor;

void main()
{
    // Scrolling normal maps for detail
    vec2 uv1 = vWorldPos.xz * 0.05 + vec2(uTime * 0.02, uTime * 0.01);
    vec2 uv2 = vWorldPos.xz * 0.08 + vec2(-uTime * 0.015, uTime * 0.025);
    vec3 N = normalize(vNormal);

    // Water color based on depth (wave height as proxy)
    float depthFactor = clamp(vWaveHeight * 2.0 + 0.5, 0.0, 1.0);
    vec4 waterColor = mix(u_deepColor, u_shallowColor, depthFactor);

    // Fresnel
    vec3 V = normalize(uCameraPos - vWorldPos);
    float fresnel = pow(1.0 - max(dot(N, V), 0.0), u_fresnelPower);
    vec3 skyColor = vec3(0.4, 0.6, 0.9);
    vec3 reflectColor = mix(waterColor.rgb, skyColor, fresnel * 0.6);

    // Specular highlight (sun reflection)
    vec3 L = normalize(-uLightDir);
    vec3 H = normalize(V + L);
    float spec = pow(max(dot(N, H), 0.0), 256.0);
    vec3 specular = uLightColor * spec * 0.8;

    // Foam at wave peaks
    float foam = smoothstep(0.3, 0.5, vWaveHeight / max(0.01, length(vec2(1.0)))) * 0.4;

    vec3 finalColor = reflectColor + specular + vec3(foam);
    FragColor = vec4(finalColor, waterColor.a);
}";

    public static readonly string ParticleVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;
layout(location = 1) in vec2 aTexCoord;
layout(location = 2) in vec4 aColor;
layout(location = 3) in float aSize;

uniform mat4 uView;
uniform mat4 uProj;

out vec2 vTexCoord;
out vec4 vColor;

void main()
{
    vTexCoord = aTexCoord;
    vColor = aColor;

    // Billboard: extract camera right/up from view matrix
    vec3 camRight = vec3(uView[0][0], uView[1][0], uView[2][0]);
    vec3 camUp = vec3(uView[0][1], uView[1][1], uView[2][1]);

    vec3 billboard = aPosition
        + camRight * (aTexCoord.x - 0.5) * aSize
        + camUp * (aTexCoord.y - 0.5) * aSize;

    gl_Position = uProj * uView * vec4(billboard, 1.0);
}";

    public static readonly string ParticleFragmentShader = @"#version 330 core
in vec2 vTexCoord;
in vec4 vColor;

uniform sampler2D u_particleTex;
uniform int u_hasTexture;

out vec4 FragColor;

void main()
{
    vec4 texColor = u_hasTexture == 1 ? texture(u_particleTex, vTexCoord) : vec4(1.0);
    FragColor = texColor * vColor;
    if (FragColor.a < 0.01) discard;
}";

    public static readonly string SkyboxVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;

uniform mat4 uView;
uniform mat4 uProj;

out vec3 vTexCoord;

void main()
{
    vTexCoord = aPosition;
    mat4 viewNoTranslation = mat4(mat3(uView));
    vec4 pos = uProj * viewNoTranslation * vec4(aPosition, 1.0);
    gl_Position = pos.xyww;
}";

    public static readonly string SkyboxFragmentShader = @"#version 330 core
in vec3 vTexCoord;

uniform samplerCube u_skyboxTex;
uniform int u_hasSkyboxTex;
uniform vec4 u_skyColorTop;
uniform vec4 u_skyColorBottom;

out vec4 FragColor;

void main()
{
    if (u_hasSkyboxTex == 1)
    {
        FragColor = texture(u_skyboxTex, vTexCoord);
    }
    else
    {
        float t = clamp(vTexCoord.y * 0.5 + 0.5, 0.0, 1.0);
        FragColor = mix(u_skyColorBottom, u_skyColorTop, t);
    }
}";

    public static readonly string ShadowVertexShader = @"#version 330 core
layout(location = 0) in vec3 aPosition;

uniform mat4 uLightSpaceMatrix;
uniform mat4 uModel;

void main()
{
    gl_Position = uLightSpaceMatrix * uModel * vec4(aPosition, 1.0);
}";

    public static readonly string ShadowFragmentShader = @"#version 330 core
void main()
{
    // Depth written automatically
}";

    public static readonly string UIVertexShader = @"#version 330 core
layout(location = 0) in vec2 aPosition;
layout(location = 1) in vec2 aTexCoord;
layout(location = 2) in vec4 aColor;

uniform mat4 uProjection;

out vec2 vTexCoord;
out vec4 vColor;

void main()
{
    vTexCoord = aTexCoord;
    vColor = aColor;
    gl_Position = uProjection * vec4(aPosition, 0.0, 1.0);
}";

    public static readonly string UIFragmentShader = @"#version 330 core
in vec2 vTexCoord;
in vec4 vColor;

uniform sampler2D u_texture;
uniform int u_hasTexture;

out vec4 FragColor;

void main()
{
    if (u_hasTexture == 1)
        FragColor = texture(u_texture, vTexCoord) * vColor;
    else
        FragColor = vColor;
}";

    // ─── Shader Presets ───

    public static class Presets
    {
        public static void ApplyDefaultLighting(Shader shader, Vector3 lightDir, Vector3 lightColor, Vector3 ambient)
        {
            shader.SetUniform("uLightDir", lightDir);
            shader.SetUniform("uLightColor", lightColor);
            shader.SetUniform("uAmbient", ambient);
        }

        public static void ApplyCamera(Shader shader, Matrix4x4 view, Matrix4x4 proj, Vector3 cameraPos)
        {
            shader.SetUniform("uView", view);
            shader.SetUniform("uProj", proj);
            shader.SetUniform("uCameraPos", cameraPos);
        }

        public static void ApplyWaterDefaults(Shader shader, float time)
        {
            shader.SetUniform("uTime", time);
            shader.SetUniform("u_waveHeight", 0.5f);
            shader.SetUniform("u_waveFrequency", 0.3f);
            shader.SetUniform("u_shallowColor", new Vector4(0.1f, 0.5f, 0.6f, 0.85f));
            shader.SetUniform("u_deepColor", new Vector4(0.02f, 0.1f, 0.25f, 0.95f));
            shader.SetUniform("u_fresnelPower", 3.0f);
        }
    }

    public IReadOnlyCollection<string> ShaderNames => _sources.Keys;

    public void Dispose()
    {
        _watcher?.Dispose();
        foreach (var shader in _shaders.Values)
            shader.Dispose();
        _shaders.Clear();
    }
}

// ─────────────────────────────────────────────────
// Shader from pre-compiled program handle
// ─────────────────────────────────────────────────

/// <summary>Shader wrapper created from an already-linked GL program.</summary>
public class ShaderFromProgram : Shader
{
    public ShaderFromProgram(GL gl, uint programHandle)
        : base(gl, programHandle)
    {
    }
}
