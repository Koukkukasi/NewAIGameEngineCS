// ═══════════════════════════════════════════════════════════════
// Audio Engine — Phase 42
// Spatial 3D audio using OpenAL with sound pooling and mixing
// ═══════════════════════════════════════════════════════════════

using System.Numerics;
using System.Collections.Concurrent;

namespace Engine.Services;

// ─────────────────────────────────────────────────
// Audio Clip
// ─────────────────────────────────────────────────

public class AudioClip
{
    public string Name { get; set; } = "";
    public string FilePath { get; set; } = "";
    public uint BufferId { get; set; } = 0;      // OpenAL buffer
    public float Duration { get; set; } = 0f;
    public int SampleRate { get; set; } = 44100;
    public int Channels { get; set; } = 1;
    public bool IsLoaded => BufferId != 0;
}

// ─────────────────────────────────────────────────
// Audio Source (pooled)
// ─────────────────────────────────────────────────

public class AudioSourceInstance
{
    public uint SourceId { get; set; } = 0;
    public AudioClip? Clip { get; set; }
    public bool IsPlaying { get; set; }
    public bool IsLooping { get; set; }
    public float Volume { get; set; } = 1f;
    public float Pitch { get; set; } = 1f;
    public bool Is3D { get; set; } = true;
    public Vector3 Position { get; set; }
    public float MinDistance { get; set; } = 5f;
    public float MaxDistance { get; set; } = 500f;
    public float Priority { get; set; } = 1f;     // Higher = more important
    public AudioChannel Channel { get; set; } = AudioChannel.SFX;
}

public enum AudioChannel { Master, SFX, Music, Ambient, Voice, UI }

// ─────────────────────────────────────────────────
// Audio Mixer
// ─────────────────────────────────────────────────

public class AudioMixer
{
    private readonly Dictionary<AudioChannel, float> _channelVolumes = new()
    {
        [AudioChannel.Master] = 1f,
        [AudioChannel.SFX] = 0.8f,
        [AudioChannel.Music] = 0.5f,
        [AudioChannel.Ambient] = 0.6f,
        [AudioChannel.Voice] = 1f,
        [AudioChannel.UI] = 0.7f,
    };

    private readonly Dictionary<AudioChannel, bool> _channelMuted = new()
    {
        [AudioChannel.Master] = false,
        [AudioChannel.SFX] = false,
        [AudioChannel.Music] = false,
        [AudioChannel.Ambient] = false,
        [AudioChannel.Voice] = false,
        [AudioChannel.UI] = false,
    };

    public float GetVolume(AudioChannel channel)
    {
        float master = _channelMuted[AudioChannel.Master] ? 0f : _channelVolumes[AudioChannel.Master];
        if (channel == AudioChannel.Master) return master;
        float ch = _channelMuted[channel] ? 0f : _channelVolumes[channel];
        return master * ch;
    }

    public void SetVolume(AudioChannel channel, float volume)
    {
        _channelVolumes[channel] = Math.Clamp(volume, 0f, 1f);
    }

    public void SetMuted(AudioChannel channel, bool muted)
    {
        _channelMuted[channel] = muted;
    }

    public bool IsMuted(AudioChannel channel) => _channelMuted[channel];
}

// ─────────────────────────────────────────────────
// Audio Engine
// ─────────────────────────────────────────────────

public class AudioEngine : IDisposable
{
    private readonly ConcurrentDictionary<string, AudioClip> _clipCache = new();
    private readonly AudioSourceInstance[] _sources;
    private readonly AudioMixer _mixer = new();
    private Vector3 _listenerPosition;
    private Vector3 _listenerForward = -Vector3.UnitZ;
    private Vector3 _listenerUp = Vector3.UnitY;
    private bool _initialized = false;

    public const int MaxSources = 32;
    public AudioMixer Mixer => _mixer;
    public int ActiveSources => _sources.Count(s => s.IsPlaying);

    public static AudioEngine Instance { get; } = new();

    public AudioEngine()
    {
        _sources = new AudioSourceInstance[MaxSources];
        for (int i = 0; i < MaxSources; i++)
            _sources[i] = new AudioSourceInstance();
    }

    public void Initialize()
    {
        // OpenAL device/context creation would go here
        // Using Silk.NET.OpenAL when device is available
        _initialized = true;
        Console.WriteLine($"[AUDIO] Engine initialized — {MaxSources} source pool");
    }

    // ─── Clip Management ───

    public AudioClip? LoadClip(string name, string filePath)
    {
        if (_clipCache.TryGetValue(name, out var cached)) return cached;

        var clip = new AudioClip { Name = name, FilePath = filePath };

        // WAV loading would go here using Silk.NET.OpenAL
        // For now, register the clip metadata
        if (System.IO.File.Exists(filePath))
        {
            var info = new System.IO.FileInfo(filePath);
            clip.SampleRate = 44100;
            clip.Channels = 1;
            clip.Duration = info.Length / (float)(clip.SampleRate * 2); // Rough estimate
        }

        _clipCache[name] = clip;
        return clip;
    }

    public AudioClip? GetClip(string name)
    {
        return _clipCache.TryGetValue(name, out var clip) ? clip : null;
    }

    // ─── Playback ───

    public AudioSourceInstance? Play(string clipName, Vector3 position, AudioChannel channel = AudioChannel.SFX,
        float volume = 1f, float pitch = 1f, bool loop = false, bool is3D = true)
    {
        var clip = GetClip(clipName);
        if (clip == null) return null;

        var source = AcquireSource();
        if (source == null) return null;

        source.Clip = clip;
        source.Position = position;
        source.Volume = volume;
        source.Pitch = pitch;
        source.IsLooping = loop;
        source.Is3D = is3D;
        source.Channel = channel;
        source.IsPlaying = true;

        // OpenAL: alSourcePlay(source.SourceId) would go here
        return source;
    }

