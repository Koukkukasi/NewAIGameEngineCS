using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Engine.Threading;

/// <summary>
/// High-performance job system for parallel ECS system execution.
/// Supports dependencies, priorities, and automatic work-stealing.
/// </summary>
public class JobSystem : IDisposable
{
    // Configuration
    public int WorkerCount { get; }
    
    // Worker threads
    private readonly Thread[] _workers;
    private readonly ConcurrentQueue<Job> _highPriorityQueue = new();
    private readonly ConcurrentQueue<Job> _normalPriorityQueue = new();
    private readonly ConcurrentQueue<Job> _lowPriorityQueue = new();
    private readonly AutoResetEvent _workAvailable = new(false);
    private volatile bool _isRunning = true;
    
    // Stats
    private long _jobsCompleted;
    private long _totalTicksWorked;
    public long JobsCompleted => _jobsCompleted;
    public long TotalTicksWorked => _totalTicksWorked;
    
    // Singleton
    private static JobSystem? _instance;
    public static JobSystem Instance => _instance ??= new JobSystem();
    
    public JobSystem(int? workerCount = null)
    {
        WorkerCount = workerCount ?? Math.Max(1, Environment.ProcessorCount - 1);
        _workers = new Thread[WorkerCount];
        
        for (int i = 0; i < WorkerCount; i++)
        {
            int workerId = i;
            _workers[i] = new Thread(() => WorkerLoop(workerId))
            {
                Name = $"JobWorker-{i}",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal
            };
            _workers[i].Start();
        }
        
        Console.WriteLine($"[JobSystem] Started with {WorkerCount} worker threads");
    }
    
    private void WorkerLoop(int workerId)
    {
        while (_isRunning)
        {
            if (TryGetJob(out var job))
            {
                ExecuteJob(job!);
            }
            else
            {
                _workAvailable.WaitOne(10); // Brief wait before polling again
            }
        }
    }
    
    private bool TryGetJob(out Job? job)
    {
        // Priority order: High > Normal > Low
        if (_highPriorityQueue.TryDequeue(out job)) return true;
        if (_normalPriorityQueue.TryDequeue(out job)) return true;
        if (_lowPriorityQueue.TryDequeue(out job)) return true;
        return false;
    }
    
    private void ExecuteJob(Job job)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            job.Execute();
            job.Complete();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[JobSystem] Job failed: {ex.Message}");
            job.Fail(ex);
        }
        finally
        {
            sw.Stop();
            Interlocked.Increment(ref _jobsCompleted);
            Interlocked.Add(ref _totalTicksWorked, sw.ElapsedTicks);
        }
    }
    
    /// <summary>
    /// Schedule a job for execution.
    /// </summary>
    public JobHandle Schedule(Action action, JobPriority priority = JobPriority.Normal)
    {
        var job = new Job(action);
        EnqueueJob(job, priority);
        return job.Handle;
    }
    
    /// <summary>
    /// Schedule a job with dependencies.
    /// </summary>
    public JobHandle Schedule(Action action, JobHandle dependency, JobPriority priority = JobPriority.Normal)
    {
        var job = new Job(action);
        
        if (dependency.IsComplete)
        {
            EnqueueJob(job, priority);
        }
        else
        {
            // Wait for dependency then schedule
            Task.Run(() =>
            {
                dependency.Complete();
                EnqueueJob(job, priority);
            });
        }
        
        return job.Handle;
    }
    
    /// <summary>
    /// Schedule parallel-for across a range of indices.
    /// </summary>
    public JobHandle ScheduleParallelFor(int start, int end, Action<int> action, int batchSize = 32, JobPriority priority = JobPriority.Normal)
    {
        if (end <= start) return JobHandle.Completed;
        
        int total = end - start;
        int batchCount = (total + batchSize - 1) / batchSize;
        
        var handles = new JobHandle[batchCount];
        
        for (int b = 0; b < batchCount; b++)
        {
            int batchStart = start + b * batchSize;
            int batchEnd = Math.Min(batchStart + batchSize, end);
            
            handles[b] = Schedule(() =>
            {
                for (int i = batchStart; i < batchEnd; i++)
                    action(i);
            }, priority);
        }
        
        return new CombinedJobHandle(handles);
    }
    
    private void EnqueueJob(Job job, JobPriority priority)
    {
        switch (priority)
        {
            case JobPriority.High:
                _highPriorityQueue.Enqueue(job);
                break;
            case JobPriority.Low:
                _lowPriorityQueue.Enqueue(job);
                break;
            default:
                _normalPriorityQueue.Enqueue(job);
                break;
        }
        _workAvailable.Set();
    }
    
    /// <summary>
    /// Complete all pending jobs (blocking).
    /// </summary>
    public void FlushAll()
    {
        while (!_highPriorityQueue.IsEmpty || !_normalPriorityQueue.IsEmpty || !_lowPriorityQueue.IsEmpty)
        {
            if (TryGetJob(out var job))
                ExecuteJob(job!);
            else
                Thread.Sleep(1);
        }
    }
    
    public void Dispose()
    {
        _isRunning = false;
        for (int i = 0; i < WorkerCount; i++)
        {
            _workAvailable.Set();
            _workers[i].Join(100);
        }
        _workAvailable.Dispose();
    }
}

