using System;
using System.Numerics;
using Xunit;
using Engine.Performance;
using Engine.Services;
using Engine.Threading;

namespace Tests;

/// <summary>
/// Integration tests for core Engine subsystems:
/// SimdMath, ObjectPool, and JobSystem.
/// </summary>
public class SimdMathTests
{
    [Fact]
    public void BatchDistanceSquared_SingleTarget_ReturnsCorrectDistance()
    {
        var origin = new Vector3(0, 0, 0);
        var targets = new Vector3[] { new(3, 4, 0) };
        var results = new float[1];

        SimdMath.BatchDistanceSquared(origin, targets, results);

        Assert.Equal(25f, results[0], precision: 3);
    }

    [Fact]
    public void BatchDistanceSquared_MultipleTargets_MatchesSequential()
    {
        var origin = new Vector3(10, 20, 30);
        var targets = new Vector3[16]; // Enough to trigger SIMD path
        var results = new float[16];
        var rng = new Random(42);

        for (int i = 0; i < 16; i++)
            targets[i] = new Vector3(
                (float)rng.NextDouble() * 100,
                (float)rng.NextDouble() * 100,
                (float)rng.NextDouble() * 100);

        SimdMath.BatchDistanceSquared(origin, targets, results);

        // Verify against scalar calculation
        for (int i = 0; i < 16; i++)
        {
            var diff = targets[i] - origin;
            float expected = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
            Assert.Equal(expected, results[i], precision: 1);
        }
    }

    [Fact]
    public void BatchDistanceSquared_OddCount_HandlesRemainder()
    {
        var origin = Vector3.Zero;
        var targets = new Vector3[] { new(1, 0, 0), new(0, 2, 0), new(0, 0, 3) };
        var results = new float[3];

        SimdMath.BatchDistanceSquared(origin, targets, results);

        Assert.Equal(1f, results[0], precision: 3);
        Assert.Equal(4f, results[1], precision: 3);
        Assert.Equal(9f, results[2], precision: 3);
    }

    [Fact]
    public void FindMinIndex_ReturnsSmallestElement()
    {
        ReadOnlySpan<float> values = new float[] { 5, 3, 7, 1, 9, 2 };
        int idx = SimdMath.FindMinIndex(values);
        Assert.Equal(3, idx); // values[3] = 1
    }

    [Fact]
    public void FindMinIndex_EmptySpan_ReturnsNegative()
    {
        int idx = SimdMath.FindMinIndex(ReadOnlySpan<float>.Empty);
        Assert.Equal(-1, idx);
    }

    [Fact]
    public void FindMinIndex_SingleElement_ReturnsZero()
    {
        ReadOnlySpan<float> values = new float[] { 42f };
        Assert.Equal(0, SimdMath.FindMinIndex(values));
    }

    [Fact]
    public void BatchSphereCheck_IdentifiesPointsInside()
    {
        var center = new Vector3(50, 50, 50);
        float radiusSq = 100f; // radius = 10
        var points = new Vector3[]
        {
            new(55, 50, 50), // inside (dist=5)
            new(70, 50, 50), // outside (dist=20)
            new(50, 50, 50), // at center
        };
        var results = new bool[3];

        SimdMath.BatchSphereCheck(center, radiusSq, points, results);

        Assert.True(results[0]);
        Assert.False(results[1]);
        Assert.True(results[2]);
    }

    [Fact]
    public void BatchNormalize_NormalizesVectors()
    {
        var vectors = new Vector3[]
        {
            new(3, 4, 0),   // length=5
            new(0, 0, 10),  // length=10
            new(1, 1, 1),   // length=sqrt(3)
        };

        SimdMath.BatchNormalize(vectors);

        for (int i = 0; i < vectors.Length; i++)
            Assert.Equal(1.0f, vectors[i].Length(), precision: 3);
    }

    [Fact]
    public void BatchNormalize_ZeroVector_StaysZero()
    {
        var vectors = new Vector3[] { Vector3.Zero, new(0, 5, 0) };
        SimdMath.BatchNormalize(vectors);

        Assert.Equal(Vector3.Zero, vectors[0]);
        Assert.Equal(1.0f, vectors[1].Length(), precision: 3);
    }

    [Fact]
    public void BatchDotProduct_MatchesScalar()
    {
        var dir = Vector3.Normalize(new Vector3(1, 2, 3));
        var targets = new Vector3[12];
        var rng = new Random(99);
        for (int i = 0; i < 12; i++)
            targets[i] = new Vector3((float)rng.NextDouble() * 10, (float)rng.NextDouble() * 10, (float)rng.NextDouble() * 10);

        var results = new float[12];
        SimdMath.BatchDotProduct(dir, targets, results);

        for (int i = 0; i < 12; i++)
            Assert.Equal(Vector3.Dot(dir, targets[i]), results[i], precision: 3);
    }

    [Fact]
    public void BatchLerp_Endpoints()
    {
        var from = new Vector3[] { new(0, 0, 0), new(10, 20, 30) };
        var to = new Vector3[] { new(10, 10, 10), new(50, 60, 70) };
        var results = new Vector3[2];

        SimdMath.BatchLerp(from, to, 0f, results);
        Assert.Equal(from[0], results[0]);
        Assert.Equal(from[1], results[1]);

        SimdMath.BatchLerp(from, to, 1f, results);
        Assert.Equal(to[0], results[0]);
        Assert.Equal(to[1], results[1]);
    }

