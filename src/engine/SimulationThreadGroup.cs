using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
///   Shares a failure between the participants of a generated simulation run. Successful ticks reuse the same
///   group. A system failure permanently stops the group, as some systems may already have modified the world.
/// </summary>
public sealed class SimulationThreadGroup : IDisposable
{
    private readonly CancellationTokenSource cancellation = new();
    private ExceptionDispatchInfo? failure;

    public CancellationToken Token => cancellation.Token;

    public void Abort(Exception error)
    {
        // Publish the original error before a peer can observe cancellation and report it as its own failure.
        if (Interlocked.CompareExchange(ref failure, ExceptionDispatchInfo.Capture(error), null) != null)
            return;

        try
        {
            cancellation.Cancel();
        }
        catch (AggregateException)
        {
            // Cancel invokes every callback (including the barrier wake-up) before reporting their errors.
            // The original simulation error takes precedence, and the caller must still join the workers.
        }
    }

    /// <summary>
    ///   Called by the main thread. Even a queued task that has not started yet must exit before we can release
    ///   the simulation. A secondary failure must not short-circuit the join or hide the original error.
    /// </summary>
    public ExceptionDispatchInfo AbortAndWait(Exception error, int startedWorkers, params ReadOnlySpan<Task> workers)
    {
        Abort(error);

        try
        {
            Task.WaitAll(workers[..startedWorkers]);
        }
        catch (AggregateException)
        {
            // WaitAll has observed every accepted task, including faulted and cancelled ones.
        }

        return failure!;
    }

    public void Dispose()
    {
        cancellation.Dispose();
    }
}
