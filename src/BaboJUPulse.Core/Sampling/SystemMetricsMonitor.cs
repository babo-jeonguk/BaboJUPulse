using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Core.Sampling;

/// <summary>
/// Runs CPU and RAM sampling as independent loops and publishes each reading through
/// its own callback. A slow or failing CPU read cannot delay the RAM loop, and a
/// cancellation stops both without publishing an in-flight result.
/// </summary>
public sealed class SystemMetricsMonitor : IDisposable
{
    private static readonly TimeSpan DefaultShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly MetricSamplingLoop<CpuUtilizationReading> _cpuLoop;
    private readonly MetricSamplingLoop<RamUsageReading> _ramLoop;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly object _gate = new();
    private Task? _completion;
    private Task<SamplingShutdownResult>? _stopTask;
    private bool _started;
    private bool _stopRequested;
    private int _cancellationDisposed;

    public SystemMetricsMonitor(
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        TimeSpan interval,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(readCpuTimes);
        ArgumentNullException.ThrowIfNull(readMemoryStatus);
        ArgumentNullException.ThrowIfNull(publishCpu);
        ArgumentNullException.ThrowIfNull(publishRam);

        _timeProvider = timeProvider ?? TimeProvider.System;

        var cpuTracker = new CpuUtilizationTracker();
        var ramTracker = new RamUsageTracker();

        _cpuLoop = new MetricSamplingLoop<CpuUtilizationReading>(
            interval,
            async cancellationToken => cpuTracker.Observe(
                await readCpuTimes(cancellationToken).ConfigureAwait(false)),
            publishCpu,
            delay,
            _ => CpuUtilizationReading.Failed(cpuTracker.LastAvailable));

        _ramLoop = new MetricSamplingLoop<RamUsageReading>(
            interval,
            async cancellationToken => ramTracker.Observe(
                await readMemoryStatus(cancellationToken).ConfigureAwait(false)),
            publishRam,
            delay,
            _ => RamUsageReading.Failed(ramTracker.LastAvailable));
    }

    /// <summary>
    /// An unfinished stop operation, exposed so the application can observe a fault
    /// that occurs after <see cref="StopAsync"/> returned a timeout.
    /// </summary>
    public Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _completion ?? Task.CompletedTask;
            }
        }
    }

    /// <summary>
    /// Starts both loops on independent long-running tasks. The synchronous portion of
    /// a native read can therefore block only its own loop, and neither loop can wait
    /// for the other to reach its first await.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_started || _stopRequested)
            {
                throw new InvalidOperationException("Metric sampling can only be started once and cannot restart after stopping.");
            }

            _started = true;
            var cancellationToken = _cancellation.Token;
            var cpu = StartLoop(_cpuLoop, cancellationToken);
            var ram = StartLoop(_ramLoop, cancellationToken);
            _completion = Task.WhenAll(cpu, ram);
        }
    }

    /// <summary>
    /// Requests cancellation asynchronously and waits at most <paramref name="grace"/>
    /// for both loops to finish. The result reports whether completion was observed, a
    /// fault occurred, or uncooperative work outlived the grace period. Work that is
    /// still running keeps ownership of its cancellation source; cleanup is deferred
    /// until it completes, and late publications are suppressed by the loop.
    /// </summary>
    public Task<SamplingShutdownResult> StopAsync(TimeSpan grace)
    {
        if (grace <= TimeSpan.Zero)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(grace, TimeSpan.Zero);
        }

        lock (_gate)
        {
            if (_stopTask is null)
            {
                _stopRequested = true;
                _stopTask = StopCoreAsync(grace);
            }

            return _stopTask;
        }
    }

    /// <summary>
    /// Requests cancellation without blocking. Callers that need completion evidence
    /// use <see cref="StopAsync"/>; this fallback only keeps the owned cancellation
    /// source reachable until running work finishes.
    /// </summary>
    public void Dispose() =>
        _ = StopAsync(DefaultShutdownGrace);

    private async Task<SamplingShutdownResult> StopCoreAsync(TimeSpan grace)
    {
        await _cancellation.CancelAsync().ConfigureAwait(false);

        Task? completion;
        lock (_gate)
        {
            completion = _completion;
        }

        if (completion is null)
        {
            DisposeCancellation();
            return SamplingShutdownResult.Completed;
        }

        using var timeoutCancellation = new CancellationTokenSource();
        var timeout = Task.Delay(grace, _timeProvider, timeoutCancellation.Token);
        var finished = await Task.WhenAny(completion, timeout).ConfigureAwait(false);
        await timeoutCancellation.CancelAsync().ConfigureAwait(false);

        if (finished != completion)
        {
            _ = completion.ContinueWith(
                task =>
                {
                    _ = task.Exception;
                    DisposeCancellation();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return SamplingShutdownResult.TimedOut;
        }

        var result = DescribeCompletion(completion);
        DisposeCancellation();
        return result;
    }

    private static SamplingShutdownResult DescribeCompletion(Task completion)
    {
        if (!completion.IsFaulted)
        {
            return SamplingShutdownResult.Completed;
        }

        var fault = completion.Exception?.GetBaseException() ??
            new InvalidOperationException("Metric sampling faulted without an exception.");
        return SamplingShutdownResult.Faulted(fault);
    }

    private void DisposeCancellation()
    {
        if (Interlocked.Exchange(ref _cancellationDisposed, 1) == 0)
        {
            _cancellation.Dispose();
        }
    }

    private static Task StartLoop<T>(MetricSamplingLoop<T> loop, CancellationToken cancellationToken) =>
        Task.Factory.StartNew(
            () => loop.RunAsync(cancellationToken),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
}
