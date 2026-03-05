using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;

namespace Engine.Rendering;

/// <summary>
/// GPU Instancing system for efficient rendering of many identical meshes.
/// Dramatically reduces draw calls by batching hundreds/thousands of entities.
/// </summary>
public class GPUInstancing : IDisposable
{
    private readonly GL _gl;
    
    /// <summary>
    /// Per-instance data sent to GPU (must match shader layout).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct InstanceData
    {
        public Matrix4x4 ModelMatrix;   // 64 bytes - transformation
        public Vector4 Color;            // 16 bytes - tint color
        public Vector4 CustomData;       // 16 bytes - user-defined (health, team ID, etc.)
        // Total: 96 bytes per instance
    }
    
    /// <summary>
    /// A batch of instances sharing the same mesh.
    /// </summary>
    public class InstanceBatch
    {
        public string MeshId { get; }
        public uint VAO { get; set; }
        public uint InstanceVBO { get; set; }
        public int IndexCount { get; set; }
        public List<InstanceData> Instances { get; } = new();
        public int MaxInstances { get; set; } = 10000;
        public bool IsDirty { get; set; } = true;
        
        public InstanceBatch(string meshId) => MeshId = meshId;
    }
    
    private readonly Dictionary<string, InstanceBatch> _batches = new();
    private uint _instancedShader;
    
    // Stats
    public int TotalInstances { get; private set; }
    public int TotalBatches => _batches.Count;
    public int DrawCallsSaved { get; private set; }
    
    private bool _initialized;
    
    public GPUInstancing(GL gl)
    {
        _gl = gl;
    }
    
    /// <summary>
    /// Initialize instancing system and shader.
    /// </summary>
    public void Initialize()
    {
        CreateInstancedShader();
        _initialized = true;
        Console.WriteLine("[GPUInstancing] Initialized instanced rendering system");
    }
    
    private void CreateInstancedShader()
    {
        string vertSource = @"
            #version 330 core
            layout (location = 0) in vec3 aPos;
            layout (location = 1) in vec3 aNormal;
            layout (location = 2) in vec2 aTexCoords;
            
            // Per-instance data (locations 3-6 for 4x4 matrix, 7 for color, 8 for custom)
            layout (location = 3) in mat4 aModelMatrix;
            layout (location = 7) in vec4 aColor;
            layout (location = 8) in vec4 aCustomData;
            
            out vec3 FragPos;
            out vec3 Normal;
            out vec2 TexCoords;
            out vec4 InstanceColor;
            out vec4 CustomData;
            
            uniform mat4 view;
            uniform mat4 projection;
            
            void main() {
                FragPos = vec3(aModelMatrix * vec4(aPos, 1.0));
                Normal = mat3(transpose(inverse(aModelMatrix))) * aNormal;
                TexCoords = aTexCoords;
                InstanceColor = aColor;
                CustomData = aCustomData;
                gl_Position = projection * view * vec4(FragPos, 1.0);
            }";
        
        string fragSource = @"
            #version 330 core
            in vec3 FragPos;
            in vec3 Normal;
            in vec2 TexCoords;
            in vec4 InstanceColor;
            in vec4 CustomData;
            
            out vec4 FragColor;
            
            uniform vec3 lightDir;
            uniform vec3 lightColor;
            uniform vec3 ambientColor;
            uniform sampler2D diffuseTexture;
            uniform bool useTexture;
            
            void main() {
                vec3 norm = normalize(Normal);
                vec3 viewDir = normalize(-FragPos); // Approximation
                
                // V25: Master Grade Lighting (GPU Instanced)
                float diff = max(dot(norm, -lightDir), 0.0);
                vec3 diffuse = diff * lightColor * 1.8;
                vec3 ambient = ambientColor * 0.8;
                
                // Rim light for geometry pop
                float rim = 1.0 - max(dot(viewDir, norm), 0.0);
                rim = pow(rim, 3.0);
                vec3 rimLight = vec3(0.6, 0.8, 1.0) * rim * 0.4;
                
                // Sample texture or use instance color
                vec3 baseColor;
                if (useTexture)
                    baseColor = texture(diffuseTexture, TexCoords).rgb * InstanceColor.rgb;
                else
                    baseColor = InstanceColor.rgb;
                
                vec3 result = (ambient + diffuse) * baseColor + rimLight;
                
                // V25: Saturation & Vibrancy Boost
                float luma = dot(result, vec3(0.299, 0.587, 0.114));
                result = mix(vec3(luma), result, 1.6); // 60% boost
                result *= 1.15; // Brightness pop
                
                FragColor = vec4(result, InstanceColor.a);
            }";
        
        uint vert = _gl.CreateShader(ShaderType.VertexShader);
        _gl.ShaderSource(vert, vertSource);
        _gl.CompileShader(vert);
        
        uint frag = _gl.CreateShader(ShaderType.FragmentShader);
        _gl.ShaderSource(frag, fragSource);
        _gl.CompileShader(frag);
        
        _instancedShader = _gl.CreateProgram();
        _gl.AttachShader(_instancedShader, vert);
        _gl.AttachShader(_instancedShader, frag);
        _gl.LinkProgram(_instancedShader);
        
        _gl.DeleteShader(vert);
        _gl.DeleteShader(frag);
    }
    
