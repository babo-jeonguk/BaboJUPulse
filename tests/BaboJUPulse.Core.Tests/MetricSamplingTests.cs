using BaboJUPulse.Core.Sampling;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Core.Tests;

public sealed class MetricSamplingTests
{
    private static readonly DateTimeOffset SampleTime =
        new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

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
        var ramPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cpuPublishCount = 0;

        using var monitor = CreateMonitor(
            token =>
            {
                cpuEntered.Set();
                cpuRelease.Wait(token);
                return Task.FromResult(SuccessfulCpuTimes());
            },
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            _ => Interlocked.Increment(ref cpuPublishCount),
            _ => ramPublished.TrySetResult());

        monitor.Start();
        try
        {
            Assert.True(cpuEntered.Wait(TimeSpan.FromSeconds(5)));
            await ramPublished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, Volatile.Read(ref cpuPublishCount));
        }
        finally
        {
            cpuRelease.Set();
            await AssertCompleted(monitor);
        }
    }

    [Fact]
    public async Task SynchronousRamBlockDoesNotDelayCpuStartup()
    {
        using var ramEntered = new ManualResetEventSlim();
        using var ramRelease = new ManualResetEventSlim();
        var cpuPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ramPublishCount = 0;

        using var monitor = CreateMonitor(
            _ => Task.FromResult(SuccessfulCpuTimes()),
            token =>
            {
                ramEntered.Set();
                ramRelease.Wait(token);
                return Task.FromResult(SuccessfulMemoryStatus());
            },
            _ => cpuPublished.TrySetResult(),
            _ => Interlocked.Increment(ref ramPublishCount));

        monitor.Start();
        try
        {
            Assert.True(ramEntered.Wait(TimeSpan.FromSeconds(5)));
            await cpuPublished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, Volatile.Read(ref ramPublishCount));
        }
        finally
        {
            ramRelease.Set();
            await AssertCompleted(monitor);
        }
    }

    [Fact]
    public async Task UnexpectedCpuFaultPublishesFailedReadingAndIsObserved()
    {
        var signals = new PublicationSignals();
        var cpuReadings = new CpuReadingCollector();
        var defect = new InvalidOperationException("Unexpected CPU collector defect.");
        var ramPublications = 0;

        using var monitor = CreateMonitor(
            _ => throw defect,
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            reading =>
            {
                cpuReadings.Publish(reading);
                signals.PublishCpu(reading);
            },
            reading =>
            {
                if (++ramPublications == 3)
                {
                    signals.PublishRam(reading);
                }
            },
            (_, token) => ramPublications < 3
                ? signals.Cpu.WaitAsync(token)
                : Task.Delay(Timeout.InfiniteTimeSpan, token));

        monitor.Start();
        await GpuMonitorAssertions.WaitForCpuAndRam(signals);
        await AssertFaulted(monitor, defect);
        cpuReadings.AssertSingleFailedReading();
    }

    [Fact]
    public async Task SlowCpuDoesNotBlockRamAndCancellationStopsBoth()
    {
        var cpuStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cpuRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ramPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ramPublishCount = 0;
        var cpuPublishCount = 0;

        using var monitor = CreateMonitor(
            async cancellationToken =>
            {
                cpuStarted.TrySetResult();
                await cpuRelease.Task.WaitAsync(cancellationToken);
                return SuccessfulCpuTimes();
            },
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            _ => Interlocked.Increment(ref cpuPublishCount),
            _ =>
            {
                if (Interlocked.Increment(ref ramPublishCount) == 3)
                {
                    ramPublished.TrySetResult();
                }
            });

        monitor.Start();
        await cpuStarted.Task;
        await ramPublished.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await AssertCompleted(monitor);

        Assert.True(Volatile.Read(ref ramPublishCount) >= 3);
        Assert.Equal(0, Volatile.Read(ref cpuPublishCount));
    }

    [Fact]
    public async Task StopIsIdempotentAndCompletesCooperativeWork()
    {
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var monitor = CreateMonitor(
            _ => Task.FromResult(SuccessfulCpuTimes()),
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            _ => published.TrySetResult(),
            _ => { },
            (_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));

        monitor.Start();
        await published.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var first = monitor.StopAsync(TimeSpan.FromSeconds(5));
        var second = monitor.StopAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(SamplingShutdownOutcome.Completed, (await first).Outcome);
        Assert.Equal(SamplingShutdownOutcome.Completed, (await second).Outcome);
        await monitor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task StopBeforeStartCompletesWithoutSampling()
    {
        var publishCount = 0;
        using var monitor = CreateMonitor(
            _ => Task.FromResult(SuccessfulCpuTimes()),
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            _ => Interlocked.Increment(ref publishCount),
            _ => Interlocked.Increment(ref publishCount));

        await AssertCompleted(monitor);

        Assert.Equal(0, Volatile.Read(ref publishCount));
        AssertCannotRestart(monitor);
    }

    [Fact]
    public async Task UncooperativeReadTimesOutWithoutReleasingItsCancellationSource()
    {
        using var readEntered = new ManualResetEventSlim();
        using var readRelease = new ManualResetEventSlim();
        var time = new ManualTimeProvider(SampleTime);
        using var monitor = CreateMonitor(
            cancellationToken =>
            {
                readEntered.Set();
                readRelease.Wait(CancellationToken.None);
                cancellationToken.Register(static () => { });
                return Task.FromResult(SuccessfulCpuTimes());
            },
            _ => Task.FromResult(SuccessfulMemoryStatus()),
            _ => { },
            _ => { },
            timeProvider: time);

        monitor.Start();
        try
        {
            Assert.True(readEntered.Wait(TimeSpan.FromSeconds(5)));
            await AssertTimedOut(monitor, time);
        }
        finally
        {
            readRelease.Set();
        }

        await monitor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await AssertTimedOut(monitor, time);
    }

    private static async Task AssertCompleted(SystemMetricsMonitor monitor)
    {
        var result = await monitor.StopAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SamplingShutdownOutcome.Completed, result.Outcome);
    }

    private static async Task AssertFaulted(SystemMetricsMonitor monitor, Exception defect)
    {
        var result = await monitor.StopAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SamplingShutdownOutcome.Faulted, result.Outcome);
        Assert.Same(defect, result.Fault);
    }

    private static async Task AssertTimedOut(SystemMetricsMonitor monitor, ManualTimeProvider time)
    {
        var stop = monitor.StopAsync(TimeSpan.FromSeconds(2));
        time.Advance(TimeSpan.FromSeconds(2));
        var result = await stop.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SamplingShutdownOutcome.TimedOut, result.Outcome);
    }

    private static void AssertCannotRestart(SystemMetricsMonitor monitor) =>
        Assert.Throws<InvalidOperationException>(monitor.Start);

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

    private static CpuTimesReadResult SuccessfulCpuTimes() =>
        CpuTimesReadResult.Success(new CpuTimes(100, 200, 100, SampleTime));

    private static MemoryStatusReadResult SuccessfulMemoryStatus() =>
        MemoryStatusReadResult.Success(
            new MemoryStatus(16UL * 1024 * 1024 * 1024, 4UL * 1024 * 1024 * 1024, SampleTime));

    private static SystemMetricsMonitor CreateMonitor(
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        TimeProvider? timeProvider = null) =>
        new(
            readCpuTimes,
            readMemoryStatus,
            TimeSpan.FromSeconds(1),
            publishCpu,
            publishRam,
            delay ?? ((_, _) => Task.CompletedTask),
            timeProvider);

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
