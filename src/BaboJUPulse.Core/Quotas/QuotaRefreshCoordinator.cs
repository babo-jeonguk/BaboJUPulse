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
    private readonly string _providerId;
    private readonly QuotaRefreshPolicy _policy;
    private readonly bool _allowsAutomaticRefresh;
    private readonly bool _requiresManualRefreshConfirmation;
    private readonly bool _allowsNotifications;
    private readonly TimeProvider _timeProvider;
    private readonly Action<QuotaAccountState> _publish;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<double> _jitterSample;
    private readonly QuotaRefreshStateStore _state = new();
    private readonly QuotaProviderReadExecutor _reader;
    private readonly QuotaRefreshLifetime _lifetime;
    private readonly ManualRefreshControl _manual;
    private readonly object _gate = new();
    private bool _started;
    private bool _stopRequested;
    private bool _disposed;

    public QuotaRefreshCoordinator(
        QuotaAccount account,
        IQuotaProvider provider,
        QuotaRefreshCoordinatorOptions options,
        Action<QuotaAccountState> publish)
    {
        Validate(account, provider, options, publish);
        var components = CreateComponents(account.AccountId, provider, options);
        _account = account;
        _providerId = provider.ProviderId.Value;
        _publish = publish;
        _policy = components.Policy;
        _allowsAutomaticRefresh = components.AllowsAutomaticRefresh;
        _requiresManualRefreshConfirmation = components.RequiresManualRefreshConfirmation;
        _allowsNotifications = components.AllowsNotifications;
        _timeProvider = components.TimeProvider;
        _delay = components.Delay;
        _jitterSample = components.JitterSample;
        _reader = components.Reader;
        _lifetime = components.Lifetime;
        _manual = components.Manual;
    }

    private static void Validate(
        QuotaAccount account,
        IQuotaProvider provider,
        QuotaRefreshCoordinatorOptions options,
        Action<QuotaAccountState> publish)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(publish);

        if (provider.ProviderId != account.ProviderId)
        {
            throw new ArgumentException("The provider does not match the account provider.", nameof(provider));
        }
    }

    private CoordinatorComponents CreateComponents(
        QuotaAccountId accountId,
        IQuotaProvider provider,
        QuotaRefreshCoordinatorOptions options) =>
        new(accountId, provider, options.Resolve(), _state, IsAvailable);

    private sealed class CoordinatorComponents
    {
        internal CoordinatorComponents(
            QuotaAccountId accountId,
            IQuotaProvider provider,
            ResolvedQuotaRefreshOptions resolved,
            QuotaRefreshStateStore state,
            Func<bool> isAvailable)
        {
            Policy = resolved.Policy;
            TimeProvider = resolved.TimeProvider;
            Delay = resolved.Delay ??
                ((duration, cancellationToken) => Task.Delay(duration, resolved.TimeProvider, cancellationToken));
            JitterSample = resolved.JitterSample ?? Random.Shared.NextDouble;
            AllowsAutomaticRefresh = resolved.AllowsAutomaticRefresh;
            RequiresManualRefreshConfirmation = resolved.RequiresManualRefreshConfirmation;
            AllowsNotifications = resolved.AllowsNotifications;
            Lifetime = new QuotaRefreshLifetime(resolved.OwnedResource);
            var reader = new QuotaProviderReadExecutor(
                provider,
                resolved.Policy,
                resolved.TimeProvider,
                resolved.AcquireOperationLease);
            Reader = reader;
            Manual = new ManualRefreshControl(
                accountId,
                state,
                resolved.Policy,
                resolved.TimeProvider,
                () => reader.IsOutstandingReadActive,
                isAvailable,
                Lifetime.SignalWake,
                resolved.RequiresManualRefreshConfirmation);
        }

        internal QuotaRefreshPolicy Policy { get; }

        internal TimeProvider TimeProvider { get; }

        internal Func<TimeSpan, CancellationToken, Task> Delay { get; }

        internal Func<double> JitterSample { get; }

        internal QuotaProviderReadExecutor Reader { get; }

        internal QuotaRefreshLifetime Lifetime { get; }

        internal ManualRefreshControl Manual { get; }

        internal bool AllowsAutomaticRefresh { get; }

        internal bool RequiresManualRefreshConfirmation { get; }

        internal bool AllowsNotifications { get; }
    }

    /// <summary>
    /// The one-time confirmation boundary for an explicit manual source. An automatic
    /// source never issues a confirmation.
    /// </summary>
    public ManualRefreshControl Manual => _manual;

    /// <summary>
    /// Replaces the display-only account metadata, for example after an alias change.
    /// It does not read the provider or alter the retained observation.
    /// </summary>
    public void UpdateAccount(QuotaAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (!string.Equals(account.ProviderId.Value, _providerId, StringComparison.Ordinal))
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
            if (_allowsAutomaticRefresh)
            {
                _lifetime.Start(RunAsync);
            }
            else
            {
                _state.SetInitialStatus(QuotaRefreshStatus.NotChecked);
                _lifetime.Start(WaitForManualAsync);
            }
        }

        Publish(GetState());
    }

    /// <summary>
    /// Requests a refresh. A manual source rejects every request that does not carry a
    /// current one-time confirmation; automatic sources keep their existing behavior.
    /// Returns false when the request is coalesced into an in-flight read, blocked by the
    /// manual minimum age, blocked by transient backoff, or blocked by an auth/mismatch
    /// suspension.
    /// </summary>
    public bool RequestRefresh(QuotaRefreshTrigger trigger)
    {
        if (!_allowsAutomaticRefresh)
        {
            return false;
        }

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

            if (_state.IsRefreshInFlight ||
                _reader.IsOutstandingReadActive ||
                _manual.IsPending)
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
            !_reader.IsOutstandingReadActive &&
            !_manual.IsPending &&
            _state.CanManualRefresh(now, _policy.MinimumManualRefreshAge);
        return state with
        {
            CanRequestManualRefresh = canRequest,
            IsNotificationEligible = _allowsNotifications,
            RequiresManualRefreshConfirmation = _requiresManualRefreshConfirmation,
        };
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

    private async Task WaitForManualAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await _lifetime.WaitForSuspendedAsync(cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                bool stopRequested;
                lock (_gate)
                {
                    stopRequested = _stopRequested;
                }

                if (stopRequested || !_manual.TryTakePending())
                {
                    continue;
                }

                try
                {
                    await RefreshOnceAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _manual.CompleteAttempt();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            await _reader.WaitForOutstandingReadAsync().ConfigureAwait(false);
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await _reader.WaitForOutstandingReadAsync().ConfigureAwait(false);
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
            await _reader.WaitForOutstandingReadAsync().ConfigureAwait(false);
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

        var result = await _reader.ReadAsync(_account, cancellationToken).ConfigureAwait(false);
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
                result.FailureOrDefault,
                now,
                _policy,
                _jitterSample,
                _policy.StaleAfter);
        Publish(state);
    }

    private bool IsAvailable()
    {
        lock (_gate)
        {
            return _started && !_stopRequested && !_state.IsSuspended;
        }
    }

    private void Publish(QuotaAccountState state)
    {
        lock (_gate)
        {
            if (_stopRequested)
            {
                return;
            }

            _publish(state with
            {
                IsNotificationEligible = _allowsNotifications,
                RequiresManualRefreshConfirmation = _requiresManualRefreshConfirmation,
            });
        }
    }
}
