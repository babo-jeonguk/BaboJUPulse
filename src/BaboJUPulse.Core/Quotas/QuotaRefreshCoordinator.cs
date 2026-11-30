namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Owns the refresh policy for one account. It runs at most one read at a time,
/// coalesces additional requests while a read is in flight, applies jittered scheduled
/// and transient backoff, retains the last successful observation, and suppresses a
/// late result after the account is stopped. A provider-specific detail does not cross
/// this boundary.
/// </summary>
public sealed class QuotaRefreshCoordinator : IDisposable
{
    private static readonly TimeSpan DefaultShutdownGrace = TimeSpan.FromSeconds(2);

    private QuotaAccount _account;
    private readonly IQuotaProvider _provider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly TimeProvider _timeProvider;
    private readonly Action<QuotaAccountState> _publish;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<double> _jitterSample;
    private readonly QuotaRefreshStateStore _state = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _cancellation = new();
    private readonly object _gate = new();
    private bool _started;
    private bool _stopRequested;
    private bool _disposedWake;
    private bool _disposedCancellation;
    private bool _disposed;
    private Task? _completion;
    private Task<QuotaRefreshShutdownResult>? _stopTask;

    public QuotaRefreshCoordinator(
        QuotaAccount account,
        IQuotaProvider provider,
        QuotaRefreshPolicy policy,
        TimeProvider timeProvider,
        Action<QuotaAccountState> publish,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<double>? jitterSample = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(publish);

        if (provider.ProviderId != account.ProviderId)
        {
            throw new ArgumentException("The provider does not match the account provider.", nameof(provider));
        }

        _account = account;
        _provider = provider;
        _policy = policy;
        _timeProvider = timeProvider;
        _publish = publish;
        _delay = delay ?? ((duration, cancellationToken) => Task.Delay(duration, timeProvider, cancellationToken));
        _jitterSample = jitterSample ?? Random.Shared.NextDouble;
    }

    public QuotaAccount Account => _account;

    public QuotaRefreshPolicy Policy => _policy;

    /// <summary>
    /// Replaces the display-only account metadata, for example after an alias change.
    /// It does not read the provider or alter the retained observation.
    /// </summary>
    public void UpdateAccount(QuotaAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (account.ProviderId != _provider.ProviderId)
        {
            throw new ArgumentException("The account provider does not match the refresh provider.", nameof(account));
        }

        lock (_gate)
        {
            _account = account;
        }

        Publish(GetState());
    }

    /// <summary>
    /// Starts the account loop and publishes an initial waiting state.
    /// </summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_started || _stopRequested)
            {
                throw new InvalidOperationException("Quota refresh can only be started once and cannot restart after stopping.");
            }

            _started = true;
            _completion = Task.Factory.StartNew(
                () => RunAsync(_cancellation.Token),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap();
        }

        Publish(GetState());
    }

    /// <summary>
    /// Requests a refresh. Returns false when the request is coalesced into an in-flight
    /// read, blocked by the manual minimum age, blocked by transient backoff, or blocked
    /// by an auth/mismatch suspension.
    /// </summary>
    public bool RequestRefresh(QuotaRefreshTrigger trigger)
    {
        lock (_gate)
        {
            if (!_started || _stopRequested || _state.IsSuspended)
            {
                return false;
            }

            var now = _timeProvider.GetUtcNow();
            if (trigger is QuotaRefreshTrigger.Manual or QuotaRefreshTrigger.PopupOpen &&
                !_state.CanManualRefresh(now, _policy.MinimumManualRefreshAge))
            {
                return false;
            }

            if (_state.IsRefreshInFlight)
            {
                return false;
            }
        }

        SignalWake();
        return true;
    }

    /// <summary>
    /// Returns the current state with freshness evaluated at the current time.
    /// </summary>
    public QuotaAccountState GetState() => _state.GetState(_account, _timeProvider.GetUtcNow(), _policy.StaleAfter);

    /// <summary>
    /// Requests cancellation and waits at most <paramref name="grace"/> for the loop to
    /// finish. A timed-out result does not claim that the work or its resources were
    /// released; the late result is still suppressed by the stop request.
    /// </summary>
    public Task<QuotaRefreshShutdownResult> StopAsync(TimeSpan grace)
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

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ = StopAsync(DefaultShutdownGrace);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (_state.IsSuspended)
                {
                    await _wake.WaitAsync(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                await RefreshOnceAsync(cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var delay = _state.NextRefreshAt is { } next
                    ? next - _timeProvider.GetUtcNow()
                    : TimeSpan.Zero;
                if (delay <= TimeSpan.Zero)
                {
                    continue;
                }

                _ = await WaitForWakeAsync(delay, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task RefreshOnceAsync(CancellationToken cancellationToken)
    {
        var attemptAt = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_stopRequested)
            {
                return;
            }
        }

        Publish(_state.MarkRefreshing(_account, attemptAt, _policy.StaleAfter));

        QuotaReadResult result;
        try
        {
            result = await ReadWithTimeoutAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            _state.MarkReadFinished();
            throw;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            _state.MarkReadFinished();
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var state = result.Observation is { } observation
            ? _state.ApplySuccess(_account, observation, now, _policy, _jitterSample, _policy.StaleAfter)
            : _state.ApplyFailure(
                _account,
                result.Failure ?? new QuotaReadFailure(QuotaFailureKind.Transient),
                now,
                _policy,
                _jitterSample,
                _policy.StaleAfter);
        Publish(state);
    }

    private async Task<QuotaReadResult> ReadWithTimeoutAsync(CancellationToken cancellationToken)
    {
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var readTask = _provider.ReadQuotaAsync(_account, timeoutCancellation.Token);
        var timeoutTask = Task.Delay(_policy.ReadTimeout, _timeProvider, timeoutCancellation.Token);

        var finished = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);
        if (finished == readTask)
        {
            await timeoutCancellation.CancelAsync().ConfigureAwait(false);
            return await readTask.ConfigureAwait(false);
        }

        await timeoutCancellation.CancelAsync().ConfigureAwait(false);
        await ObserveCleanupAsync(readTask).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
    }

    private async Task ObserveCleanupAsync(Task task)
    {
        var cleanupTimeout = Task.Delay(DefaultShutdownGrace, _timeProvider);
        var finished = await Task.WhenAny(task, cleanupTimeout).ConfigureAwait(false);
        if (finished != task)
        {
            Observe(task);
            return;
        }

        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<bool> WaitForWakeAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delayTask = _delay(delay, waitCancellation.Token);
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

    private void Publish(QuotaAccountState state)
    {
        lock (_gate)
        {
            if (_stopRequested)
            {
                return;
            }

            _publish(state);
        }
    }

    private void SignalWake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    private async Task<QuotaRefreshShutdownResult> StopCoreAsync(TimeSpan grace)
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

        var timeout = Task.Delay(grace, _timeProvider);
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
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
