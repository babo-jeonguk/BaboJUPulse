using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Sampling;

namespace BaboJUPulse.Core.Tests;

public sealed class MetricSamplingTests
{
    [Fact]
    public async Task CollectorDoesNotOverlapItself()
    {
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var collectCalls = 0;
        var active = 0;
        var maxActive = 0;
        using var cancellation = new CancellationTokenSource();

        var loop = new MetricSamplingLoop<int>(
            TimeSpan.FromSeconds(1),
            async cancellationToken =>
            {
                var currentActive = Interlocked.Increment(ref active);
                InterlockedMax(ref maxActive, currentActive);
                var call = Interlocked.Increment(ref collectCalls);
                if (call == 1)
                {
                    firstStarted.TrySetResult();
                    await firstRelease.Task.WaitAsync(cancellationToken);
                }
                else
                {
                    secondStarted.TrySetResult();
                }

                Interlocked.Decrement(ref active);
                return call;
            },
            _ => { },
            (_, _) => Task.CompletedTask);

        var run = loop.RunAsync(cancellation.Token);
        await firstStarted.Task;

        Assert.False(secondStarted.Task.IsCompleted);
        Assert.Equal(1, Volatile.Read(ref active));

        firstRelease.TrySetResult();
        await secondStarted.Task;
        await cancellation.CancelAsync();
        await run;

        Assert.Equal(1, Volatile.Read(ref maxActive));
    }

    [Fact]
    public async Task LateResultAfterCancellationIsNotPublished()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var publishCount = 0;
        using var cancellation = new CancellationTokenSource();

        var loop = new MetricSamplingLoop<int>(
            TimeSpan.FromSeconds(1),
            async _ =>
            {
                started.TrySetResult();
                await release.Task;
                return 42;
            },
            _ => Interlocked.Increment(ref publishCount),
            (_, _) => Task.CompletedTask);

        var run = loop.RunAsync(cancellation.Token);
        await started.Task;
        await cancellation.CancelAsync();
        release.TrySetResult();
        await run;

