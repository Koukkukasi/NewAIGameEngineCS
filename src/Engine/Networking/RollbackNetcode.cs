using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Engine.Networking;

/// <summary>
/// Rollback Netcode system for lag-free multiplayer with input prediction.
/// Implements GGPO-style rollback with deterministic simulation.
/// </summary>

/// <summary>
/// Input state for a single frame (must be deterministic/serializable).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct InputState
{
    public int Frame;           // Frame number
    public byte PlayerId;       // Player who sent this input
    public ushort Buttons;      // Bit flags for buttons
    public float MoveX;         // Movement axis X
    public float MoveY;         // Movement axis Y
    public float AimX;          // Aim direction X
    public float AimY;          // Aim direction Y
    
    // Button flags
    public const ushort BTN_FIRE = 1;
    public const ushort BTN_JUMP = 2;
    public const ushort BTN_RELOAD = 4;
    public const ushort BTN_ABILITY1 = 8;
    public const ushort BTN_ABILITY2 = 16;
    
    public bool IsButtonPressed(ushort button) => (Buttons & button) != 0;
    
    public static readonly int Size = Marshal.SizeOf<InputState>();
}

/// <summary>
/// Snapshot of game state at a specific frame (for rollback).
/// </summary>
public class GameStateSnapshot
{
    public int Frame { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public int Checksum { get; set; }
    
    public GameStateSnapshot Clone()
    {
        return new GameStateSnapshot
        {
            Frame = Frame,
            Data = (byte[])Data.Clone(),
            Checksum = Checksum
        };
    }
}

/// <summary>
/// Rollback session managing frame synchronization.
/// </summary>
public class RollbackSession
{
    // Configuration
    public int MaxRollbackFrames { get; set; } = 7;
    public int InputDelayFrames { get; set; } = 2;
    public int MaxPlayers { get; set; } = 4;
    
    // Frame tracking
    public int CurrentFrame { get; private set; }
    public int SyncFrame { get; private set; } // Last confirmed frame
    
    // Input buffers per player
    private readonly Dictionary<int, Dictionary<int, InputState>> _inputHistory = new();
    
    // State snapshots for rollback
    private readonly Dictionary<int, GameStateSnapshot> _snapshots = new();
    
    // Callbacks
    public Action<GameStateSnapshot>? OnSaveState { get; set; }
    public Action<GameStateSnapshot>? OnLoadState { get; set; }
    public Action<InputState[], float>? OnAdvanceFrame { get; set; }
    
    // Stats
    public int RollbackCount { get; private set; }
    public int TotalRollbackFrames { get; private set; }
    public float AverageRollback => RollbackCount > 0 ? (float)TotalRollbackFrames / RollbackCount : 0;
    
    public RollbackSession(int maxPlayers = 2)
    {
        MaxPlayers = maxPlayers;
        for (int i = 0; i < maxPlayers; i++)
            _inputHistory[i] = new Dictionary<int, InputState>();
    }
    
    /// <summary>
    /// Add local input for current frame.
    /// </summary>
    public void AddLocalInput(int playerId, InputState input)
    {
        input.Frame = CurrentFrame + InputDelayFrames;
        input.PlayerId = (byte)playerId;
        
        if (!_inputHistory.TryGetValue(playerId, out var history))
        {
            history = new Dictionary<int, InputState>();
            _inputHistory[playerId] = history;
        }
        
        history[input.Frame] = input;
    }
    
    /// <summary>
    /// Receive remote input from network.
    /// </summary>
    public void AddRemoteInput(InputState input)
    {
        int playerId = input.PlayerId;
        
        if (!_inputHistory.TryGetValue(playerId, out var history))
        {
            history = new Dictionary<int, InputState>();
            _inputHistory[playerId] = history;
        }
        
        // Check if we need to rollback (received input for past frame)
        if (input.Frame < CurrentFrame)
        {
            // Check if this differs from predicted input
            if (history.TryGetValue(input.Frame, out var predicted))
            {
                if (!InputsEqual(predicted, input))
                {
                    // Misprediction! Need rollback
                    PerformRollback(input.Frame);
                }
            }
        }
        
        history[input.Frame] = input;
        
        // Update sync frame
        UpdateSyncFrame();
    }
    
    private bool InputsEqual(InputState a, InputState b)
    {
        return a.Buttons == b.Buttons &&
               Math.Abs(a.MoveX - b.MoveX) < 0.001f &&
               Math.Abs(a.MoveY - b.MoveY) < 0.001f &&
               Math.Abs(a.AimX - b.AimX) < 0.001f &&
               Math.Abs(a.AimY - b.AimY) < 0.001f;
    }
    
    /// <summary>
    /// Advance simulation by one frame.
    /// </summary>
    public void AdvanceFrame(float deltaTime)
    {
        // Save state for potential rollback
        SaveState();
        
        // Gather all inputs for this frame
        var inputs = new InputState[MaxPlayers];
        for (int i = 0; i < MaxPlayers; i++)
        {
            inputs[i] = GetInputForFrame(i, CurrentFrame);
        }
        
        // Advance simulation
        OnAdvanceFrame?.Invoke(inputs, deltaTime);
        
        CurrentFrame++;
        
        // Clean up old history
        CleanupOldData();
    }
    
    private InputState GetInputForFrame(int playerId, int frame)
    {
        if (_inputHistory.TryGetValue(playerId, out var history))
        {
            // Try to get actual input
            if (history.TryGetValue(frame, out var input))
                return input;
            
            // Predict from previous input (repeat last known)
            for (int f = frame - 1; f >= frame - 10; f--)
            {
                if (history.TryGetValue(f, out input))
                {
                    // Copy and update frame
                    var predicted = input;
                    predicted.Frame = frame;
                    history[frame] = predicted; // Store prediction
                    return predicted;
                }
            }
        }
        
        // Default empty input
        return new InputState { Frame = frame, PlayerId = (byte)playerId };
    }
    
