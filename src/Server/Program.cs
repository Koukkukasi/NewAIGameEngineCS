using System.Numerics;
using Arch.Core;
using Engine.Networking;
using Shared.Networking;

namespace Server;

internal class Program
{
    private static void Main(string[] args)
    {
        Console.WriteLine("Starting AIGameEngine Dedicated Server...");

        NetworkManager network = new NetworkManager(isServer: true);
        network.Start(9050);

        bool running = true;
        Console.CancelKeyPress += (s, e) => 
        {
            e.Cancel = true;
            running = false;
        };



        network.OnInputReceived += (peer, packet) =>
        {
            // Process Input
            // Console.WriteLine($"Input: {packet.Movement}");
        };

        // Initialize Server ECS
        var world = Arch.Core.World.Create();
        var physicsSystem = new Engine.ECS.Systems.PhysicsSystem(world);
        
        // Map: Peer ID -> Entity
        Dictionary<int, Arch.Core.Entity> playerEntities = new();

        network.OnLoginReceived += (peer, packet) =>
        {
            Console.WriteLine($"Player {packet.Username} joined (ID: {peer.Id}).");
            
            // Create Player Entity
            var entity = world.Create(
                new Shared.Components.Transform(new System.Numerics.Vector3(0, 5, 0)),
                new Shared.Components.RigidBody(Shared.Components.BodyType.Dynamic, 1f),
                new Shared.Components.Collider(Shared.Components.ColliderType.Capsule, new System.Numerics.Vector3(0.5f, 1f, 0.5f)),
                new Shared.Networking.PlayerState { Id = peer.Id }
            );
            
            playerEntities[peer.Id] = entity;
        };

        network.OnInputReceived += (peer, packet) =>
        {
            if (playerEntities.TryGetValue(peer.Id, out var entity))
            {
                // Apply Input to Physics
                ref var t = ref world.Get<Shared.Components.Transform>(entity);
                ref var rb = ref world.Get<Shared.Components.RigidBody>(entity);
                
                // Update Rotation
                t.Rotation = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, packet.Rotation);
                
                // Calculate Velocity Vector
                float speed = 5f;
                var forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                var right = Vector3.Transform(Vector3.UnitX, t.Rotation);
                var velocity = (forward * packet.Movement.Y + right * packet.Movement.X) * speed;
                
                // Apply Velocity to Physics Body
                if (rb.IsCreated && rb.Type == Shared.Components.BodyType.Dynamic)
                {
                    physicsSystem.SetLinearVelocity(rb.Handle, velocity);
                }
            }
        };

        // Server Loop
        while (running)
        {
            network.Poll();
            
            // Game Logic: Update Physics
            physicsSystem.Update(0.015f); // Fixed dt
            
            // Broadcast State
            var statePacket = new GameStatePacket
            {
                Tick = Environment.TickCount,
                Players = new List<PlayerState>()
            };

            // Query all players to build state
            // Note: In Arch, we can query.
            var query = new Arch.Core.QueryDescription().WithAll<Shared.Components.Transform, Shared.Networking.PlayerState>();
            world.Query(in query, (ref Shared.Components.Transform t, ref Shared.Networking.PlayerState ps) => 
            {
                ps.Position = t.Position;
                ps.Rotation = t.Rotation;
                statePacket.Players.Add(ps);
            });
            
            network.Broadcast(statePacket);
            
            Thread.Sleep(15); // ~60 TPS
        }

        network.Stop();
        Console.WriteLine("Server Stopped.");
    }
}
