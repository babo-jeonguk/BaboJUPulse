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
    private QuotaAccount _account;
    private readonly IQuotaProvider _provider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly TimeProvider _timeProvider;
    private readonly Action<QuotaAccountState> _publish;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<double> _jitterSample;
    private readonly Func<CancellationToken, Task<IDisposable>>? _acquireOperationLease;
    private readonly QuotaRefreshStateStore _state = new();
    private readonly QuotaRefreshLifetime _lifetime;
    private readonly object _gate = new();
    private OutstandingRead? _outstandingRead;
    private bool _started;
    private bool _stopRequested;
    private bool _disposed;

    public QuotaRefreshCoordinator(
        QuotaAccount account,
        IQuotaProvider provider,
        QuotaRefreshPolicy policy,
        TimeProvider timeProvider,
        Action<QuotaAccountState> publish,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<double>? jitterSample = null,
        IDisposable? ownedResource = null,
        Func<CancellationToken, Task<IDisposable>>? acquireOperationLease = null)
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
        _acquireOperationLease = acquireOperationLease;
        _lifetime = new QuotaRefreshLifetime(ownedResource);
    }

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
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_gate)
        {
            if (_started || _stopRequested)
            {
                throw new InvalidOperationException("Quota refresh can only be started once and cannot restart after stopping.");
            }

            _started = true;
            _lifetime.Start(RunAsync);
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

            if (_state.IsRefreshInFlight || IsOutstandingReadActiveLocked())
            {
                return false;
            }
        }

        _lifetime.SignalWake();
        return true;
    }

    /// <summary>
    /// Returns the current state with freshness and manual-refresh availability
    /// evaluated at the current time.
    /// </summary>
    public QuotaAccountState GetState()
    {
        var now = _timeProvider.GetUtcNow();
        var state = _state.GetState(_account, now, _policy.StaleAfter);
        var canRequest = _started &&
            !_stopRequested &&
            !state.IsSuspended &&
            !_state.IsRefreshInFlight &&
            !IsOutstandingReadActiveLocked() &&
            _state.CanManualRefresh(now, _policy.MinimumManualRefreshAge);
        return state with { CanRequestManualRefresh = canRequest };
    }

    /// <summary>
    /// The refresh loop completion. It completes only after any outstanding provider
    /// read has finished, so owned resources are not released before the work ends.
    /// </summary>
    public Task Completion => _lifetime.Completion;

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
            _stopRequested = true;
        }

        _lifetime.SignalWake();
        return _lifetime.StopAsync(grace, _timeProvider);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await WaitForOutstandingReadAsync().ConfigureAwait(false);
                if (_state.IsSuspended)
                {
                    await _lifetime.WaitForSuspendedAsync(cancellationToken).ConfigureAwait(false);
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

                _ = await _lifetime.WaitForWakeAsync(delay, _delay, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            await WaitForOutstandingReadAsync().ConfigureAwait(false);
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

        var result = await ReadWithTimeoutAsync(cancellationToken).ConfigureAwait(false);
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
        CancellationTokenSource? timeoutCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var cancellation = timeoutCancellation;
        IDisposable? operationLease = null;
        try
        {
            if (_acquireOperationLease is not null)
            {
                operationLease = await _acquireOperationLease(cancellationToken).ConfigureAwait(false);
            }

            var readTask = ReadProviderAsync(cancellation.Token);
            ReleaseLeaseWhenReadCompletes(readTask, operationLease);
            operationLease = null;
            var timeoutTask = Task.Delay(_policy.ReadTimeout, _timeProvider, cancellation.Token);

            var finished = await Task.WhenAny(readTask, timeoutTask).ConfigureAwait(false);
            if (finished == readTask)
            {
                await cancellation.CancelAsync().ConfigureAwait(false);
                if (readTask.IsFaulted)
                {
                    _ = readTask.Exception;
                    return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
                }

                if (readTask.IsCanceled)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
                }

                return await readTask.ConfigureAwait(false);
            }

            await cancellation.CancelAsync().ConfigureAwait(false);
            if (!await ObserveCleanupAsync(readTask).ConfigureAwait(false))
            {
                lock (_gate)
                {
                    _outstandingRead = new OutstandingRead(readTask, cancellation);
                }

                timeoutCancellation = null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Transient));
        }
        finally
        {
            operationLease?.Dispose();
            timeoutCancellation?.Dispose();
        }
    }

    private static void ReleaseLeaseWhenReadCompletes(Task readTask, IDisposable? lease)
    {
        if (lease is null)
        {
            return;
        }

        _ = readTask.ContinueWith(
            static (_, state) =>
            {
                if (state is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            },
            lease,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task<QuotaReadResult> ReadProviderAsync(CancellationToken cancellationToken) =>
        await _provider.ReadQuotaAsync(_account, cancellationToken).ConfigureAwait(false);

    private async Task<bool> ObserveCleanupAsync(Task task)
    {
        var cleanupTimeout = Task.Delay(_policy.CleanupGrace, _timeProvider);
        var finished = await Task.WhenAny(task, cleanupTimeout).ConfigureAwait(false);
        if (finished != task)
        {
            Observe(task);
            return false;
        }

        if (task.IsFaulted)
        {
            _ = task.Exception;
            return true;
        }

        if (!task.IsCanceled)
        {
            await task.ConfigureAwait(false);
        }

        return true;
    }

    private async Task WaitForOutstandingReadAsync()
    {
        OutstandingRead? outstanding;
        lock (_gate)
        {
            outstanding = _outstandingRead;
        }

        if (outstanding is null)
        {
            return;
        }

        await outstanding.Task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default).ConfigureAwait(false);

        lock (_gate)
        {
            if (ReferenceEquals(_outstandingRead, outstanding))
            {
                _outstandingRead = null;
            }
        }

        outstanding.Cancellation.Dispose();
    }

    private bool IsOutstandingReadActiveLocked() =>
        _outstandingRead is { } outstanding && !outstanding.Task.IsCompleted;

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

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private sealed record OutstandingRead(Task Task, CancellationTokenSource Cancellation);
}