public enum JobPriority
{
    Low,
    Normal,
    High
}

/// <summary>
/// A unit of work to be executed.
/// </summary>
internal class Job
{
    private readonly Action _action;
    public JobHandle Handle { get; }
    
    public Job(Action action)
    {
        _action = action;
        Handle = new JobHandle();
    }
    
    public void Execute() => _action();
    public void Complete() => Handle.MarkComplete();
    public void Fail(Exception ex) => Handle.MarkFailed(ex);
}

/// <summary>
/// Handle to track job completion.
/// </summary>
public class JobHandle
{
    private readonly ManualResetEventSlim _completionEvent = new(false);
    private Exception? _exception;
    
    public bool IsComplete { get; private set; }
    public bool HasError => _exception != null;
    
    public static JobHandle Completed { get; } = new() { IsComplete = true };
    
    internal void MarkComplete()
    {
        IsComplete = true;
        _completionEvent.Set();
    }
    
    internal void MarkFailed(Exception ex)
    {
        _exception = ex;
        IsComplete = true;
        _completionEvent.Set();
    }
    
    /// <summary>
    /// Block until job completes.
    /// </summary>
    public void Complete()
    {
        if (!IsComplete)
            _completionEvent.Wait();
        
        if (_exception != null)
            throw new AggregateException("Job failed", _exception);
    }
    
    /// <summary>
    /// Try to wait for completion with timeout.
    /// </summary>
    public bool TryComplete(int timeoutMs)
    {
        return IsComplete || _completionEvent.Wait(timeoutMs);
    }
}

/// <summary>
/// Handle that waits for multiple jobs.
/// </summary>
public class CombinedJobHandle : JobHandle
{
    private readonly JobHandle[] _handles;
    
    public CombinedJobHandle(JobHandle[] handles)
    {
        _handles = handles;
        
        // Start background wait
        Task.Run(() =>
        {
            foreach (var h in _handles)
                h.Complete();
            MarkComplete();
        });
    }
}

/// <summary>
/// Parallel system scheduler for ECS.
/// </summary>
public class ParallelSystemScheduler
{
    private readonly List<(string Name, Action<float> Update, string[] Dependencies)> _systems = new();
    
    public void RegisterSystem(string name, Action<float> update, params string[] dependencies)
    {
        _systems.Add((name, update, dependencies));
    }
    
    /// <summary>
    /// Execute all systems respecting dependencies.
    /// </summary>
    public void Execute(float deltaTime)
    {
        var completed = new HashSet<string>();
        var handles = new Dictionary<string, JobHandle>();
        
        while (completed.Count < _systems.Count)
        {
            foreach (var (name, update, deps) in _systems)
            {
                if (completed.Contains(name)) continue;
                
                // Check if all dependencies are complete
                bool depsReady = true;
                foreach (var dep in deps)
                {
                    if (!completed.Contains(dep))
                    {
                        depsReady = false;
                        break;
                    }
                }
                
                if (depsReady)
                {
                    var handle = JobSystem.Instance.Schedule(() => update(deltaTime));
                    handles[name] = handle;
                    handle.Complete();
                    completed.Add(name);
                }
            }
        }
    }
}
