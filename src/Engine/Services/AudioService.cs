using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Silk.NET.OpenAL;
using System.Numerics;

namespace Engine.Services;

public class AudioService : IDisposable
{
    private AL _al;
    private ALContext _alc;
    private unsafe Device* _device;
    private unsafe Context* _context;

    private Dictionary<string, uint> _buffers = new();
    private List<uint> _sources = new();

    public AudioService()
    {
        try
        {
            _al = AL.GetApi();
            _alc = ALContext.GetApi();

            unsafe
            {
                _device = _alc.OpenDevice("");
                if (_device == null) throw new Exception("Could not open audio device.");

                _context = _alc.CreateContext(_device, null);
                _alc.MakeContextCurrent(_context);
            }

            CheckError("Init");
            Console.WriteLine("[Audio] OpenAL Initialized.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Audio] FAILED to initialize OpenAL: {ex.Message}");
            Console.WriteLine("[Audio] Continuing in SILENT MODE.");
            _al = null!; // Mark as unavailable
        }
    }

    public void LoadSound(string name, string filePath)
    {
        if (_al == null) return;
        if (!File.Exists(filePath))
        {
            Console.WriteLine($"[Audio] Warning: Sound file not found: {filePath}");
            return;
        }

        uint buffer = _al.GenBuffer();
        
        // Simple WAV Loader (PCM only)
        byte[] data = File.ReadAllBytes(filePath);
        
        // Very basic WAV header skip (assumes 44.1kHz 16-bit stereo/mono)
        // In a real engine, you'd parse the 'fmt ' and 'data' chunks.
        // For this demo, we'll assume standard format.
        
        // Find 'data' chunk
        int dataOffset = 0;
        for (int i = 0; i < data.Length - 4; i++)
        {
            if (data[i] == 'd' && data[i+1] == 'a' && data[i+2] == 't' && data[i+3] == 'a')
            {
                dataOffset = i + 8;
                break;
            }
        }

        if (dataOffset == 0) return;

        int size = data.Length - dataOffset;
        short channels = BitConverter.ToInt16(data, 22);
        int sampleRate = BitConverter.ToInt32(data, 24);
        short bitsPerSample = BitConverter.ToInt16(data, 34);

        BufferFormat format = BufferFormat.Mono16;
        if (channels == 2)
            format = bitsPerSample == 8 ? BufferFormat.Stereo8 : BufferFormat.Stereo16;
        else
            format = bitsPerSample == 8 ? BufferFormat.Mono8 : BufferFormat.Mono16;

        unsafe
        {
            fixed (byte* ptr = &data[dataOffset])
            {
                _al.BufferData(buffer, format, ptr, size, sampleRate);
            }
        }

        _buffers[name] = buffer;
        CheckError($"Load {name}");
        Console.WriteLine($"[Audio] Loaded {name} ({sampleRate}Hz, {bitsPerSample}-bit)");
    }

    /// <summary>Load raw PCM data directly into an OpenAL buffer (no WAV file needed).</summary>
    public void LoadSoundFromBuffer(string name, byte[] pcmData, int sampleRate, int channels = 1, int bitsPerSample = 16)
    {
        if (_al == null) return;
        if (_buffers.ContainsKey(name)) return; // Already loaded

        uint buffer = _al.GenBuffer();
        BufferFormat format = (channels == 2)
            ? (bitsPerSample == 8 ? BufferFormat.Stereo8 : BufferFormat.Stereo16)
            : (bitsPerSample == 8 ? BufferFormat.Mono8 : BufferFormat.Mono16);

        unsafe
        {
            fixed (byte* ptr = pcmData)
            {
                _al.BufferData(buffer, format, ptr, pcmData.Length, sampleRate);
            }
        }

        _buffers[name] = buffer;
        CheckError($"LoadBuffer {name}");
    }

    public void PlaySound(string name, float volume = 1.0f, float pitch = 1.0f, Vector3? position = null)
    {
        if (_al == null) return;
        if (!_buffers.TryGetValue(name, out uint buffer)) return;

        uint source = _al.GenSource();
        _al.SetSourceProperty(source, SourceInteger.Buffer, buffer);
        _al.SetSourceProperty(source, SourceFloat.Gain, volume);
        _al.SetSourceProperty(source, SourceFloat.Pitch, pitch);
        
        if (position.HasValue)
        {
            _al.SetSourceProperty(source, SourceVector3.Position, position.Value.X, position.Value.Y, position.Value.Z);
        }
        
        _al.SourcePlay(source);
        _sources.Add(source);
        
        CleanupSources();
    }

    public void PlayLooping(string name, float volume = 1.0f)
    {
        if (_al == null) return;
        if (!_buffers.TryGetValue(name, out uint buffer)) return;

        uint source = _al.GenSource();
        _al.SetSourceProperty(source, SourceInteger.Buffer, buffer);
        _al.SetSourceProperty(source, SourceFloat.Gain, volume);
        _al.SetSourceProperty(source, SourceBoolean.Looping, true);
        
        _al.SourcePlay(source);
        _sources.Add(source);
    }

    public void StopSound(string name)
    {
        if (_al == null) return;
        // This is a simplified version; in a real engine, you'd map names to active sources.
        // For now, we'll stop all sources using this buffer.
        if (!_buffers.TryGetValue(name, out uint buffer)) return;

        foreach (var source in _sources)
        {
            _al.GetSourceProperty(source, GetSourceInteger.Buffer, out int b);
            if ((uint)b == buffer)
            {
                _al.SourceStop(source);
            }
        }
    }

    public void SetListenerPosition(Vector3 pos, Vector3 forward, Vector3 up)
    {
        if (_al == null) return;
        _al.SetListenerProperty(ListenerVector3.Position, pos.X, pos.Y, pos.Z);
        float[] orientation = { forward.X, forward.Y, forward.Z, up.X, up.Y, up.Z };
        unsafe {
            fixed (float* p = orientation) {
                _al.SetListenerProperty(ListenerFloatArray.Orientation, p);
            }
        }
    }

    private void CleanupSources()
    {
        if (_sources.Count > 30)
        {
            _sources.RemoveAll(s => {
                _al.GetSourceProperty(s, GetSourceInteger.SourceState, out int state);
                if (state == (int)SourceState.Stopped)
                {
                    _al.DeleteSource(s);
                    return true;
                }
                return false;
            });
        }
    }

    private void CheckError(string step)
    {
        var error = _al.GetError();
        if (error != AudioError.NoError)
        {
            Console.WriteLine($"[Audio] AL Error at {step}: {error}");
        }
    }

    public void Dispose()
    {
        if (_al == null) return;
        foreach (var source in _sources) _al.DeleteSource(source);
        foreach (var buffer in _buffers.Values) _al.DeleteBuffer(buffer);

        unsafe
        {
            _alc.MakeContextCurrent(null);
            _alc.DestroyContext(_context);
            _alc.CloseDevice(_device);
        }
    }
}
