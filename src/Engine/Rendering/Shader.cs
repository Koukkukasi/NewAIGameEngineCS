using Silk.NET.OpenGL;

namespace Engine.Rendering;

public class Shader : IDisposable
{
    private uint _handle;
    private GL _gl;
    private int _logCounter = 0;

    /// <summary>Create shader from pre-compiled program handle (used by ShaderLibrary).</summary>
    public Shader(GL gl, uint programHandle)
    {
        _gl = gl;
        _handle = programHandle;
    }

    public Shader(GL gl, string vertexPath, string fragmentPath)
    {
        _gl = gl;

        string vertexSource = File.ReadAllText(vertexPath);
        string fragmentSource = File.ReadAllText(fragmentPath);


        uint vertex = LoadShader(ShaderType.VertexShader, vertexSource);
        uint fragment = LoadShader(ShaderType.FragmentShader, fragmentSource);

        _handle = _gl.CreateProgram();
        _gl.AttachShader(_handle, vertex);
        _gl.AttachShader(_handle, fragment);
        _gl.LinkProgram(_handle);

        _gl.GetProgram(_handle, GLEnum.LinkStatus, out var status);
        if (status == 0)
        {
            string infoLog = _gl.GetProgramInfoLog(_handle);
            throw new Exception($"Program linking failed: {infoLog}");
        }


        _gl.DetachShader(_handle, vertex);
        _gl.DetachShader(_handle, fragment);
        _gl.DeleteShader(vertex);
        _gl.DeleteShader(fragment);
    }

    private uint LoadShader(ShaderType type, string source)
    {
        uint handle = _gl.CreateShader(type);
        _gl.ShaderSource(handle, source);
        _gl.CompileShader(handle);

        _gl.GetShader(handle, ShaderParameterName.CompileStatus, out var compileStatus);
        if (compileStatus == 0)
        {
            string infoLog = _gl.GetShaderInfoLog(handle);
            Console.WriteLine($"[SHADER ERROR] {type} compilation FAILED: {infoLog}");
            Console.WriteLine($"[SHADER ERROR] Source length: {source.Length} chars, first 50: {source[..Math.Min(50, source.Length)]}");
        }
        else
        {
            string infoLog = _gl.GetShaderInfoLog(handle);
            if (!string.IsNullOrWhiteSpace(infoLog))
                Console.WriteLine($"[SHADER WARN] {type}: {infoLog}");
        }

        return handle;
    }

    public void Use()
    {
        _gl.UseProgram(_handle);
    }

    public void SetUniform(string name, int value)
    {
        int location = _gl.GetUniformLocation(_handle, name);
        if (location == -1) return;
        _gl.Uniform1(location, value);
    }

    public void SetUniform(string name, float value)
    {
        int location = _gl.GetUniformLocation(_handle, name);
        if (location == -1) return;
        _gl.Uniform1(location, value);
    }

    public unsafe void SetUniform(string name, System.Numerics.Matrix4x4 value)
    {
        int location = _gl.GetUniformLocation(_handle, name);
        if (location == -1) return;
        
        // Detailed log for uProj to catch the "Identity" or "Broken" matrix state
        // Matrix upload logic

        unsafe
        {
            _gl.UniformMatrix4(location, 1, false, (float*)&value);
        }
    }

    public void SetUniform(string name, System.Numerics.Vector3 value)
    {
        int location = _gl.GetUniformLocation(_handle, name);
        _gl.Uniform3(location, value.X, value.Y, value.Z);
    }

    public void SetUniform(string name, System.Numerics.Quaternion value)
    {
        int location = _gl.GetUniformLocation(_handle, name);
        _gl.Uniform4(location, value.X, value.Y, value.Z, value.W);
    }

    public void SetUniform(string name, System.Numerics.Vector4 value)
    {
        int location = _gl.GetUniformLocation(_handle, name);
        if (location == -1) return;
        _gl.Uniform4(location, value.X, value.Y, value.Z, value.W);
    }


    public void Dispose()
    {
        _gl.DeleteProgram(_handle);
    }
}
