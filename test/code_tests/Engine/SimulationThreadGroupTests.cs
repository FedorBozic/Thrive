namespace ThriveTest.Engine.Tests;

using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public class SimulationThreadGroupTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(true, 8)]
    [InlineData(false, 8)]
    public async Task Failure_ReleasesPartnerAndPreservesOriginalException(bool workerFails, int completedPhases)
    {
        using var group = new SimulationThreadGroup();
        var barrier = new SimpleBarrier(2, group.Token);
        var failure = new InvalidOperationException("System failed between phases");

        void RunSystems(bool fail)
        {
            for (int i = 0; i < completedPhases; ++i)
                barrier.SignalAndWait();

            if (fail)
                throw failure;

            barrier.SignalAndWait();
        }

        var worker = Task.Run(() =>
        {
            try
            {
                RunSystems(workerFails);
            }
            catch (Exception e)
            {
                group.Abort(e);
            }
        });

        // Run the caller separately too, so a broken barrier fails the test instead of blocking the suite.
        var caller = Task.Run(() =>
        {
            try
            {
                RunSystems(!workerFails);
            }
            catch (Exception e)
            {
                group.AbortAndWait(e, 1, worker).Throw();
            }
        });

        var reported = await Assert.ThrowsAsync<InvalidOperationException>(() => caller.WaitAsync(Timeout));
        Assert.Same(failure, reported);
        Assert.True(worker.IsCompletedSuccessfully);
        Assert.Throws<OperationCanceledException>(() => barrier.SignalAndWait());
    }

    [Fact]
    public async Task SubmissionFailure_WaitsForAcceptedWorkerOnly()
    {
        using var group = new SimulationThreadGroup();
        var failure = new InvalidOperationException("Could not queue the second worker");
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unsubmitted = new Task(() => { });
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = group.Token.Register(() => cancelled.SetResult());

        var caller = Task.Run(() => group.AbortAndWait(failure, 1, accepted.Task, unsubmitted));
        await cancelled.Task.WaitAsync(Timeout);
        Assert.False(caller.IsCompleted);
        accepted.SetResult();

        var reported = await caller.WaitAsync(Timeout);
        Assert.Same(failure, reported.SourceException);
        Assert.Equal(TaskStatus.Created, unsubmitted.Status);
    }

    [Fact]
    public async Task SecondaryFailures_DoNotSkipRemainingWorkersOrReplaceTheFirstError()
    {
        using var group = new SimulationThreadGroup();
        var failure = new InvalidOperationException("Main system failed");
        var faulted = Task.FromException(new ArgumentException("Worker failed during cleanup"));
        var cancelled = Task.FromCanceled(new CancellationToken(true));
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aborting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = group.Token.Register(() =>
        {
            aborting.SetResult();
            throw new InvalidOperationException("Cancellation callback failed");
        });

        var caller = Task.Run(() => group.AbortAndWait(failure, 3, faulted, cancelled, pending.Task));
        await aborting.Task.WaitAsync(Timeout);
        Assert.False(caller.IsCompleted);
        pending.SetResult();

        var reported = await caller.WaitAsync(Timeout);
        Assert.Same(failure, reported.SourceException);
    }

    [Fact]
    public async Task SuccessfulRuns_ReuseAllBarrierPhases()
    {
        using var group = new SimulationThreadGroup();
        var barrier = new SimpleBarrier(2, group.Token);
        int visits = 0;

        void RunSystems()
        {
            for (int i = 1; i <= 100; ++i)
            {
                Interlocked.Increment(ref visits);
                barrier.SignalAndWait();
                Assert.Equal(2 * i, Volatile.Read(ref visits));
                barrier.SignalAndWait();
            }
        }

        await Task.WhenAll(Task.Run(RunSystems), Task.Run(RunSystems)).WaitAsync(Timeout);
        Assert.False(group.Token.IsCancellationRequested);
    }
}
