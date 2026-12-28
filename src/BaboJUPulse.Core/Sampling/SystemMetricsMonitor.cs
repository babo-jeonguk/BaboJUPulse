using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Core.Sampling;

/// <summary>
/// Runs CPU, RAM, and optional GPU sampling as independent loops and publishes each
/// reading through its own callback. A slow or failing collector cannot delay its
/// siblings, and cancellation stops all loops without publishing an in-flight result.
/// </summary>
public sealed class SystemMetricsMonitor : IDisposable
{
    private static readonly TimeSpan DefaultShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly MetricSamplingLoop<CpuUtilizationReading> _cpuLoop;
    private readonly MetricSamplingLoop<RamUsageReading> _ramLoop;
    private readonly MetricSamplingLoop<GpuMetricsReading>? _gpuLoop;
    private readonly IDisposable? _ownedGpuResource;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly object _gate = new();
    private Task? _completion;
    private Task<SamplingShutdownResult>? _stopTask;
    private bool _started;
    private bool _stopRequested;
    private int _cancellationDisposed;
    private int _gpuResourceDisposed;

    public SystemMetricsMonitor(
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        TimeSpan interval,
        Action<CpuUtilizationReading> publishCpu,
        Action<RamUsageReading> publishRam,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        TimeProvider? timeProvider = null,
        Func<CancellationToken, Task<GpuAcquisitionResult>>? readGpu = null,
        Action<GpuMetricsReading>? publishGpu = null,
        TimeSpan? gpuInterval = null,
        IDisposable? ownedGpuResource = null)
    {
        ArgumentNullException.ThrowIfNull(readCpuTimes);
        ArgumentNullException.ThrowIfNull(readMemoryStatus);
        ArgumentNullException.ThrowIfNull(publishCpu);
        ArgumentNullException.ThrowIfNull(publishRam);

        if ((readGpu is null) != (publishGpu is null))
        {
            throw new ArgumentException("A GPU read and publish callback must be supplied together.");
        }

        _timeProvider = timeProvider ?? TimeProvider.System;
        _ownedGpuResource = ownedGpuResource;
        _cpuLoop = CreateCpuLoop(interval, readCpuTimes, publishCpu, delay);
        _ramLoop = CreateRamLoop(interval, readMemoryStatus, publishRam, delay);

        if (readGpu is not null && publishGpu is not null)
        {
            _gpuLoop = CreateGpuLoop(gpuInterval ?? TimeSpan.FromSeconds(2), readGpu, publishGpu, delay);
        }
    }

    private static MetricSamplingLoop<CpuUtilizationReading> CreateCpuLoop(
        TimeSpan interval,
        Func<CancellationToken, Task<CpuTimesReadResult>> readCpuTimes,
        Action<CpuUtilizationReading> publishCpu,
        Func<TimeSpan, CancellationToken, Task>? delay)
    {
        var tracker = new CpuUtilizationTracker();
        return new MetricSamplingLoop<CpuUtilizationReading>(
            interval,
            async cancellationToken => tracker.Observe(
                await readCpuTimes(cancellationToken).ConfigureAwait(false)),
            publishCpu,
            delay,
            _ => CpuUtilizationReading.Failed(tracker.LastAvailable));
    }

    private static MetricSamplingLoop<RamUsageReading> CreateRamLoop(
        TimeSpan interval,
        Func<CancellationToken, Task<MemoryStatusReadResult>> readMemoryStatus,
        Action<RamUsageReading> publishRam,
        Func<TimeSpan, CancellationToken, Task>? delay)
    {
        var tracker = new RamUsageTracker();
        return new MetricSamplingLoop<RamUsageReading>(
            interval,
            async cancellationToken => tracker.Observe(
                await readMemoryStatus(cancellationToken).ConfigureAwait(false)),
            publishRam,
            delay,
            _ => RamUsageReading.Failed(tracker.LastAvailable));
    }

    private static MetricSamplingLoop<GpuMetricsReading> CreateGpuLoop(
        TimeSpan interval,
        Func<CancellationToken, Task<GpuAcquisitionResult>> readGpu,
        Action<GpuMetricsReading> publishGpu,
        Func<TimeSpan, CancellationToken, Task>? delay)
    {
        var tracker = new GpuMetricsTracker();
        return new MetricSamplingLoop<GpuMetricsReading>(
            interval,
            async cancellationToken => tracker.Observe(
                await readGpu(cancellationToken).ConfigureAwait(false)),
            publishGpu,
            delay,
            _ => tracker.CreateUnexpectedFailureReading());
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
    /// Starts every configured loop on an independent long-running task. The synchronous
    /// portion of a native read can therefore block only its own loop, and no loop can
    /// wait for another to reach its first await.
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
            _completion = _gpuLoop is null
                ? Task.WhenAll(cpu, ram)
                : Task.WhenAll(cpu, ram, StartLoop(_gpuLoop, cancellationToken));
        }
    }

    /// <summary>
    /// Requests cancellation asynchronously and waits at most <paramref name="grace"/>
    /// for all loops to finish. The result reports whether completion was observed, a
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
            DisposeOwnedGpuResource();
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
                    DisposeOwnedGpuResource();
                    DisposeCancellation();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return SamplingShutdownResult.TimedOut;
        }

        var result = DescribeCompletion(completion);
        DisposeOwnedGpuResource();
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

    private void DisposeOwnedGpuResource()
    {
        if (Interlocked.Exchange(ref _gpuResourceDisposed, 1) == 0)
        {
            _ownedGpuResource?.Dispose();
        }
    }

    private static Task StartLoop<T>(MetricSamplingLoop<T> loop, CancellationToken cancellationToken) =>
        Task.Factory.StartNew(
            () => loop.RunAsync(cancellationToken),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
}