        Assert.Equal(0, Volatile.Read(ref publishCount));
    }

    [Fact]
    public async Task CancellationStopsTheLoopAndItsDelay()
    {
        var delayStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var publishCount = 0;
        using var cancellation = new CancellationTokenSource();

        var loop = new MetricSamplingLoop<int>(
            TimeSpan.FromSeconds(1),
            _ => Task.FromResult(1),
            _ => Interlocked.Increment(ref publishCount),
            (_, cancellationToken) =>
            {
                delayStarted.TrySetResult();
                return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            });

        var run = loop.RunAsync(cancellation.Token);
        await delayStarted.Task;
        await cancellation.CancelAsync();
        await run;

        Assert.Equal(1, Volatile.Read(ref publishCount));
    }

    [Fact]
    public async Task SynchronousCpuBlockDoesNotDelayRamStartup()
    {
        using var cpuEntered = new ManualResetEventSlim();
        using var cpuRelease = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var ramPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cpuPublishCount = 0;

        var monitor = CreateSynchronousMonitor(
            token =>
            {
                cpuEntered.Set();
                cpuRelease.Wait(token);
                return Task.FromResult(SuccessfulCpuTimes());
            },
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            _ => Interlocked.Increment(ref cpuPublishCount),
            _ => ramPublished.TrySetResult());

        var run = Task.Run(() => monitor.RunAsync(cancellation.Token));
        try
        {
            Assert.True(cpuEntered.Wait(TimeSpan.FromSeconds(5)));
            await ramPublished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, Volatile.Read(ref cpuPublishCount));
        }
        finally
        {
            cpuRelease.Set();
            await cancellation.CancelAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task SynchronousRamBlockDoesNotDelayCpuStartup()
    {
        using var ramEntered = new ManualResetEventSlim();
        using var ramRelease = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var cpuPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ramPublishCount = 0;

        var monitor = CreateSynchronousMonitor(
            _ => Task.FromResult(SuccessfulCpuTimes()),
            token =>
            {
                ramEntered.Set();
                ramRelease.Wait(token);
                return Task.FromResult(SuccessfulMemoryStatus());
            },
            _ => cpuPublished.TrySetResult(),
            _ => Interlocked.Increment(ref ramPublishCount));

        var run = Task.Run(() => monitor.RunAsync(cancellation.Token));
        try
        {
            Assert.True(ramEntered.Wait(TimeSpan.FromSeconds(5)));
            await cpuPublished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, Volatile.Read(ref ramPublishCount));
        }
        finally
        {
            ramRelease.Set();
            await cancellation.CancelAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task UnexpectedCpuFaultPublishesFailedReadingAndIsObserved()
    {
        using var cancellation = new CancellationTokenSource();
        var ramPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cpuReadings = new CpuReadingCollector();
        var ramPublishCount = 0;

        var monitor = CreateSynchronousMonitor(
            UnexpectedCpuFault,
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            cpuReadings.Publish,
            _ =>
            {
                if (Interlocked.Increment(ref ramPublishCount) == 3)
                {
                    ramPublished.TrySetResult();
                    cancellation.Cancel();
                }
            });

        var run = monitor.RunAsync(cancellation.Token);
        try
        {
            await ramPublished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(Volatile.Read(ref ramPublishCount) >= 3);
            cpuReadings.AssertSingleFailedReading();
        }
        finally
        {
            await cancellation.CancelAsync();
        }

        await AssertUnexpectedFaultObserved(run);
    }

    private static Task<CpuTimesReadResult> UnexpectedCpuFault(CancellationToken _) =>
        throw new InvalidOperationException("Unexpected CPU collector defect.");

    private static async Task AssertUnexpectedFaultObserved(Task run) =>
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => run.WaitAsync(TimeSpan.FromSeconds(5)));

    private sealed class CpuReadingCollector
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<CpuUtilizationReading> _readings = new();

        public void Publish(CpuUtilizationReading reading) => _readings.Enqueue(reading);

        public void AssertSingleFailedReading()
        {
            var failed = Assert.Single(_readings);
            Assert.Equal(CpuUtilizationAvailability.Failed, failed.Availability);
        }
    }

    private static readonly DateTimeOffset SampleTime =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static CpuTimesReadResult SuccessfulCpuTimes() =>
        CpuTimesReadResult.Success(new CpuTimes(100, 200, 100, SampleTime));

    private static MemoryStatusReadResult SuccessfulMemoryStatus() =>
        MemoryStatusReadResult.Success(
            new MemoryStatus(16UL * 1024 * 1024 * 1024, 4UL * 1024 * 1024 * 1024, SampleTime));

    private static SystemMetricsMonitor CreateSynchronousMonitor(
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam) =>
        new(
            readCpuTimes,
            readMemoryStatus,
            TimeSpan.FromSeconds(1),
            publishCpu,
            publishRam,
            (_, _) => Task.CompletedTask);

    [Fact]
    public async Task SlowCpuDoesNotBlockRamAndCancellationStopsBoth()
    {
        var cpuStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cpuRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ramPublishCount = 0;
        var cpuPublishCount = 0;
        using var cancellation = new CancellationTokenSource();
        var time = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        var monitor = CreateMonitor(
            cancellation,
            cpuStarted,
            cpuRelease,
            time,
            () => Interlocked.Increment(ref cpuPublishCount),
            () =>
            {
                if (Interlocked.Increment(ref ramPublishCount) == 3)
                {
                    _ = cancellation.CancelAsync();
                }
            });

        var run = monitor.RunAsync(cancellation.Token);
        await cpuStarted.Task;
        await run;

        Assert.Equal(3, Volatile.Read(ref ramPublishCount));
        Assert.Equal(0, Volatile.Read(ref cpuPublishCount));
    }

    private static SystemMetricsMonitor CreateMonitor(
        CancellationTokenSource cancellation,
        TaskCompletionSource cpuStarted,
        TaskCompletionSource cpuRelease,
        DateTimeOffset time,
        Action onCpuPublished,
        Action onRamPublished) =>
        new(
            async cancellationToken =>
            {
                cpuStarted.TrySetResult();
                await cpuRelease.Task.WaitAsync(cancellationToken);
                return CpuTimesReadResult.Success(new CpuTimes(100, 200, 100, time));
            },
            _ => Task.FromResult(MemoryStatusReadResult.Success(
                new MemoryStatus(16UL * 1024 * 1024 * 1024, 4UL * 1024 * 1024 * 1024, time))),
            TimeSpan.FromSeconds(1),
            _ => onCpuPublished(),
            _ => onRamPublished(),
            (_, _) => Task.CompletedTask);

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var original = Interlocked.CompareExchange(ref target, value, current);
            if (original == current)
            {
                return;
            }

            current = original;
        }
    }
}
