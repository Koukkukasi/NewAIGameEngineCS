using System;
using System.Collections.Generic;
using System.Numerics;
using Arch.Core;
using Shared.Components;
using Engine.AI;

namespace Engine.ECS.Systems;

/// <summary>
/// Bridges ML inference models to ECS AI decisions.
/// Collects AIState from entity sensors each frame, runs inference, applies actions.
/// Falls back to behavior tree/GOAP when no model is loaded. 🧠
/// </summary>
public class NeuralAISystem : ISystem
{
    private readonly World _world;
    private readonly MLInference _inference;
    private float _inferenceTimer = 0;
    private const float INFERENCE_INTERVAL = 0.1f; // 10 Hz inference rate
    private bool _modelLoaded = false;
    private readonly TelemetryExporter _telemetry = new();

    public NeuralAISystem(World world, string modelPath = "assets/models/ai_brain.onnx")
    {
        _world = world;
        _inference = new MLInference();
        
        try
        {
            _inference.LoadModel("combat_ai", modelPath);
            _modelLoaded = true;
            Console.WriteLine("[NeuralAI] ✅ Loaded ML model from " + modelPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[NeuralAI] ⚠️ No ML model found ({ex.Message}), using stub inference");
            _modelLoaded = false;
        }
    }

    public void Update(float dt)
    {
        _inferenceTimer += dt;
        if (_inferenceTimer < INFERENCE_INTERVAL) return;
        _inferenceTimer = 0;

        // Batch inference for all AI-controlled entities
        var aiQuery = new QueryDescription().WithAll<AIBehavior, Transform, Health, Faction>();
        _world.Query(in aiQuery, (Entity e, ref AIBehavior behavior, ref Transform t, ref Health h, ref Faction f) =>
        {
            if (h.IsDead) return;

            // Build state observation using existing Engine.AI.AIState
            var state = BuildAIState(e, t.Position, h.Current, h.Max, f.Type);

            // Run inference — returns AIAction enum
            AIAction bestAction = _inference.GetBestAction("combat_ai", state);

            // Record telemetry for offline training
            _telemetry.RecordFrame(state, bestAction, behavior.CurrentRole == AIRole.Hunter ? 1.0f : 0.0f);

            // Apply action
            ApplyAction(e, ref behavior, bestAction);
        });
    }

    private Engine.AI.AIState BuildAIState(Entity e, Vector3 pos, float hp, float maxHp, FactionType faction)
    {
        var state = new Engine.AI.AIState
        {
            Position = pos,
            Health = hp,
            Ammo = 100f, // Default — could read from weapon component
            HasTarget = false,
            TargetPosition = Vector3.Zero,
            TargetHealth = 0,
            TargetDistance = 100f,
            NearbyEnemies = 0,
            NearbyAllies = 0,
            NearestCoverDistance = 50f,
            NearestHealthPackDistance = 50f,
            OwnCrystalHealth = 500f,
            EnemyCrystalHealth = 500f
        };

        // Count nearby entities (use cached copy of pos/faction to avoid lambda capture of ref params)
        var myPos = pos;
        var myFaction = faction;
        var scanQuery = new QueryDescription().WithAll<Transform, Health, Faction>();
        _world.Query(in scanQuery, (Entity other, ref Transform ot, ref Health oh, ref Faction of) =>
        {
            if (other == e || oh.IsDead) return;
            float dist = Vector3.Distance(myPos, ot.Position);
            if (dist > 50f) return;

            if (of.Type == myFaction) state.NearbyAllies++;
            else
            {
                state.NearbyEnemies++;
                if (dist < state.TargetDistance)
                {
                    state.TargetDistance = dist;
                    state.TargetPosition = ot.Position;
                    state.TargetHealth = oh.Current;
                    state.HasTarget = true;
                }
            }
        });

        return state;
    }

    private void ApplyAction(Entity e, ref AIBehavior behavior, AIAction aiAction)
    {
        switch (aiAction)
        {
            case AIAction.Attack:
                behavior.CurrentState = Shared.Components.AIState.Chasing;
                break;
            case AIAction.Retreat:
                behavior.CurrentState = Shared.Components.AIState.Retreating;
                break;
            case AIAction.TakeCover:
                behavior.CurrentState = Shared.Components.AIState.Searching;
                break;
            case AIAction.SeekHealth:
                behavior.CurrentRole = AIRole.Scavenger;
                break;
            case AIAction.SeekAmmo:
                behavior.CurrentRole = AIRole.Scavenger;
                break;
            case AIAction.DefendCrystal:
                behavior.CurrentRole = AIRole.Defender;
                break;
            case AIAction.AttackCrystal:
                behavior.CurrentRole = AIRole.Berserker;
                break;
            default:
                break; // Idle — no change
        }
    }

    /// <summary>Export telemetry data for offline DQN training.</summary>
    public void ExportTelemetry(string path = "telemetry_export.csv")
    {
        _telemetry.ExportToFile(path);
        Console.WriteLine($"[NeuralAI] 📊 Exported telemetry to {path}");
    }
}
