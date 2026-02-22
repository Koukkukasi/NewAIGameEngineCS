using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;
using BepuUtilities;
using System.Numerics;

namespace Engine.Physics;

public struct NarrowPhaseCallbacks : INarrowPhaseCallbacks
{
    public SpringSettings ContactSpringiness;
    public float MaximumRecoveryVelocity;
    public float FrictionCoefficient;

    public NarrowPhaseCallbacks()
    {
        ContactSpringiness = new SpringSettings(30, 1);
        MaximumRecoveryVelocity = 5.0f; // INCREASED: Prevents geometry sinking/sticking 🛡️🚀
        FrictionCoefficient = 0.1f; // REDUCED: Allows sliding along walls 🛹✨
    }

    public void Initialize(Simulation simulation)
    {
    }

    public bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float specularMargin)
    {
        // NO CONTACT FOR KINEMATICS (Projectiles) 🛡️👻
        if (a.Mobility == CollidableMobility.Kinematic || b.Mobility == CollidableMobility.Kinematic) return false;
        
        return a.Mobility == CollidableMobility.Dynamic || b.Mobility == CollidableMobility.Dynamic;
    }

    public bool AllowContactGeneration(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB)
    {
        return true;
    }

    public unsafe bool ConfigureContactManifold<TManifold>(int workerIndex, CollidablePair pair, ref TManifold manifold, out PairMaterialProperties pairMaterial) where TManifold : unmanaged, IContactManifold<TManifold>
    {
        pairMaterial.FrictionCoefficient = FrictionCoefficient;
        pairMaterial.MaximumRecoveryVelocity = MaximumRecoveryVelocity;
        pairMaterial.SpringSettings = ContactSpringiness;

        // --- ANTI-STUCK INTELLIGENCE ---
        // If a contact has depth > 0.5 (deep penetration), we boost recovery even more
        for (int i = 0; i < manifold.Count; i++)
        {
            if (manifold.GetDepth(ref manifold, i) > 0.5f)
            {
                pairMaterial.MaximumRecoveryVelocity = 2.0f; // Eliminates ejection/launching 🛡️🛑
                break;
            }
        }

        return true;
    }

    public bool ConfigureContactManifold(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB, ref ConvexContactManifold manifold)
    {
        return true;
    }

    public void Dispose()
    {
    }
}

public struct PoseIntegratorCallbacks : IPoseIntegratorCallbacks
{
    public System.Numerics.Vector3 Gravity;
    public float LinearDamping;
    public float AngularDamping;

    public PoseIntegratorCallbacks(Vector3 gravity, float linearDamping = 0.6f, float angularDamping = 0.6f)
    {
        Gravity = gravity;
        LinearDamping = linearDamping;
        AngularDamping = angularDamping;
    }
    
    // Required properties for BepuPhysics v2.4+
    public AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;
    public bool AllowSubstepsForUnconstrainedBodies => false;
    public bool IntegrateVelocityForKinematics => true; // PROJECTILES ARE KINEMATIC GHOSTS 🛡️👻

    public void Initialize(Simulation simulation)
    {
    }

    public void PrepareForIntegration(float dt)
    {
    }

    public void IntegrateVelocity(Vector<int> bodyIndices, Vector3Wide position, QuaternionWide orientation, BodyInertiaWide localInertia, Vector<int> integrationMask, int workerIndex, Vector<float> dt, ref BodyVelocityWide velocity)
    {
        // Apply Gravity
        var gravityWide = Vector3Wide.Broadcast(Gravity);
        velocity.Linear += gravityWide * dt;
        
        // v = v * (1 - damping * dt)
        var linearDamping = Vector<float>.One - (new Vector<float>(LinearDamping) * dt);
        var angularDamping = Vector<float>.One - (new Vector<float>(AngularDamping) * dt);
        
        velocity.Linear *= linearDamping;
        velocity.Angular *= angularDamping;
    }
}
