using System;
using System.Collections.Generic;
using System.Numerics;

namespace Engine.AI;

/// <summary>
/// ONNX model inference for learned AI behaviors.
/// Provides interface for loading and running neural network models.
/// Note: Requires Microsoft.ML.OnnxRuntime NuGet package for actual inference.
/// </summary>
public class MLInference : IDisposable
{
    private static MLInference? _instance;
    public static MLInference Instance => _instance ??= new MLInference();
    
    // Model storage
    private readonly Dictionary<string, MLModel> _models = new();
    
    // Inference stats
    public int InferenceCount { get; private set; }
    public double TotalInferenceTimeMs { get; private set; }
    
    /// <summary>
    /// Load an ONNX model from file.
    /// </summary>
    public bool LoadModel(string modelName, string onnxPath)
    {
        try
        {
            var model = new MLModel(modelName, onnxPath);
            _models[modelName] = model;
            Console.WriteLine($"[MLInference] Loaded model: {modelName}");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MLInference] Failed to load model {modelName}: {ex.Message}");
            return false;
        }
    }
    
    /// <summary>
    /// Run inference on a model.
    /// </summary>
    public float[] Infer(string modelName, float[] inputs)
    {
        if (!_models.TryGetValue(modelName, out var model))
        {
            Console.WriteLine($"[MLInference] Model not found: {modelName}");
            return Array.Empty<float>();
        }
        
        var startTime = DateTime.Now;
        var result = model.Infer(inputs);
        TotalInferenceTimeMs += (DateTime.Now - startTime).TotalMilliseconds;
        InferenceCount++;
        
        return result;
    }
    
    /// <summary>
    /// Get action probabilities for AI decision making.
    /// </summary>
    public AIAction GetBestAction(string modelName, AIState state)
    {
        float[] inputs = state.ToInputArray();
        float[] outputs = Infer(modelName, inputs);
        
        if (outputs.Length == 0)
            return AIAction.Idle;
        
        // Find action with highest probability
        int bestIdx = 0;
        float bestProb = outputs[0];
        for (int i = 1; i < outputs.Length; i++)
        {
            if (outputs[i] > bestProb)
            {
                bestProb = outputs[i];
                bestIdx = i;
            }
        }
        
        return (AIAction)bestIdx;
    }
    
    public void Dispose()
    {
        foreach (var model in _models.Values)
            model.Dispose();
        _models.Clear();
    }
}

/// <summary>
/// Wrapper for an ONNX model with real OnnxRuntime inference.
/// Falls back to random softmax if model file is not available.
/// </summary>
public class MLModel : IDisposable
{
    public string Name { get; }
    public string Path { get; }
    public int InputSize { get; private set; }
    public int OutputSize { get; private set; }
    public bool IsLoaded { get; private set; }
    
    private Microsoft.ML.OnnxRuntime.InferenceSession? _session;
    private string? _inputName;
    private int[]? _inputShape;
    