    private void PerformRollback(int toFrame)
    {
        if (toFrame < CurrentFrame - MaxRollbackFrames)
        {
            Console.WriteLine($"[Rollback] Frame {toFrame} too old, max rollback is {MaxRollbackFrames} frames");
            return;
        }
        
        int framesToResim = CurrentFrame - toFrame;
        RollbackCount++;
        TotalRollbackFrames += framesToResim;
        
        Console.WriteLine($"[Rollback] Rolling back {framesToResim} frames (from {CurrentFrame} to {toFrame})");
        
        // Load state at rollback point
        if (_snapshots.TryGetValue(toFrame, out var snapshot))
        {
            OnLoadState?.Invoke(snapshot);
            CurrentFrame = toFrame;
            
            // Re-simulate forward with correct inputs
            for (int f = toFrame; f < toFrame + framesToResim; f++)
            {
                var inputs = new InputState[MaxPlayers];
                for (int i = 0; i < MaxPlayers; i++)
                    inputs[i] = GetInputForFrame(i, f);
                
                OnAdvanceFrame?.Invoke(inputs, 1f / 60f); // Assume 60fps for resim
                CurrentFrame++;
            }
        }
    }
    
    private void SaveState()
    {
        var snapshot = new GameStateSnapshot { Frame = CurrentFrame };
        OnSaveState?.Invoke(snapshot);
        _snapshots[CurrentFrame] = snapshot;
    }
    
    private void UpdateSyncFrame()
    {
        // Find the latest frame where all players have confirmed input
        int minConfirmed = int.MaxValue;
        
        foreach (var (playerId, history) in _inputHistory)
        {
            int maxFrame = 0;
            foreach (var frame in history.Keys)
            {
                if (frame > maxFrame)
                    maxFrame = frame;
            }
            if (maxFrame < minConfirmed)
                minConfirmed = maxFrame;
        }
        
        if (minConfirmed != int.MaxValue)
            SyncFrame = Math.Max(SyncFrame, minConfirmed);
    }
    
    private void CleanupOldData()
    {
        int keepFrom = CurrentFrame - MaxRollbackFrames - 10;
        
        // Clean input history
        foreach (var history in _inputHistory.Values)
        {
            var toRemove = new List<int>();
            foreach (var frame in history.Keys)
            {
                if (frame < keepFrom)
                    toRemove.Add(frame);
            }
            foreach (var frame in toRemove)
                history.Remove(frame);
        }
        
        // Clean snapshots
        var snapshotsToRemove = new List<int>();
        foreach (var frame in _snapshots.Keys)
        {
            if (frame < keepFrom)
                snapshotsToRemove.Add(frame);
        }
        foreach (var frame in snapshotsToRemove)
            _snapshots.Remove(frame);
    }
    
    /// <summary>
    /// Get debug stats string.
    /// </summary>
    public string GetStatsString()
    {
        return $"Frame: {CurrentFrame} | Sync: {SyncFrame} | Rollbacks: {RollbackCount} (avg: {AverageRollback:F1})";
    }
}

/// <summary>
/// Deterministic fixed-point math for netcode (avoids floating-point desync).
/// </summary>
public static class FixedMath
{
    public const int SCALE = 1000; // 3 decimal places
    
    public static int ToFixed(float value) => (int)(value * SCALE);
    public static float ToFloat(int fixedValue) => fixedValue / (float)SCALE;
    
    public static int Multiply(int a, int b) => (int)(((long)a * b) / SCALE);
    public static int Divide(int a, int b) => (int)(((long)a * SCALE) / b);
    
    public static int Sqrt(int value)
    {
        if (value <= 0) return 0;
        long x = value * SCALE;
        long guess = x / 2;
        for (int i = 0; i < 10; i++)
        {
            guess = (guess + x / guess) / 2;
        }
        return (int)guess;
    }
    
    /// <summary>
    /// Fixed-point vector for deterministic physics.
    /// </summary>
    public struct FixedVector3
    {
        public int X, Y, Z;
        
        public FixedVector3(int x, int y, int z) { X = x; Y = y; Z = z; }
        public FixedVector3(float x, float y, float z) 
        { 
            X = ToFixed(x); 
            Y = ToFixed(y); 
            Z = ToFixed(z); 
        }
        
        public static FixedVector3 operator +(FixedVector3 a, FixedVector3 b) 
            => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static FixedVector3 operator -(FixedVector3 a, FixedVector3 b) 
            => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static FixedVector3 operator *(FixedVector3 v, int scale) 
            => new(Multiply(v.X, scale), Multiply(v.Y, scale), Multiply(v.Z, scale));
        
        public int LengthSquared => Multiply(X, X) + Multiply(Y, Y) + Multiply(Z, Z);
        public int Length => Sqrt(LengthSquared);
        
        public Vector3 ToVector3() => new(ToFloat(X), ToFloat(Y), ToFloat(Z));
        public static FixedVector3 FromVector3(Vector3 v) => new(v.X, v.Y, v.Z);
    }
}

/// <summary>
/// Network message types for rollback protocol.
/// </summary>
public enum NetMessageType : byte
{
    Input = 1,
    InputAck = 2,
    StateSync = 3,
    Ping = 4,
    Pong = 5
}

/// <summary>
/// Network input message.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct NetInputMessage
{
    public NetMessageType Type;
    public byte PlayerCount;
    public InputState Input;
    
    public static readonly int Size = 1 + 1 + InputState.Size;
}
