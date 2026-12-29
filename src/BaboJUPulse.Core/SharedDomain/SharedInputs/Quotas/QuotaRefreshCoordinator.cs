namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Owns the refresh policy for one account. It runs at most one read at a time,
/// coalesces additional requests while a read is in flight, applies jittered scheduled
/// and transient backoff, retains the last successful observation, and suppresses a
/// late result after the account is stopped. A provider-specific detail does not cross
/// this boundary.
/// </summary>
public sealed partial class QuotaRefreshCoordinator : IDisposable
{
    private QuotaAccount _account;
    private readonly string _providerId;
    private readonly QuotaRefreshPolicy _policy;
    private readonly bool _allowsAutomaticRefresh;
    private readonly bool _isExplicitManual;
    private readonly bool _allowsNotifications;
    private readonly TimeProvider _timeProvider;
    private readonly Action<QuotaAccountState> _publish;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<double> _jitterSample;
    private readonly QuotaProviderReadExecutor _reader;
    private readonly QuotaRefreshLifetime _lifetime;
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
        var components = CreateComponents(provider, options);
        _account = account;
        _providerId = provider.ProviderId.Value;
        _publish = publish;
        _policy = components.Policy;
        _allowsAutomaticRefresh = components.AllowsAutomaticRefresh;
        _isExplicitManual = components.IsExplicitManual;
        _allowsNotifications = components.AllowsNotifications;
        _timeProvider = components.TimeProvider;
        _delay = components.Delay;
        _jitterSample = components.JitterSample;
        _reader = components.Reader;
        _lifetime = components.Lifetime;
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

    private static CoordinatorComponents CreateComponents(
        IQuotaProvider provider,
        QuotaRefreshCoordinatorOptions options) =>
        new(provider, options.Resolve());

    private sealed class CoordinatorComponents
    {
        internal CoordinatorComponents(
            IQuotaProvider provider,
            ResolvedQuotaRefreshOptions resolved)
        {
            Policy = resolved.Policy;
            TimeProvider = resolved.TimeProvider;
            Delay = resolved.Delay ??
                ((duration, cancellationToken) => Task.Delay(duration, resolved.TimeProvider, cancellationToken));
            JitterSample = resolved.JitterSample ?? Random.Shared.NextDouble;
            AllowsAutomaticRefresh = resolved.AllowsAutomaticRefresh;
            IsExplicitManual = resolved.IsExplicitManual;
            AllowsNotifications = resolved.AllowsNotifications;
            Lifetime = new QuotaRefreshLifetime(resolved.OwnedResource);
            Reader = new QuotaProviderReadExecutor(
                provider,
                resolved.Policy,
                resolved.TimeProvider,
                resolved.AcquireOperationLease);
        }

        internal QuotaRefreshPolicy Policy { get; }

        internal TimeProvider TimeProvider { get; }

        internal Func<TimeSpan, CancellationToken, Task> Delay { get; }

        internal Func<double> JitterSample { get; }

        internal QuotaProviderReadExecutor Reader { get; }

        internal QuotaRefreshLifetime Lifetime { get; }

        internal bool AllowsAutomaticRefresh { get; }

        internal bool IsExplicitManual { get; }

        internal bool AllowsNotifications { get; }
    }