    [Fact]
    public void BatchAABBCheck_MixedInOut()
    {
        var boxMin = new Vector3(-5, -5, -5);
        var boxMax = new Vector3(5, 5, 5);
        var points = new Vector3[]
        {
            new(0, 0, 0),       // inside
            new(10, 0, 0),      // outside X
            new(0, -5, 0),      // on boundary (inside)
            new(0, 0, -10),     // outside Z
        };
        var results = new bool[4];

        SimdMath.BatchAABBCheck(boxMin, boxMax, points, results);

        Assert.True(results[0]);
        Assert.False(results[1]);
        Assert.True(results[2]);
        Assert.False(results[3]);
    }

    [Fact]
    public void BatchTransformPositions_MatchesScalar()
    {
        var matrix = Matrix4x4.CreateTranslation(10, 20, 30) * Matrix4x4.CreateRotationY(MathF.PI / 4f);
        var positions = new Vector3[10];
        var rng = new Random(77);
        for (int i = 0; i < 10; i++)
            positions[i] = new Vector3((float)rng.NextDouble() * 50, (float)rng.NextDouble() * 50, (float)rng.NextDouble() * 50);

        var results = new Vector3[10];
        SimdMath.BatchTransformPositions(matrix, positions, results);

        for (int i = 0; i < 10; i++)
        {
            var expected = Vector3.Transform(positions[i], matrix);
            Assert.Equal(expected.X, results[i].X, precision: 2);
            Assert.Equal(expected.Y, results[i].Y, precision: 2);
            Assert.Equal(expected.Z, results[i].Z, precision: 2);
        }
    }
}

public class SimdSpatialHashTests
{
    [Fact]
    public void QueryRadius_FindsNearbyEntities()
    {
        var hash = new SimdSpatialHash(cellSize: 10f);
        var positions = new Vector3[]
        {
            new(5, 0, 5),    // index 0 — near
            new(100, 0, 100), // index 1 — far
            new(8, 0, 3),    // index 2 — near
        };

        for (int i = 0; i < positions.Length; i++)
            hash.Insert(i, positions[i]);

        var results = new System.Collections.Generic.List<int>();
        hash.QueryRadius(new Vector3(6, 0, 4), 15f, results, positions);

        Assert.Contains(0, results);
        Assert.Contains(2, results);
        Assert.DoesNotContain(1, results);
    }

    [Fact]
    public void Clear_RemovesAllEntries()
    {
        var hash = new SimdSpatialHash(10f);
        hash.Insert(0, new Vector3(5, 0, 5));
        hash.Clear();

        var results = new System.Collections.Generic.List<int>();
        var positions = new Vector3[] { new(5, 0, 5) };
        hash.QueryRadius(new Vector3(5, 0, 5), 20f, results, positions);

        Assert.Empty(results);
    }
}

public class ObjectPoolTests
{
    [Fact]
    public void Get_ReturnsNewObject_WhenPoolEmpty()
    {
        var pool = new ObjectPool<ProjectileData>();
        var obj = pool.Get();

        Assert.NotNull(obj);
        Assert.Equal(1, pool.Stats.Created);
    }

    [Fact]
    public void Return_And_Get_ReusesObject()
    {
        var pool = new ObjectPool<ProjectileData>(reset: p => p.Reset());
        var obj1 = pool.Get();
        obj1.Damage = 42f;
        pool.Return(obj1);

        var obj2 = pool.Get();
        Assert.Same(obj1, obj2);      // Same reference
        Assert.Equal(0f, obj2.Damage); // Reset was called
        Assert.Equal(1, pool.Stats.Reused);
    }

    [Fact]
    public void Prewarm_CreatesObjectsImmediately()
    {
        var pool = new ObjectPool<VFXData>(prewarm: 10);
        Assert.Equal(10, pool.Stats.Created);
    }

    [Fact]
    public void MaxSize_PreventsUnboundedGrowth()
    {
        var pool = new ObjectPool<ProjectileData>(maxSize: 2);

        var objs = new ProjectileData[5];
        for (int i = 0; i < 5; i++)
            objs[i] = pool.Get();

        // Return all 5
        foreach (var obj in objs)
            pool.Return(obj);

        // Only 2 should be pooled (maxSize)
        Assert.Equal(2, pool.Stats.Pooled);
    }
}

public class JobSystemTests
{
    [Fact]
    public void Schedule_ExecutesJob()
    {
        using var js = new JobSystem(workerCount: 2);
        bool executed = false;

        var handle = js.Schedule(() => executed = true);
        handle.Complete();

        Assert.True(executed);
    }

    [Fact]
    public void Schedule_WithDependency_ExecutesInOrder()
    {
        using var js = new JobSystem(workerCount: 2);
        var order = new System.Collections.Concurrent.ConcurrentQueue<int>();

        var h1 = js.Schedule(() => { Thread.Sleep(50); order.Enqueue(1); });
        var h2 = js.Schedule(() => { order.Enqueue(2); }, h1);
        h2.Complete();

        // Job 2 must come after Job 1
        var items = order.ToArray();
        Assert.Equal(1, items[0]);
        Assert.Equal(2, items[1]);
    }

    [Fact]
    public void ScheduleParallelFor_ProcessesAllIndices()
    {
        using var js = new JobSystem(workerCount: 4);
        var results = new int[100];

        var handle = js.ScheduleParallelFor(0, 100, i => results[i] = i * 2);
        handle.Complete();

        for (int i = 0; i < 100; i++)
            Assert.Equal(i * 2, results[i]);
    }

    [Fact]
    public void FlushAll_CompletesAllPendingJobs()
    {
        using var js = new JobSystem(workerCount: 2);
        int counter = 0;

        for (int i = 0; i < 10; i++)
            js.Schedule(() => Interlocked.Increment(ref counter));

        js.FlushAll();

        Assert.Equal(10, counter);
    }
}
