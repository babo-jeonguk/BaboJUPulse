namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Owns the long-running task and cancellation resources for one quota refresh loop.
/// It keeps task scheduling, bounded shutdown, and deferred resource disposal out of the
/// policy/state module.
/// </summary>
internal sealed class QuotaRefreshLifetime : IDisposable
{
    private static readonly TimeSpan DefaultShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource _cancellation = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly IDisposable? _ownedResource;
    private readonly object _gate = new();
    private Task? _completion;
    private Task<QuotaRefreshShutdownResult>? _stopTask;
    private bool _started;
    private bool _stopRequested;
    private bool _disposedWake;
    private bool _disposedCancellation;
    private bool _disposedOwnedResource;
    private bool _disposed;

    internal QuotaRefreshLifetime(IDisposable? ownedResource)
    {
        _ownedResource = ownedResource;
    }

    internal CancellationToken Token => _cancellation.Token;

    internal Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _completion ?? Task.CompletedTask;
            }
        }
    }

    internal void SignalWake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    internal Task WaitForSuspendedAsync(CancellationToken cancellationToken) =>
        _wake.WaitAsync(cancellationToken);

    internal async Task<bool> WaitForWakeAsync(
        TimeSpan delay,
        Func<TimeSpan, CancellationToken, Task> delayFactory,
        CancellationToken cancellationToken)
    {
        using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delayTask = delayFactory(delay, waitCancellation.Token);
        var wakeTask = _wake.WaitAsync(waitCancellation.Token);
        var completed = await Task.WhenAny(delayTask, wakeTask).ConfigureAwait(false);
        await waitCancellation.CancelAsync().ConfigureAwait(false);

        if (completed == wakeTask)
        {
            Observe(delayTask);
            await wakeTask.ConfigureAwait(false);
            return true;
        }

        Observe(wakeTask);
        await delayTask.ConfigureAwait(false);
        return false;
    }

    internal void Start(Func<CancellationToken, Task> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (_gate)
        {
            if (_started || _stopRequested)
            {
                throw new InvalidOperationException("Quota refresh can only be started once and cannot restart after stopping.");
            }

            _started = true;
            _completion = Task.Factory.StartNew(
                () => run(_cancellation.Token),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap();
        }
    }

    internal Task<QuotaRefreshShutdownResult> StopAsync(TimeSpan grace, TimeProvider timeProvider)
    {
        if (grace <= TimeSpan.Zero)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(grace, TimeSpan.Zero);
        }

        lock (_gate)
        {
            if (_stopTask is not null)
            {
                return _stopTask;
            }

            if (_disposed)
            {
                return Task.FromResult(QuotaRefreshShutdownResult.Completed);
            }

            _stopRequested = true;
            _stopTask = StopCoreAsync(grace, timeProvider);
            return _stopTask;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stopRequested = true;
            if (_stopTask is not null)
            {
                return;
            }
        }

        var stopTask = StopCoreAsync(DefaultShutdownGrace, TimeProvider.System);
        lock (_gate)
        {
            _stopTask ??= stopTask;
        }
    }

    private async Task<QuotaRefreshShutdownResult> StopCoreAsync(TimeSpan grace, TimeProvider timeProvider)
    {
        await _cancellation.CancelAsync().ConfigureAwait(false);

        Task? completion;
        lock (_gate)
        {
            completion = _completion;
        }

        if (completion is null)
        {
            DisposeResources();
            return QuotaRefreshShutdownResult.Completed;
        }

        var timeout = Task.Delay(grace, timeProvider);
        var finished = await Task.WhenAny(completion, timeout).ConfigureAwait(false);
        if (finished != completion)
        {
            _ = completion.ContinueWith(
                task =>
                {
                    _ = task.Exception;
                    DisposeResources();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return QuotaRefreshShutdownResult.TimedOut;
        }

        var result = completion.IsFaulted
            ? QuotaRefreshShutdownResult.Faulted(completion.Exception?.GetBaseException() ??
                new InvalidOperationException("Quota refresh faulted without an exception."))
            : QuotaRefreshShutdownResult.Completed;
        DisposeResources();
        return result;
    }

    private void DisposeResources()
    {
        if (!_disposedWake)
        {
            _disposedWake = true;
            _wake.Dispose();
        }

        if (!_disposedCancellation)
        {
            _disposedCancellation = true;
            _cancellation.Dispose();
        }

        if (!_disposedOwnedResource)
        {
            _disposedOwnedResource = true;
            _ownedResource?.Dispose();
        }
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
