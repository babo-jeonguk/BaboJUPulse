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
