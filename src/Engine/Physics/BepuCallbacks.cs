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

    public void Initialize(Simulation simulation)
    {
        // Use a default springiness budget and some reasonable defaults
        ContactSpringiness = new SpringSettings(30, 1);
        MaximumRecoveryVelocity = 2f;
        FrictionCoefficient = 1f;
    }

    public bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float specularMargin)
    {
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

    public PoseIntegratorCallbacks(Vector3 gravity, float linearDamping = 0.2f, float angularDamping = 0.2f)
    {
        Gravity = gravity;
        LinearDamping = linearDamping;
        AngularDamping = angularDamping;
    }
    
    // Required properties for BepuPhysics v2.4+
    public AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;
    public bool AllowSubstepsForUnconstrainedBodies => false;
    public bool IntegrateVelocityForKinematics => false;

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
        
        // Time-scaled Damping
        // v = v * (1 - damping * dt)
        var linearDamping = Vector<float>.One - (new Vector<float>(LinearDamping) * dt);
        var angularDamping = Vector<float>.One - (new Vector<float>(AngularDamping) * dt);
        
        velocity.Linear *= linearDamping;
        velocity.Angular *= angularDamping;
    }
}
