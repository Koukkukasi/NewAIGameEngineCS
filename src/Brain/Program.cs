using System;
using System.Threading.Tasks;

namespace Brain
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("=======================================================");
            Console.WriteLine("    ANTIGRAVITY [BRAIN] - ARTIFICIAL INTEL ACTIVE");
            Console.WriteLine("=======================================================");
            
            // 1. Connect to the Engine (The Body)
            using var brainClient = new BrainNetworkClient();
            
            bool connected = false;
            while (!connected)
            {
                try
                {
                    await brainClient.Connect("127.0.0.1", 5005);
                    connected = true;
                }
                catch
                {
                    Console.WriteLine("[Brain] Engine not found. Retrying in 2 seconds...");
                    await Task.Delay(2000);
                }
            }

            Console.WriteLine("[Brain] Link Established. Commencing Thought Loop.");

            Shared.MapState? cachedMap = null;

            // 2. The Autonomous Thinking Loop
            while (true)
            {
                // Perceive World State
                var state = await brainClient.ReceiveStateAsync();
                
                if (state != null)
                {
                    // Update Cache
                    if (state.Map != null) cachedMap = state.Map;

                    var me = state.Player;
                    var cmd = new Shared.AICommand();

                    Console.WriteLine($"[Brain] P{state.MyPlayerId} | Frame: {state.FrameCount} | Health: {me.Health} | Enemies: {state.Enemies.Count}");
                    Console.Title = $"[BRAIN P{state.MyPlayerId}] Antigravity AI";

                    // Find Nearest Enemy
                    Shared.AgentState? nearestEnemy = null;
                    float closestDist = float.MaxValue;

                    foreach (var enemy in state.Enemies)
                    {
                        if (!enemy.IsAlive) continue;
                        float dist = System.Numerics.Vector3.Distance(me.Position, enemy.Position);
                        if (dist < closestDist)
                        {
                            closestDist = dist;
                            nearestEnemy = enemy;
                        }
                    }

                    if (nearestEnemy != null)
                    {
                        // CHASE: Move towards enemy (intelligent pathfinding)
                        var endPos = nearestEnemy.Position;
                        var startPos = me.Position;
                        
                        // Get Path around structures - O(1) OPTIMIZED ⚡
                        var path = Pathfinding.GetPath(startPos, endPos, cachedMap);
                        var target = path.Count > 0 ? path[0] : endPos;
                        
                        var direction = target - startPos;
                        if (direction.Length() > 0)
                        {
                            var normalizedDir = System.Numerics.Vector3.Normalize(direction);
                            cmd.MoveInput = new System.Numerics.Vector2(normalizedDir.X, normalizedDir.Z);
                            cmd.LookDirection = System.Numerics.Vector3.Normalize(endPos - startPos); // Always look at enemy
                            cmd.Shoot = closestDist < 15.0f;
                            cmd.DebugColor = new System.Numerics.Vector3(1.0f, 0.2f, 0.2f);
                        }
                    }
                    else
                    {
                        // IDLE: Patrol or Dance
                        cmd.LookDirection = new System.Numerics.Vector3((float)Math.Sin(state.FrameCount * 0.1f), 0, (float)Math.Cos(state.FrameCount * 0.1f));
                        cmd.DebugColor = new System.Numerics.Vector3(0.2f, 1.0f, 0.2f);
                    }

                    await brainClient.SendCommandAsync(cmd);
                }

                // AI "Thinking" delay
                await Task.Delay(100); 
            }
        }
    }
}