    /// <summary>
    /// Register a mesh for instanced rendering.
    /// </summary>
    public InstanceBatch GetOrCreateBatch(string meshId, uint existingVao, int indexCount)
    {
        if (!_batches.TryGetValue(meshId, out var batch))
        {
            batch = new InstanceBatch(meshId)
            {
                VAO = existingVao,
                IndexCount = indexCount
            };
            
            // Create instance VBO
            batch.InstanceVBO = _gl.GenBuffer();
            SetupInstanceAttributes(batch);
            
            _batches[meshId] = batch;
        }
        return batch;
    }
    
    private unsafe void SetupInstanceAttributes(InstanceBatch batch)
    {
        _gl.BindVertexArray(batch.VAO);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.InstanceVBO);
        
        int stride = sizeof(InstanceData);
        
        // Model matrix (4x vec4 = 16 floats = locations 3-6)
        for (int i = 0; i < 4; i++)
        {
            uint loc = (uint)(3 + i);
            _gl.EnableVertexAttribArray(loc);
            _gl.VertexAttribPointer(loc, 4, VertexAttribPointerType.Float, false, 
                (uint)stride, (void*)(i * 16)); // Each row is 16 bytes
            _gl.VertexAttribDivisor(loc, 1); // 1 = per instance
        }
        
        // Color (location 7)
        _gl.EnableVertexAttribArray(7);
        _gl.VertexAttribPointer(7, 4, VertexAttribPointerType.Float, false, 
            (uint)stride, (void*)64); // After 4x4 matrix
        _gl.VertexAttribDivisor(7, 1);
        
        // Custom data (location 8)
        _gl.EnableVertexAttribArray(8);
        _gl.VertexAttribPointer(8, 4, VertexAttribPointerType.Float, false, 
            (uint)stride, (void*)80); // After matrix + color
        _gl.VertexAttribDivisor(8, 1);
        
        _gl.BindVertexArray(0);
    }
    
    /// <summary>
    /// Add an instance to a batch.
    /// </summary>
    public void AddInstance(string meshId, Matrix4x4 transform, Vector4 color, Vector4 customData = default)
    {
        if (!_batches.TryGetValue(meshId, out var batch))
            return;
        
        if (batch.Instances.Count < batch.MaxInstances)
        {
            batch.Instances.Add(new InstanceData
            {
                ModelMatrix = transform,
                Color = color,
                CustomData = customData
            });
            batch.IsDirty = true;
        }
    }
    
    /// <summary>
    /// Clear all instances (call at start of frame).
    /// </summary>
    public void ClearInstances()
    {
        foreach (var batch in _batches.Values)
        {
            batch.Instances.Clear();
            batch.IsDirty = true;
        }
        TotalInstances = 0;
        DrawCallsSaved = 0;
    }
    
    /// <summary>
    /// Upload instance data to GPU and render all batches.
    /// </summary>
    public unsafe void Render(Matrix4x4 view, Matrix4x4 projection, Vector3 lightDir, Vector3 lightColor, Vector3 ambientColor)
    {
        if (!_initialized) return;
        
        _gl.UseProgram(_instancedShader);
        
        // Set uniforms
        _gl.UniformMatrix4(_gl.GetUniformLocation(_instancedShader, "view"), 1, false, (float*)&view);
        _gl.UniformMatrix4(_gl.GetUniformLocation(_instancedShader, "projection"), 1, false, (float*)&projection);
        _gl.Uniform3(_gl.GetUniformLocation(_instancedShader, "lightDir"), lightDir.X, lightDir.Y, lightDir.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_instancedShader, "lightColor"), lightColor.X, lightColor.Y, lightColor.Z);
        _gl.Uniform3(_gl.GetUniformLocation(_instancedShader, "ambientColor"), ambientColor.X, ambientColor.Y, ambientColor.Z);
        _gl.Uniform1(_gl.GetUniformLocation(_instancedShader, "useTexture"), 0);
        
        int totalDrawCalls = 0;
        TotalInstances = 0;
        
        foreach (var batch in _batches.Values)
        {
            if (batch.Instances.Count == 0)
                continue;
            
            // Upload instance data if dirty
            if (batch.IsDirty)
            {
                _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.InstanceVBO);
                var data = batch.Instances.ToArray();
                fixed (InstanceData* ptr = data)
                {
                    _gl.BufferData(BufferTargetARB.ArrayBuffer, 
                        (nuint)(data.Length * sizeof(InstanceData)), 
                        ptr, BufferUsageARB.DynamicDraw);
                }
                batch.IsDirty = false;
            }
            
            // Draw instanced
            _gl.BindVertexArray(batch.VAO);
            _gl.DrawElementsInstanced(PrimitiveType.Triangles, (uint)batch.IndexCount, 
                DrawElementsType.UnsignedInt, (void*)0, (uint)batch.Instances.Count);
            
            TotalInstances += batch.Instances.Count;
            totalDrawCalls++;
        }
        
        // Calculate draw calls saved
        DrawCallsSaved = TotalInstances - totalDrawCalls;
        
        _gl.BindVertexArray(0);
    }
    
    /// <summary>
    /// Get shader program for custom rendering integration.
    /// </summary>
    public uint GetShaderProgram() => _instancedShader;
    
    public void Dispose()
    {
        if (!_initialized) return;
        
        foreach (var batch in _batches.Values)
        {
            _gl.DeleteBuffer(batch.InstanceVBO);
        }
        _gl.DeleteProgram(_instancedShader);
        
        _batches.Clear();
        _initialized = false;
    }
}
