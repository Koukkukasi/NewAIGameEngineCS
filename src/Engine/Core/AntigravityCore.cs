using System;
using System.Collections.Generic;
using System.Threading;
using Engine.Networking; // Ensure this matches your NetworkManager namespace

namespace Engine.Core;

public class AntigravityCore
{
    private bool _isRunning = false;

    // --- YOUR EXISTING LOGIC (KEPT) ---
    public struct BrainIntent
    {
        public string Action; 
        public Dictionary<string, string> Parameters;
    }

    public BrainIntent ProcessIntent(string p)
    {
        p = p.ToLower();
        var intent = new BrainIntent { Action = "UNKNOWN", Parameters = new Dictionary<string, string>() };

        if (p.Contains("spawn") || p.Contains("create") || p.Contains("build") || p.Contains("make"))
        {
            intent.Action = "CREATE_OBJECT";
            intent.Parameters["Description"] = p;

            if (p.Contains("red")) intent.Parameters["Color"] = "Red";
            else if (p.Contains("blue")) intent.Parameters["Color"] = "Blue";
            else if (p.Contains("green")) intent.Parameters["Color"] = "Green";
            else if (p.Contains("gold")) intent.Parameters["Color"] = "Gold";
            
            if (p.Contains("large") || p.Contains("big")) intent.Parameters["Scale"] = "2.0";
            else if (p.Contains("small") || p.Contains("tiny")) intent.Parameters["Scale"] = "0.5";
            else intent.Parameters["Scale"] = "1.0";
        }
        else if (p.Contains("attack") || p.Contains("shoot") || p.Contains("fire") || p.Contains("kill"))
        {
            intent.Action = "COMBAT_ACTION";
            intent.Parameters["Type"] = "Offensive";
            if (p.Contains("nearest")) intent.Parameters["Target"] = "Nearest";
            if (p.Contains("player")) intent.Parameters["TargetType"] = "Player";
        }
        else if (p.Contains("defend") || p.Contains("protect") || p.Contains("shield"))
        {
            intent.Action = "COMBAT_ACTION";
            intent.Parameters["Type"] = "Defensive";
        }
        return intent;
    }
    // ----------------------------------

    // --- THE SETUP PATH (NEW) ---
    public void Initialize()
    {
        Console.WriteLine("[Engine] Antigravity Core Initializing...");

        // 1. Start the Network Server (The "Ear")
        // This opens port 5005 so the Brain can talk to us
        NetworkManager.StartServer(5005);
        
        _isRunning = true;
        Console.WriteLine("[Engine] Systems Ready. Waiting for AI...");
    }

    // --- THE UPDATE LOOP (NEW) ---
    public void Run()
    {
        Initialize();

        while (_isRunning)
        {
            // 1. Listen: Did the Brain say anything?
            var netCmd = NetworkManager.GetNextCommand();
            if (netCmd.HasValue)
            {
                string rawMessage = netCmd.Value.RawMessage;
                Console.WriteLine($"[Engine] Brain {netCmd.Value.ClientId} says: '{rawMessage}'");

                // 2. Think: Parse the intent using your logic
                BrainIntent intent = ProcessIntent(rawMessage);

                // 3. Act: Execute the intent
                ExecuteIntent(intent);
            }

            // (Optional) Simulate a frame delay so we don't melt the CPU
            Thread.Sleep(16); 
        }
    }

    private void ExecuteIntent(BrainIntent intent)
    {
        if (intent.Action == "CREATE_OBJECT")
        {
            Console.WriteLine($"[ACT] Spawning {intent.Parameters.GetValueOrDefault("Color", "White")} Object (Scale: {intent.Parameters.GetValueOrDefault("Scale", "1.0")})");
            // ACTUAL SPAWN CODE GOES HERE LATER
        }
    }
}
