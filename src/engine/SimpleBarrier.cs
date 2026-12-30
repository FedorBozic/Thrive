using System;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>
///   A simple thread synchronization barrier
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 128)]
public class SimpleBarrier
{
    [FieldOffset(0)]
    private readonly int threadCount;

    // remaining participants on the local phase
    [FieldOffset(4)]
    private volatile int remainingParticipants;

    // local phase
    [FieldOffset(64)]
    private volatile int currentPhase;

    [FieldOffset(68)]
    private volatile bool cancelled;

    /// <summary>
    ///   The token belongs to the simulation group and lives as long as the barrier. Cancellation permanently
    ///   ends the run, as a partially completed phase cannot be reused.
    /// </summary>
    public SimpleBarrier(int count, CancellationToken cancellationToken = default)
    {
        threadCount = count;
        remainingParticipants = count;

        // Register once per world. Waiting threads only need to poll the phase, including on ARM where they
        // can sleep until the cancelling thread signals an event.
        if (cancellationToken.CanBeCanceled)
            cancellationToken.UnsafeRegister(static state => ((SimpleBarrier)state!).Cancel(), this);
    }

    public void SignalAndWait()
    {
        // Sample the phase first so a cancellation between these reads cannot be missed.
        int phase = currentPhase;
        if (cancelled)
            throw new OperationCanceledException();

        int remaining = Interlocked.Decrement(ref remainingParticipants);

        if (remaining == 0)
        {
            // we're the manager thread
            remainingParticipants = threadCount;

            // phase change
            Interlocked.Increment(ref currentPhase);
            CPUHelpers.SignalEvent();
        }
        else
        {
            while (currentPhase == phase)
            {
                CPUHelpers.HyperThreadPause();
            }
        }

        if (cancelled)
            throw new OperationCanceledException();
    }

    private void Cancel()
    {
        cancelled = true;
        Interlocked.Increment(ref currentPhase);
        CPUHelpers.SignalEvent();
    }
}
