using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Arch.Core;
using Shared.Components;

namespace Engine.Replay;

/// <summary>
/// Records and plays back entity state for replay functionality.
/// Binary format: Header → Frames[] → (EntityCount → EntitySnapshots[])
/// Supports recording, playback with time scrubbing, pause, and speed control.
/// </summary>
public class ReplaySystem
{
    // Recording state
    private readonly List<ReplayFrame> _frames = new();
    private float _recordTimer;
    private bool _isRecording;
    
    // Playback state
    private int _playbackFrame;
    private float _playbackTime;
    private bool _isPlaying;
    
    /// <summary>Frames per second for recording snapshots.</summary>
    public float RecordFPS { get; set; } = 20f;
    
    /// <summary>Playback speed multiplier.</summary>
    public float PlaybackSpeed { get; set; } = 1f;
    
    /// <summary>Whether playback is paused.</summary>
    public bool IsPaused { get; set; }
    
    /// <summary>Current recording state.</summary>
    public bool IsRecording => _isRecording;
    
    /// <summary>Current playback state.</summary>
    public bool IsPlaying => _isPlaying;
    
    /// <summary>Number of recorded frames.</summary>
    public int FrameCount => _frames.Count;
    
    /// <summary>Total replay duration in seconds.</summary>
    public float Duration => _frames.Count / RecordFPS;
    
    /// <summary>Current playback position (seconds).</summary>
    public float CurrentTime => _playbackTime;
    
    // ═══════════════════════════════════════════════════
    // RECORDING
    // ═══════════════════════════════════════════════════
    
    public void StartRecording()
    {
        _frames.Clear();
        _isRecording = true;
        _recordTimer = 0f;
        Console.WriteLine("[Replay] Recording started");
    }
    
    public void StopRecording()
    {
        _isRecording = false;
        Console.WriteLine($"[Replay] Recording stopped: {_frames.Count} frames ({Duration:F1}s)");
    }
    
    /// <summary>
    /// Record a snapshot of all entities. Call every frame during gameplay.
    /// </summary>
    public void RecordFrame(World world, float dt)
    {
        if (!_isRecording) return;
        
        _recordTimer += dt;
        if (_recordTimer < 1f / RecordFPS) return;
        _recordTimer -= 1f / RecordFPS;
        
        var frame = new ReplayFrame();
        var query = new QueryDescription().WithAll<Transform>();
        
        world.Query(in query, (Entity entity, ref Transform transform) =>
        {
            var snapshot = new EntitySnapshot
            {
                EntityId = entity.Id,
                Position = transform.Position,
                Rotation = transform.Rotation,
                Scale = transform.Scale
            };
            
            // Capture health if present
            if (world.Has<Health>(entity))
            {
                ref var health = ref world.Get<Health>(entity);
                snapshot.HealthPct = health.Current / MathF.Max(health.Max, 1f);
                snapshot.HasHealth = true;
            }
            
            frame.Snapshots.Add(snapshot);
        });
        
        frame.Timestamp = _frames.Count / RecordFPS;
        _frames.Add(frame);
    }
    
    // ═══════════════════════════════════════════════════
    // PLAYBACK
    // ═══════════════════════════════════════════════════
    
    public void StartPlayback()
    {
        if (_frames.Count == 0) return;
        _isPlaying = true;
        _playbackFrame = 0;
        _playbackTime = 0f;
        IsPaused = false;
        Console.WriteLine($"[Replay] Playback started ({_frames.Count} frames)");
    }
    
    public void StopPlayback()
    {
        _isPlaying = false;
        Console.WriteLine("[Replay] Playback stopped");
    }
    
    /// <summary>
    /// Advance playback and apply entity states. Returns current frame data.
    /// </summary>
    public ReplayFrame? UpdatePlayback(float dt)
    {
        if (!_isPlaying || IsPaused || _frames.Count == 0) 
            return _playbackFrame < _frames.Count ? _frames[_playbackFrame] : null;
        
        _playbackTime += dt * PlaybackSpeed;
        _playbackFrame = (int)(_playbackTime * RecordFPS);
        
        if (_playbackFrame >= _frames.Count)
        {
            _playbackFrame = _frames.Count - 1;
            _isPlaying = false; // Reached end
            return _frames[_playbackFrame];
        }
        
        // Interpolate between frames for smooth playback
        float frameFrac = _playbackTime * RecordFPS - _playbackFrame;
        if (_playbackFrame + 1 < _frames.Count && frameFrac > 0.01f)
        {
            return InterpolateFrames(_frames[_playbackFrame], _frames[_playbackFrame + 1], frameFrac);
        }
        
        return _frames[_playbackFrame];
    }
    
