using Silk.NET.OpenGL;
using System;
using System.Runtime.InteropServices;
using System.Numerics;

namespace Engine.Rendering;

public class Mesh : IDisposable
{
    private GL _gl;
    private uint _vao;
    private uint _vbo;
    private uint _ebo;
    private int _indexCount; // Store the correct index count
    public int IndexCount => _indexCount;
    public uint VAO => _vao; // Exposed for GPUInstancing ⚡

    public Mesh(GL gl, Vertex[] vertices, uint[] indices)
    {
        _gl = gl;
        _indexCount = indices.Length; // CRITICAL: Remember how many connections we have

        _vao = _gl.GenVertexArray();
        _gl.BindVertexArray(_vao);

        _vbo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        
        unsafe
        {
            fixed (Vertex* buf = vertices)
            {
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * sizeof(Vertex)), buf, BufferUsageARB.StaticDraw);
            }
        }

        _ebo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        
        unsafe
        {
            fixed (uint* buf = indices)
            {
                _gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(indices.Length * sizeof(uint)), buf, BufferUsageARB.StaticDraw);
            }
        }

        // Vertex Attributes (Position, Normal, TexCoord, Color)
        unsafe 
        {
            uint stride = (uint)sizeof(Vertex);
            
            // 1. Position
            _gl.EnableVertexAttribArray(0);
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);

            // 2. Normal
            _gl.EnableVertexAttribArray(1);
            _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));

            // 3. TexCoord
            _gl.EnableVertexAttribArray(2);
            _gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (void*)(6 * sizeof(float)));

            // 4. Vertex Color (from GLB material)
            _gl.EnableVertexAttribArray(3);
            _gl.VertexAttribPointer(3, 4, VertexAttribPointerType.Float, false, stride, (void*)(8 * sizeof(float)));
            
            // 5. Tangent (for normal mapping TBN matrix)
            _gl.EnableVertexAttribArray(4);
            _gl.VertexAttribPointer(4, 3, VertexAttribPointerType.Float, false, stride, (void*)(12 * sizeof(float)));
        }

        _gl.BindVertexArray(0);
    }

    public void Draw(GL gl)
    {
        gl.BindVertexArray(_vao);
        
        // THE FIX: Use _indexCount (e.g. 6 or 36) instead of Vertices.Length (4 or 8)
        unsafe
        {
            gl.DrawElements(PrimitiveType.Triangles, (uint)_indexCount, DrawElementsType.UnsignedInt, null);
        }
        
        gl.BindVertexArray(0);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}