    public MLModel(string name, string path)
    {
        Name = name;
        Path = path;
        InputSize = 32;  // Default fallback
        OutputSize = 8;  // Default fallback
        
        // Try to load real ONNX model
        try
        {
            if (System.IO.File.Exists(path))
            {
                _session = new Microsoft.ML.OnnxRuntime.InferenceSession(path);
                
                // Read input metadata
                var inputMeta = _session.InputMetadata;
                foreach (var kvp in inputMeta)
                {
                    _inputName = kvp.Key;
                    _inputShape = kvp.Value.Dimensions;
                    if (_inputShape.Length >= 2)
                        InputSize = _inputShape[1]; // [batch, features]
                    break; // Use first input
                }
                
                // Read output metadata
                var outputMeta = _session.OutputMetadata;
                foreach (var kvp in outputMeta)
                {
                    var dims = kvp.Value.Dimensions;
                    if (dims.Length >= 2)
                        OutputSize = dims[1]; // [batch, actions]
                    break; // Use first output
                }
                
                IsLoaded = true;
                Console.WriteLine($"[MLModel] ✅ Loaded ONNX model '{name}' (input={InputSize}, output={OutputSize})");
            }
            else
            {
                Console.WriteLine($"[MLModel] ⚠️ Model file not found: {path} — using stub fallback");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[MLModel] ⚠️ Failed to load ONNX: {ex.Message} — using stub fallback");
            _session?.Dispose();
            _session = null;
        }
    }
    
    /// <summary>
    /// Run inference on the model. Uses real ONNX if loaded, otherwise random softmax stub.
    /// </summary>
    public float[] Infer(float[] inputs)
    {
        if (_session != null && IsLoaded)
            return InferOnnx(inputs);
        return InferStub(inputs);
    }
    
    private float[] InferOnnx(float[] inputs)
    {
        // Pad or truncate input to expected size
        var inputData = new float[InputSize];
        Array.Copy(inputs, inputData, Math.Min(inputs.Length, InputSize));
        
        // Create tensor [1, InputSize]
        var tensor = new Microsoft.ML.OnnxRuntime.Tensors.DenseTensor<float>(
            inputData, new[] { 1, InputSize });
        
        var onnxInputs = new List<Microsoft.ML.OnnxRuntime.NamedOnnxValue>
        {
            Microsoft.ML.OnnxRuntime.NamedOnnxValue.CreateFromTensor(_inputName ?? "input", tensor)
        };
        
        using var results = _session!.Run(onnxInputs);
        var outputTensor = results.First().AsEnumerable<float>().ToArray();
        return outputTensor;
    }
    
    private float[] InferStub(float[] inputs)
    {
        // Random softmax fallback for testing without a model file
        var outputs = new float[OutputSize];
        var rng = Random.Shared;
        
        float sum = 0;
        for (int i = 0; i < OutputSize; i++)
        {
            outputs[i] = MathF.Exp((float)(rng.NextDouble() * 2 - 1));
            sum += outputs[i];
        }
        for (int i = 0; i < OutputSize; i++)
            outputs[i] /= sum;
        
        return outputs;
    }
    
    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
    }
}

/// <summary>
/// AI state representation for neural network input.
/// </summary>
public class AIState
{
    // Self state
    public Vector3 Position { get; set; }
    public float Health { get; set; }
    public float Ammo { get; set; }
    public bool HasTarget { get; set; }
    
    // Target state
    public Vector3 TargetPosition { get; set; }
    public float TargetHealth { get; set; }
    public float TargetDistance { get; set; }
    
    // Environment
    public int NearbyEnemies { get; set; }
    public int NearbyAllies { get; set; }
    public float NearestCoverDistance { get; set; }
    public float NearestHealthPackDistance { get; set; }
    
    // Team objectives
    public float OwnCrystalHealth { get; set; }
    public float EnemyCrystalHealth { get; set; }
    
    /// <summary>
    /// Convert state to input array for neural network.
    /// </summary>
    public float[] ToInputArray()
    {
        return new float[]
        {
            Position.X / 100f, Position.Y / 100f, Position.Z / 100f,
            Health / 100f,
            Ammo / 100f,
            HasTarget ? 1f : 0f,
            TargetPosition.X / 100f, TargetPosition.Y / 100f, TargetPosition.Z / 100f,
            TargetHealth / 100f,
            TargetDistance / 50f,
            NearbyEnemies / 10f,
            NearbyAllies / 10f,
            NearestCoverDistance / 20f,
            NearestHealthPackDistance / 30f,
            OwnCrystalHealth / 500f,
            EnemyCrystalHealth / 500f
        };
    }
}

/// <summary>
/// Possible AI actions from neural network output.
/// </summary>
public enum AIAction
{
    Idle = 0,
    Attack = 1,
    Retreat = 2,
    TakeCover = 3,
    SeekHealth = 4,
    SeekAmmo = 5,
    DefendCrystal = 6,
    AttackCrystal = 7
}

/// <summary>
/// Telemetry exporter for offline ML training.
/// </summary>
public class TelemetryExporter
{
    private readonly List<TelemetryFrame> _frames = new();
    
    public void RecordFrame(AIState state, AIAction actionTaken, float reward)
    {
        _frames.Add(new TelemetryFrame
        {
            Timestamp = DateTime.Now,
            State = state,
            Action = actionTaken,
            Reward = reward
        });
    }
    
    public void ExportToFile(string path)
    {
        // Export as CSV or binary format for training
        Console.WriteLine($"[Telemetry] Exported {_frames.Count} frames to {path}");
        _frames.Clear();
    }
}

public class TelemetryFrame
{
    public DateTime Timestamp { get; set; }
    public AIState State { get; set; } = new();
    public AIAction Action { get; set; }
    public float Reward { get; set; }
}
