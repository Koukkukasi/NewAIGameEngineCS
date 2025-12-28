using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using System.Numerics;

namespace Engine.ECS.Systems;

public class GameLogicSystem : ISystem
{
    private World _world;
    private IInputContext _input;
    private PhysicsSystem _physics;
    private int _score;
    
    // State
    private float _accumulatedTime;
    private float _lastSpawnTime;
    private QueryDescription _enemyQuery = new QueryDescription().WithAll<Enemy, Transform, RigidBody>();
    private QueryDescription _projectileQuery = new QueryDescription().WithAll<Projectile, Transform>();
    private QueryDescription _playerQuery = new QueryDescription().WithAll<Player, Transform>();

    public GameLogicSystem(World world, IInputContext input, PhysicsSystem physics)
    {
        _world = world;
        _input = input;
        _physics = physics;
    }

    public void Update(float dt)
    {
        _accumulatedTime += dt;
        var keyboard = _input.Keyboards[0];
        
        // 1. AI Spawning
        if (_accumulatedTime - _lastSpawnTime > 3.0f)
        {
            SpawnEnemy();
            _lastSpawnTime = _accumulatedTime;
        }

        // 2. Shooting
        if (keyboard.IsKeyPressed(Key.Space) && Random.Shared.NextDouble() > 0.8)
        {
            // Find Player to shoot from
            _world.Query(in _playerQuery, (Entity pEntity, ref Transform t) =>
            {
                SpawnProjectile(t);
            });
        }
        
        // 3. AI Chase Logic
        Vector3? playerPos = null;
        _world.Query(in _playerQuery, (ref Transform t) => { playerPos = t.Position; });

        if (playerPos.HasValue)
        {
            _world.Query(in _enemyQuery, (Entity e, ref Transform t, ref RigidBody rb) =>
            {
                if (rb.IsCreated)
                {
                    // Social Distancing: Add a small per-enemy offset based on its unique index/pos to prevent perfect stacking
                    var offset = new Vector3(MathF.Sin(e.Id * 0.7f), 0, MathF.Cos(e.Id * 0.7f)) * 0.8f;
                    var dir = (playerPos.Value + offset) - t.Position;
                    dir.Y = 0;
                    if (dir.LengthSquared() > 0.01f)
                    {
                        dir = Vector3.Normalize(dir);
                        var currentVel = _physics.GetLinearVelocity(rb.Handle);
                        _physics.SetLinearVelocity(rb.Handle, new Vector3(dir.X * 4f, currentVel.Y, dir.Z * 4f));
                    }
                }
            });
        }
        
        // 4. Combat collisions (Naive O(N^2) for now, but using specialized lists would be faster)
        // Since Arch doesn't give us easy cross-query iteration without collection, we'll do a quick manual verify.
        // Actually, let's keep it simple: Just checking distances.
        
        // We will collect entities to destroy to avoid modifying whilst querying
        var toDestroy = new List<Entity>();
        var resetGame = false;

        // Iterate Projectiles
        var projectiles = new List<(Entity, Vector3)>();
        _world.Query(in _projectileQuery, (Entity e, ref Transform t) => projectiles.Add((e, t.Position)));
        
        // Iterate Enemies
        var enemies = new List<(Entity, Vector3)>();
        _world.Query(in _enemyQuery, (Entity e, ref Transform t) => enemies.Add((e, t.Position)));

        // Check Projectile vs Enemy
        foreach(var p in projectiles)
        {
            foreach(var e in enemies)
            {
                if (Vector3.Distance(p.Item2, e.Item2) < 1.0f)
                {
                    toDestroy.Add(p.Item1);
                    toDestroy.Add(e.Item1);
                }
            }
        }
        
        // Check Player vs Enemy (DISABLED FOR DEBUGGING)
        /*
        if (playerPos.HasValue)
        {
            foreach(var e in enemies)
            {
                if (Vector3.Distance(playerPos.Value, e.Item2) < 1.2f)
                {
                    resetGame = true;
                }
            }
        }
        */

        // Apply Logic
        foreach(var e in toDestroy) 
        {
            if (_world.IsAlive(e)) 
            {
                if (_world.Has<Enemy>(e))
                {
                    _score += 100;
                    Console.WriteLine($"[SCORE] Enemy Destroyed! Total Score: {_score}");
                }
                _world.Destroy(e);
            }
        }

        /*
        if (resetGame)
        {
            Console.WriteLine("GAME OVER! Resetting...");
            // ... (Reset Logic) ...
        }
        */
    }
    
    // Check Player Death
    /*
    if (playerComp.Health <= 0 || t.Position.Y < -10)
    {
        Console.WriteLine("GAME OVER! Resetting...");
        // Reset Functionality (Simplified: Just move player back)
        t.Position = new Vector3(0, 5, 0);
        playerComp.Health = 100;
        
        // Teleport Body!
        if (_physicsSystem != null)
        {
            var bodyHandle = _world.Get<RigidBody>(playerEntity).Handle;
            _physicsSystem.SetBodyPosition(bodyHandle, new Vector3(0, 5, 0));
            _physicsSystem.SetBodyVelocity(bodyHandle, Vector3.Zero);
        }
    }
    */
    
    private void SpawnEnemy()
    {
        var spawnPos = new Vector3(
            (float)Random.Shared.NextDouble() * 16 - 8, 
            5, 
            (float)Random.Shared.NextDouble() * 16 - 8);
            
        _world.Create(
            new Transform(spawnPos), 
            new MeshRenderer("cube") { Color = new Vector4(1, 1, 0, 1) }, // Yellow
            new RigidBody(BodyType.Dynamic, 1f),
            new Collider(ColliderType.Box, new Vector3(1)),
            new Enemy() // Tag
        );
    }

    private void SpawnProjectile(Transform shooterTx)
    {
        var forward = Vector3.Transform(Vector3.UnitZ, shooterTx.Rotation);
        var spawnPos = shooterTx.Position + forward * 1.5f + Vector3.UnitY * 0.5f;
        
        var projectile = _world.Create(
            new Transform(spawnPos) { Scale = new Vector3(0.15f) },
            new MeshRenderer("test") { Color = new Vector4(1, 0, 0, 1) },
            new RigidBody(BodyType.Dynamic, 0.1f) { InitialVelocity = forward * 40f }, // Faster, Lighter
            new Collider(ColliderType.Sphere, new Vector3(0.15f)),
            new Projectile() // Tag
        );
        
        // No need to manually set velocity anymore
    }
}