    /// <summary>
    /// Seek to a specific time in the replay.
    /// </summary>
    public void SeekTo(float timeSeconds)
    {
        _playbackTime = MathF.Max(0, MathF.Min(timeSeconds, Duration));
        _playbackFrame = (int)(_playbackTime * RecordFPS);
        _playbackFrame = Math.Clamp(_playbackFrame, 0, _frames.Count - 1);
    }
    
    /// <summary>Jump forward/backward by N seconds.</summary>
    public void Skip(float seconds)
    {
        SeekTo(_playbackTime + seconds);
    }
    
    // ═══════════════════════════════════════════════════
    // SAVE / LOAD
    // ═══════════════════════════════════════════════════
    
    /// <summary>
    /// Save replay to compact binary file.
    /// </summary>
    public void Save(string path)
    {
        using var writer = new BinaryWriter(File.OpenWrite(path));
        
        // Header
        writer.Write("RPLY".ToCharArray()); // Magic
        writer.Write((int)1);               // Version
        writer.Write((float)RecordFPS);
        writer.Write((int)_frames.Count);
        
        // Frames
        foreach (var frame in _frames)
        {
            writer.Write(frame.Timestamp);
            writer.Write((int)frame.Snapshots.Count);
            
            foreach (var snap in frame.Snapshots)
            {
                writer.Write(snap.EntityId);
                writer.Write(snap.Position.X); writer.Write(snap.Position.Y); writer.Write(snap.Position.Z);
                writer.Write(snap.Rotation.X); writer.Write(snap.Rotation.Y);
                writer.Write(snap.Rotation.Z); writer.Write(snap.Rotation.W);
                writer.Write(snap.Scale.X); writer.Write(snap.Scale.Y); writer.Write(snap.Scale.Z);
                writer.Write(snap.HasHealth);
                writer.Write(snap.HealthPct);
            }
        }
        
        Console.WriteLine($"[Replay] Saved {_frames.Count} frames to {path}");
    }
    
    /// <summary>
    /// Load replay from binary file.
    /// </summary>
    public void Load(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        
        var magic = new string(reader.ReadChars(4));
        if (magic != "RPLY") throw new Exception("Invalid replay file");
        
        int version = reader.ReadInt32();
        RecordFPS = reader.ReadSingle();
        int frameCount = reader.ReadInt32();
        
        _frames.Clear();
        for (int f = 0; f < frameCount; f++)
        {
            var frame = new ReplayFrame();
            frame.Timestamp = reader.ReadSingle();
            int snapCount = reader.ReadInt32();
            
            for (int s = 0; s < snapCount; s++)
            {
                var snap = new EntitySnapshot
                {
                    EntityId = reader.ReadInt32(),
                    Position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                    Rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(),
                                             reader.ReadSingle(), reader.ReadSingle()),
                    Scale = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                    HasHealth = reader.ReadBoolean(),
                    HealthPct = reader.ReadSingle()
                };
                frame.Snapshots.Add(snap);
            }
            
            _frames.Add(frame);
        }
        
        Console.WriteLine($"[Replay] Loaded {_frames.Count} frames from {path}");
    }
    
    private static ReplayFrame InterpolateFrames(ReplayFrame a, ReplayFrame b, float t)
    {
        var result = new ReplayFrame { Timestamp = a.Timestamp + t * (b.Timestamp - a.Timestamp) };
        
        for (int i = 0; i < a.Snapshots.Count && i < b.Snapshots.Count; i++)
        {
            var sa = a.Snapshots[i];
            var sb = b.Snapshots[i];
            
            result.Snapshots.Add(new EntitySnapshot
            {
                EntityId = sa.EntityId,
                Position = Vector3.Lerp(sa.Position, sb.Position, t),
                Rotation = Quaternion.Slerp(sa.Rotation, sb.Rotation, t),
                Scale = Vector3.Lerp(sa.Scale, sb.Scale, t),
                HasHealth = sa.HasHealth,
                HealthPct = sa.HealthPct + (sb.HealthPct - sa.HealthPct) * t
            });
        }
        
        return result;
    }
}

/// <summary>A single frame of replay data.</summary>
public class ReplayFrame
{
    public float Timestamp;
    public List<EntitySnapshot> Snapshots = new();
}

/// <summary>Snapshot of a single entity at one point in time.</summary>
public struct EntitySnapshot
{
    public int EntityId;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public bool HasHealth;
    public float HealthPct;
}