    /// <summary>
    /// Whether this coordinator belongs to an explicit manual source.
    /// </summary>
    public bool IsExplicitManual => _isExplicitManual;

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
            PublishCurrentLocked(_timeProvider.GetUtcNow());
        }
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
                _status = QuotaRefreshStatus.NotChecked;
                _lifetime.Start(WaitForManualAsync);
            }

            PublishCurrentLocked(_timeProvider.GetUtcNow());
        }
    }

    /// <summary>
    /// Requests an automatic refresh trigger. An explicit manual source rejects every
    /// trigger, including Manual; automatic sources keep their existing behavior.
    /// Returns false when the request is coalesced into an in-flight read, blocked by the
    /// manual minimum age, blocked by transient backoff, or blocked by an auth/mismatch
    /// suspension.
    /// </summary>
    public bool RequestRefresh(QuotaRefreshTrigger trigger)
    {
        if (_isExplicitManual || !_allowsAutomaticRefresh)
        {
            return false;
        }

        lock (_gate)
        {
            if (!CanStartReadLocked())
            {
                return false;
            }

            if (trigger is QuotaRefreshTrigger.Manual or QuotaRefreshTrigger.PopupOpen &&
                !IsManualWindowOpenLocked(_timeProvider.GetUtcNow()))
            {
                return false;
            }
        }

        _lifetime.SignalWake();
        return true;
    }

    /// <summary>
    /// Admits at most one explicit manual attempt and returns the immutable admission-edge
    /// snapshot captured before the waiting worker can take it.
    /// </summary>
    public bool TryRequestExplicitManual(out QuotaAccountState? admission) =>
        TryRequestExplicitManual(static () => true, out admission);

    internal bool TryRequestExplicitManual(
        Func<bool> stillCurrent,
        out QuotaAccountState? admission)
    {
        ArgumentNullException.ThrowIfNull(stillCurrent);
        admission = null;
        if (!_isExplicitManual)
        {
            return false;
        }

        lock (_gate)
        {
            if (!CanStartReadLocked())
            {
                return false;
            }

            var now = _timeProvider.GetUtcNow();
            if (!IsManualWindowOpenLocked(now) || !stillCurrent())
            {
                return false;
            }

            _manualPhase = ManualPhase.Reserved;
            var snapshot = SnapshotLocked(now);
            admission = snapshot;
            _publish(snapshot);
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
        lock (_gate)
        {
            return SnapshotLocked(_timeProvider.GetUtcNow());
        }
    }

    /// <summary>
    /// The last accepted observation alone, read without the gate. The account runtime asks
    /// for it while it holds its own gate and while a publication may hold this one.
    /// </summary>
    internal QuotaObservation? ReadRetainedObservation() => _observation;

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
            _manualPhase = ManualPhase.Idle;
        }

        _lifetime.SignalWake();
        return _lifetime.StopAsync(grace, _timeProvider);
    }

    /// <summary>
    /// Stops like <see cref="StopAsync"/> without waiting: from here on the coordinator
    /// accepts no request and publishes nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            _disposed = true;
            _stopRequested = true;
            _manualPhase = ManualPhase.Idle;
        }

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

                if (!TryBeginExecutingManualAttempt())
                {
                    continue;
                }

                await ReadAndCompleteAsync(cancellationToken).ConfigureAwait(false);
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

    private bool TryBeginExecutingManualAttempt()
    {
        lock (_gate)
        {
            if (_stopRequested || _manualPhase != ManualPhase.Reserved)
            {
                return false;
            }

            _manualPhase = ManualPhase.Executing;
            BeginReadLocked(_timeProvider.GetUtcNow());
            return true;
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await _reader.WaitForOutstandingReadAsync().ConfigureAwait(false);
                if (IsSuspended())
                {
                    await _lifetime.WaitForSuspendedAsync(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                await RefreshOnceAsync(cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var delay = ReadNextRefreshAt() is { } next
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

            BeginReadLocked(attemptAt);
        }

        await ReadAndCompleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private bool IsSuspended()
    {
        lock (_gate)
        {
            return _suspended;
        }
    }

    private DateTimeOffset? ReadNextRefreshAt()
    {
        lock (_gate)
        {
            return _nextRefreshAt;
        }
    }

    private async Task ReadAndCompleteAsync(CancellationToken cancellationToken)
    {
        var settled = false;
        try
        {
            var result = await _reader.ReadAsync(_account, cancellationToken).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                FinishAbandonedAttempt();
                settled = true;
                return;
            }

            var now = _timeProvider.GetUtcNow();
            lock (_gate)
            {
                if (_stopRequested)
                {
                    AbandonReadLocked();
                    settled = true;
                    return;
                }

                CompleteReadLocked(result, now);
                settled = true;
                PublishCurrentLocked(now);
            }
        }
        catch
        {
            if (!settled)
            {
                FinishAbandonedAttempt();
            }

            throw;
        }
    }

    private void FinishAbandonedAttempt()
    {
        lock (_gate)
        {
            AbandonReadLocked();
            if (!_stopRequested)
            {
                PublishCurrentLocked(_timeProvider.GetUtcNow());
            }
        }
    }

    private void PublishCurrentLocked(DateTimeOffset now)
    {
        if (_stopRequested)
        {
            return;
        }

        _publish(SnapshotLocked(now));
    }
}
