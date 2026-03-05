using Arch.Core;
using Shared.Components;

namespace Engine.ECS.Systems;

/// <summary>
/// Standalone Lifetime cleanup — always runs (not game-mode specific).
/// Decrements Lifetime.RemainingSeconds and destroys expired entities.
/// </summary>
public class LifetimeSystem : ISystem
{
    private readonly World _world;
    private readonly QueryDescription _lifetimeQuery = new QueryDescription().WithAll<Lifetime>();

    public LifetimeSystem(World world) => _world = world;

    public void Update(float dt)
    {
        _world.Query(in _lifetimeQuery, (Entity e, ref Lifetime lt) =>
        {
            lt.RemainingSeconds -= dt;
            if (lt.RemainingSeconds <= 0 && _world.IsAlive(e))
                _world.Destroy(e);
        });
    }
}