    public AudioSourceInstance? PlayMusic(string clipName, float volume = 0.5f)
    {
        return Play(clipName, Vector3.Zero, AudioChannel.Music, volume, 1f, loop: true, is3D: false);
    }

    public AudioSourceInstance? PlayAmbient(string clipName, Vector3 position, float volume = 0.6f)
    {
        return Play(clipName, position, AudioChannel.Ambient, volume, 1f, loop: true, is3D: true);
    }

    public AudioSourceInstance? PlayUI(string clipName, float volume = 0.7f)
    {
        return Play(clipName, Vector3.Zero, AudioChannel.UI, volume, 1f, loop: false, is3D: false);
    }

    // ─── Listener ───

    public void SetListener(Vector3 position, Vector3 forward, Vector3 up)
    {
        _listenerPosition = position;
        _listenerForward = forward;
        _listenerUp = up;
        // OpenAL: alListener3f(AL_POSITION, ...) + alListenerfv(AL_ORIENTATION, ...) 
    }

    // ─── Update ───

    public void Update(float dt)
    {
        if (!_initialized) return;

        for (int i = 0; i < MaxSources; i++)
        {
            var src = _sources[i];
            if (!src.IsPlaying) continue;

            // Check if finished (non-looping)
            if (!src.IsLooping && src.Clip != null)
            {
                // OpenAL: check AL_SOURCE_STATE
                // For now, use duration estimate
                src.Priority -= dt;
                if (src.Priority <= 0)
                    src.IsPlaying = false;
            }

            // Apply 3D attenuation
            if (src.Is3D)
            {
                float dist = Vector3.Distance(_listenerPosition, src.Position);
                float attenuation = CalculateAttenuation(dist, src.MinDistance, src.MaxDistance);
                float finalVol = src.Volume * attenuation * _mixer.GetVolume(src.Channel);
                // OpenAL: alSourcef(src.SourceId, AL_GAIN, finalVol)
                _ = finalVol; // Suppress unused warning
            }
        }
    }

    private float CalculateAttenuation(float distance, float minDist, float maxDist)
    {
        if (distance <= minDist) return 1f;
        if (distance >= maxDist) return 0f;
        // Inverse distance with linear rolloff
        return 1f - (distance - minDist) / (maxDist - minDist);
    }

    private AudioSourceInstance? AcquireSource()
    {
        // Find free source
        for (int i = 0; i < MaxSources; i++)
            if (!_sources[i].IsPlaying) return _sources[i];

        // Steal lowest priority
        float lowestPri = float.MaxValue;
        int lowestIdx = 0;
        for (int i = 0; i < MaxSources; i++)
        {
            if (_sources[i].Priority < lowestPri)
            {
                lowestPri = _sources[i].Priority;
                lowestIdx = i;
            }
        }

        _sources[lowestIdx].IsPlaying = false;
        return _sources[lowestIdx];
    }

    // ─── Presets ───

    private static readonly Dictionary<string, (float vol, float pitch, float minD, float maxD)> SoundPresets = new()
    {
        ["cannon_fire"] = (1f, 0.7f, 20f, 800f),
        ["cannon_impact"] = (0.9f, 0.8f, 15f, 600f),
        ["engine_idle"] = (0.4f, 1f, 5f, 100f),
        ["engine_move"] = (0.6f, 1.2f, 8f, 150f),
        ["explosion_small"] = (0.85f, 0.9f, 20f, 500f),
        ["explosion_large"] = (1f, 0.6f, 30f, 1000f),
        ["ricochet"] = (0.7f, 1.5f, 10f, 300f),
        ["track_clank"] = (0.3f, 1.1f, 3f, 50f),
        ["ambient_wind"] = (0.3f, 1f, 10f, 200f),
        ["ambient_birds"] = (0.2f, 1f, 5f, 80f),
    };

    public AudioSourceInstance? PlayPreset(string presetName, Vector3 position)
    {
        if (!SoundPresets.TryGetValue(presetName, out var preset)) return null;

        var source = Play(presetName, position, AudioChannel.SFX, preset.vol, preset.pitch);
        if (source != null)
        {
            source.MinDistance = preset.minD;
            source.MaxDistance = preset.maxD;
        }
        return source;
    }

    public void StopAll()
    {
        for (int i = 0; i < MaxSources; i++)
            _sources[i].IsPlaying = false;
    }

    public void Dispose()
    {
        StopAll();
        _clipCache.Clear();
        // OpenAL: alcDestroyContext, alcCloseDevice
    }

    public int ClipCount => _clipCache.Count;
}

// ─────────────────────────────────────────────────
// Audio Source Component — ECS Integration
// ─────────────────────────────────────────────────

public struct AudioSourceComponent
{
    public string ClipName;
    public float Volume;
    public float Pitch;
    public bool Loop;
    public bool Is3D;
    public AudioChannel Channel;
    public float MinDistance;
    public float MaxDistance;

    public AudioSourceComponent(string clip, float volume = 1f, bool loop = false)
    {
        ClipName = clip;
        Volume = volume;
        Pitch = 1f;
        Loop = loop;
        Is3D = true;
        Channel = AudioChannel.SFX;
        MinDistance = 5f;
        MaxDistance = 500f;
    }
}

public struct AudioListenerComponent
{
    public bool IsActive;
    public AudioListenerComponent(bool active = true) { IsActive = active; }
}
