using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Holds the running quota runtime for one local account. Provider construction comes
/// from the injected composition; this type owns the per-account refresh coordinator,
/// retained local state, and the publication gate that prevents an old account
/// generation from reaching the UI.
/// </summary>
public sealed class AccountRuntime : IDisposable, IAccountActivation
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _timeProvider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly AccountProviderFactory _providerFactory;
    private readonly Action<QuotaAccountState?, bool> _publish;
    private readonly QuotaPublicationGate _publicationGate = new();
    private readonly QuotaRetiredReads _retiredReads = new();
    private readonly object _stateGate = new();
    private AccountConfiguration? _configuration;
    private QuotaAccount? _account;
    private QuotaRefreshCoordinator? _coordinator;
    private Task<QuotaRefreshShutdownResult>? _stopTask;
    private QuotaAccountState? _localState;
    private const long EnabledBit = 1;
    private bool _enabled;
    private long _lifecycle;
    private bool _disposed;

    internal AccountRuntime(
        TimeProvider timeProvider,
        QuotaRefreshPolicy policy,
        AccountProviderFactory providerFactory,
        Action<QuotaAccountState?, bool> publish)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(providerFactory);
        ArgumentNullException.ThrowIfNull(publish);

        _timeProvider = timeProvider;
        _policy = policy;
        _providerFactory = providerFactory;
        _publish = publish;
    }

    public bool IsEnabled => _enabled;

    public bool HasAccount => _configuration is not null;

    public AccountConfiguration? Configuration => _configuration;

    public QuotaAccount? Account => _account;

    internal Task RetiredReadsCompletion => _retiredReads.Completion;

    /// <summary>
    /// Completes only after the active coordinator and every retired read owned by this
    /// Account have actually finished. A bounded stop timeout does not satisfy this.
    /// </summary>
    internal Task Completion
    {
        get
        {
            lock (_stateGate)
            {
                return _coordinator is { } coordinator
                    ? Task.WhenAll(coordinator.Completion, _retiredReads.Completion)
                    : _retiredReads.Completion;
            }
        }
    }

    internal bool TryReadCurrentState(out QuotaAccountState? state)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            long lifecycle;
            QuotaRefreshCoordinator? coordinator;
            QuotaAccountState? localState;
            QuotaAccount? account;
            bool notificationEligible;
            bool explicitManual;
            lock (_stateGate)
            {
                lifecycle = _lifecycle;
                coordinator = _coordinator;
                localState = _localState;
                account = _account;
                notificationEligible = IsNotificationEligibleLocked();
                explicitManual = IsExplicitManualLocked();
            }

            var enabled = IsLifecycleEnabled(lifecycle);
            var version = LifecycleVersionOf(lifecycle);
            var candidate = ReadStateCandidate(
                enabled,
                coordinator,
                localState,
                account,
                notificationEligible,
                explicitManual);
            if (candidate is null)
            {
                state = null;
                return false;
            }

            var annotated = _publicationGate.Annotate(candidate);
            lock (_stateGate)
            {
                if (lifecycle == _lifecycle &&
                    ReferenceEquals(coordinator, _coordinator) &&
                    ReferenceEquals(localState, _localState))
                {
                    state = annotated is null
                        ? null
                        : annotated with
                        {
                            IsEnabled = enabled,
                            LifecycleVersion = version,
                        };
                    return annotated is not null;
                }
            }
        }

        state = null;
        return false;
    }

    /// <summary>
    /// Reads the current state, enablement, and lifecycle version as one coherent immutable
    /// snapshot. A caller must not pair a state from one read with an enablement flag from a
    /// separate read while a provider publication or local invalidation may be running.
    /// </summary>
    public QuotaAccountState? GetCurrentState() =>
        TryReadCurrentState(out var state) ? state : null;

    private static QuotaAccountState? ReadStateCandidate(
        bool enabled,
        QuotaRefreshCoordinator? coordinator,
        QuotaAccountState? localState,
        QuotaAccount? account,
        bool notificationEligible,
        bool explicitManual)
    {
        if (!enabled)
        {
            if (localState is not null)
            {
                return localState;
            }

            if (account is null)
            {
                return null;
            }

            return CreateLocalState(
                account,
                QuotaRefreshStatus.Waiting,
                suspended: true,
                notificationEligible,
                explicitManual) with
            {
                Observation = coordinator?.ReadRetainedObservation(),
            };
        }

        return coordinator?.GetState() ?? localState;
    }

    public bool TryRequestRefresh(QuotaRefreshTrigger trigger) =>
        _enabled &&
        _configuration is not null &&
        !_providerFactory.IsExplicitManual(_configuration) &&
        _coordinator?.RequestRefresh(trigger) == true;

    public bool TryRequestRowRefresh(out QuotaAccountState? explicitAdmission)
    {
        explicitAdmission = null;
        long lifecycle;
        QuotaRefreshCoordinator? coordinator;
        QuotaAccountState? localState;
        lock (_stateGate)
        {
            if (_disposed || !_enabled || _configuration is null || _coordinator is null)
            {
                return false;
            }

            lifecycle = _lifecycle;
            coordinator = _coordinator;
            localState = _localState;
        }

        if (!IsLifecycleEnabled(lifecycle))
        {
            return false;
        }

        if (!coordinator.IsExplicitManual)
        {
            return coordinator.RequestRefresh(QuotaRefreshTrigger.Manual);
        }

        if (!coordinator.TryRequestExplicitManual(
                () => Volatile.Read(ref _lifecycle) == lifecycle,
                out var frame))
        {
            return false;
        }

        explicitAdmission = StampAdmission(coordinator, lifecycle, localState, frame);
        return true;
    }

    private QuotaAccountState? StampAdmission(
        QuotaRefreshCoordinator coordinator,
        long lifecycle,
        QuotaAccountState? localState,
        QuotaAccountState? frame)
    {
        if (frame is null)
        {
            return null;
        }

        var annotated = _publicationGate.Annotate(frame);
        if (annotated is null)
        {
            return null;
        }

        lock (_stateGate)
        {
            if (lifecycle == _lifecycle &&
                ReferenceEquals(coordinator, _coordinator) &&
                ReferenceEquals(localState, _localState) &&
                IsLifecycleEnabled(lifecycle))
            {
                return annotated with
                {
                    IsEnabled = true,
                    LifecycleVersion = LifecycleVersionOf(lifecycle),
                };
            }
        }

        return null;
    }

    public void SetLocalAccount(AccountConfiguration configuration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(configuration);
        lock (_stateGate)
        {
            _configuration = configuration;
            _account = configuration.CreateQuotaAccount();
            _stopTask = null;
            SetLifecycleLocked(enabled: false);
            _localState = CreateLocalState(
                _account,
                QuotaRefreshStatus.Waiting,
                suspended: true,
                IsNotificationEligibleFor(configuration),
                IsExplicitManualFor(configuration));
        }
    }

    public async Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken.ThrowIfCancellationRequested();

        if (!await WaitForRetiredReadsAsync(cancellationToken).ConfigureAwait(false))
        {
            PublishActivationDeferred();
            return QuotaActivationOutcome.Deferred;
        }

        var generation = QuotaPublicationGate.CreateGeneration();
        var coordinator = CreateCoordinator(configuration, key, generation);
        QuotaRefreshCoordinator? previousCoordinator;
        lock (_stateGate)
        {
            previousCoordinator = _coordinator;
            SetLifecycleLocked(enabled: false);
        }

        try
        {
            if (previousCoordinator is not null &&
                !await StopPreviousCoordinatorAsync(previousCoordinator, cancellationToken).ConfigureAwait(false))
            {
                coordinator.Dispose();
                return QuotaActivationOutcome.Deferred;
            }

            cancellationToken.ThrowIfCancellationRequested();

            lock (_stateGate)
            {
                if (_disposed)
                {
                    coordinator.Dispose();
                    return QuotaActivationOutcome.Deferred;
                }

                _configuration = configuration;
                _account = configuration.CreateQuotaAccount();
                _coordinator = coordinator;
                _stopTask = null;
                _localState = null;
                _publicationGate.Activate(generation);
                SetLifecycleLocked(enabled: true);
                coordinator.Start();
            }

            return QuotaActivationOutcome.Activated;
        }
        catch
        {
            coordinator.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Stops the previous coordinator and confirms that its outstanding read has actually
    /// completed before a replacement may start. A timed-out stop is given one bounded,
    /// cancellable grace to finish; otherwise activation is deferred and this runtime
    /// publishes that explicit state without starting the replacement.
    /// </summary>
    private async Task<bool> StopPreviousCoordinatorAsync(
        QuotaRefreshCoordinator previousCoordinator,
        CancellationToken cancellationToken)
    {
        var stopResult = await previousCoordinator.StopAsync(ShutdownGrace).ConfigureAwait(false);
        if (stopResult.Outcome == QuotaRefreshShutdownOutcome.TimedOut)
        {
            using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completion = previousCoordinator.Completion;
            var grace = Task.Delay(_policy.ActivationCompletionGrace, _timeProvider, waitCancellation.Token);
            var finished = await Task.WhenAny(completion, grace).ConfigureAwait(false);
            if (finished != completion)
            {
                await waitCancellation.CancelAsync().ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                PublishActivationDeferred();
                return false;
            }

            QuotaCoordinatorOwnership.ObserveCompletion(completion);
        }

        cancellationToken.ThrowIfCancellationRequested();
        previousCoordinator.Dispose();
        return true;
    }

    /// <summary>
    /// Stops the active coordinator and waits for every retired owned read before an
    /// enrollment validation read or a replacement activation may start. Returns false
    /// when a non-cooperative read is still running after the bounded grace; the caller
    /// reports an explicit deferral instead of overlapping provider work.
    /// </summary>
    public async Task<bool> PrepareForEnrollmentAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        QuotaRefreshCoordinator? coordinator;
        lock (_stateGate)
        {
            SetLifecycleLocked(enabled: false);
            coordinator = _coordinator;
        }

        if (coordinator is not null)
        {
            if (!await StopPreviousCoordinatorAsync(coordinator, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            lock (_stateGate)
            {
                if (ReferenceEquals(_coordinator, coordinator))
                {
                    _coordinator = null;
                }
            }
        }

        if (!await WaitForRetiredReadsAsync(cancellationToken).ConfigureAwait(false))
        {
            PublishActivationDeferred();
            return false;
        }

        PublishDisabled();
        return true;
    }

    private Task<bool> WaitForRetiredReadsAsync(CancellationToken cancellationToken) =>
        _retiredReads.WaitAsync(_policy.ActivationCompletionGrace, _timeProvider, cancellationToken);

    private void PublishActivationDeferred() =>
        PublishLocalState(
            QuotaRefreshStatus.ActivationDeferred,
            suspended: true,
            enabled: false);



    public void UpdateConfiguration(AccountConfiguration configuration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
    }

    public void UpdateAccount(QuotaAccount account)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(account);

        QuotaAccountState? localSnapshot = null;
        bool localEnabled;
        long localVersion;
        QuotaRefreshCoordinator? coordinator;
        lock (_stateGate)
        {
            _account = account;
            localEnabled = _enabled;
            localVersion = LifecycleVersionOf(_lifecycle);
            coordinator = _coordinator;
            if (!_enabled && _localState is { } local)
            {
                _localState = local with { Account = account };
                localSnapshot = _localState;
            }
            else if (_coordinator is null && _localState is { } state)
            {
                _localState = state with { Account = account };
                localSnapshot = _localState;
            }
        }

        if (localSnapshot is not null)
        {
            var annotated = _publicationGate.Annotate(localSnapshot);
            if (annotated is not null)
            {
                _publish(
                    annotated with
                    {
                        IsEnabled = localEnabled,
                        LifecycleVersion = localVersion,
                    },
                    localEnabled);
            }

            return;
        }

        coordinator?.UpdateAccount(account);
    }

    public void PublishDisabled()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        PublishLocalState(
            QuotaRefreshStatus.Waiting,
            suspended: true,
            enabled: false);
    }

    public void PublishBindingFailure()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        PublishLocalState(
            QuotaRefreshStatus.BindingUnavailable,
            suspended: true,
            enabled: false);
    }

    public void PublishContextFailure()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        PublishLocalState(
            QuotaRefreshStatus.ContextUnavailable,
            suspended: true,
            enabled: false);
    }

    public async Task<bool> StopAsync()
    {
        QuotaRefreshCoordinator? coordinator;
        Task<QuotaRefreshShutdownResult>? existing;
        QuotaAccountState? localState = null;
        long version = 0;
        lock (_stateGate)
        {
            existing = _stopTask;
            if (existing is null)
            {
                if (_disposed)
                {
                    return false;
                }

                coordinator = _coordinator;
                SetLifecycleLocked(enabled: false);
                version = LifecycleVersionOf(_lifecycle);
                localState = CreateLocalStateLocked(QuotaRefreshStatus.Waiting, suspended: true);
            }
            else
            {
                coordinator = null;
            }
        }

        _publicationGate.Invalidate();
        if (localState is not null)
        {
            var annotated = _publicationGate.Annotate(localState);
            if (annotated is not null)
            {
                _publish(
                    annotated with
                    {
                        IsEnabled = false,
                        LifecycleVersion = version,
                    },
                    false);
            }
        }

        var stopTask = existing ??
            (coordinator is null
                ? Task.FromResult(QuotaRefreshShutdownResult.Completed)
                : coordinator.StopAsync(ShutdownGrace));
        lock (_stateGate)
        {
            if (ReferenceEquals(_coordinator, coordinator))
            {
                _stopTask ??= stopTask;
            }
        }

        var result = await stopTask.ConfigureAwait(false);
        return result.Outcome == QuotaRefreshShutdownOutcome.TimedOut;
    }

    /// <summary>
    /// Stops and clears this Account. Returns true when an owned read outlived the bounded
    /// stop grace; the caller must retain this runtime until
    /// <see cref="RetiredReadsCompletion"/> completes before disposing it.
    /// </summary>
    public async Task<bool> RemoveAsync()
    {
        QuotaRefreshCoordinator? coordinator;
        lock (_stateGate)
        {
            if (_disposed)
            {
                return false;
            }

            coordinator = _coordinator;
            _coordinator = null;
            SetLifecycleLocked(enabled: false);
            _configuration = null;
            _account = null;
            _localState = null;
        }

        _publicationGate.Invalidate();
        var timedOut = false;
        if (coordinator is not null)
        {
            var stopResult = await coordinator.StopAsync(ShutdownGrace).ConfigureAwait(false);
            if (stopResult.Outcome == QuotaRefreshShutdownOutcome.TimedOut)
            {
                timedOut = true;
                _retiredReads.Add(coordinator);
            }
            else
            {
                coordinator.Dispose();
            }
        }

        _publish(null, false);
        return timedOut;
    }

    public void Dispose()
    {
        QuotaRefreshCoordinator? coordinator;
        lock (_stateGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            coordinator = _coordinator;
            _coordinator = null;
            SetLifecycleLocked(enabled: false);
        }

        if (coordinator is not null)
        {
            var stopTask = coordinator.StopAsync(ShutdownGrace);
            lock (_stateGate)
            {
                _stopTask ??= stopTask;
            }

            QuotaCoordinatorOwnership.DisposeAfterCompletion(coordinator);
        }
    }

    private QuotaRefreshCoordinator CreateCoordinator(
        AccountConfiguration configuration,
        byte[] key,
        object generation)
    {
        HmacQuotaBindingVerifier? verifier =
            new HmacQuotaBindingVerifier(key, configuration.BindingFingerprint);
        try
        {
            var coordinator = CreateCoordinator(configuration, verifier, generation);
            verifier = null;
            return coordinator;
        }
        finally
        {
            verifier?.Dispose();
        }
    }

    private QuotaRefreshCoordinator CreateCoordinator(
        AccountConfiguration configuration,
        HmacQuotaBindingVerifier verifier,
        object generation)
    {
        var ownedResource = CreateOwnedResources(configuration, verifier);
        try
        {
            return BuildCoordinator(configuration, ownedResource, generation);
        }
        catch
        {
            ownedResource.Dispose();
            throw;
        }
    }

    private OwnedQuotaResources CreateOwnedResources(
        AccountConfiguration configuration,
        HmacQuotaBindingVerifier verifier)
    {
        var provider = CreateProvider(configuration, verifier);
        return new OwnedQuotaResources(verifier, provider);
    }

    private QuotaRefreshCoordinator BuildCoordinator(
        AccountConfiguration configuration,
        OwnedQuotaResources ownedResource,
        object generation)
    {
        return new QuotaRefreshCoordinator(
            configuration.CreateQuotaAccount(),
            ownedResource.Provider,
            new QuotaRefreshCoordinatorOptions
            {
                Policy = _policy,
                TimeProvider = _timeProvider,
                OwnedResource = ownedResource,
                AcquireOperationLease = AcquireOperationLease,
                AllowsAutomaticRefresh = _providerFactory.AllowsAutomaticRefresh(configuration),
                IsExplicitManual =
                    _providerFactory.IsExplicitManual(configuration),
                AllowsNotifications = _providerFactory.AllowsNotifications(configuration),
            },
            CreatePublisher(generation));
    }

    private Action<QuotaAccountState> CreatePublisher(object generation) =>
        state =>
        {
            var lifecycle = Volatile.Read(ref _lifecycle);
            if (!IsLifecycleEnabled(lifecycle))
            {
                return;
            }

            _publicationGate.TryPublishState(
                generation,
                state,
                published => _publish(
                    published with
                    {
                        IsEnabled = true,
                        LifecycleVersion = LifecycleVersionOf(lifecycle),
                    },
                    true));
        };

    private Func<CancellationToken, Task<IDisposable>>? AcquireOperationLease =>
        _providerFactory.OperationLimiter is { } limiter
            ? limiter.AcquireAsync
            : null;

    private IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        HmacQuotaBindingVerifier verifier) =>
        _providerFactory.Create(configuration, verifier);

    private void PublishLocalState(
        QuotaRefreshStatus status,
        bool suspended,
        bool enabled)
    {
        QuotaAccountState? localState;
        long version;
        lock (_stateGate)
        {
            SetLifecycleLocked(enabled);
            version = LifecycleVersionOf(_lifecycle);
            localState = CreateLocalStateLocked(status, suspended);
        }

        if (localState is null)
        {
            _publish(null, false);
            return;
        }

        var annotated = _publicationGate.Annotate(localState);
        if (annotated is null)
        {
            return;
        }

        _publish(
            annotated with
            {
                IsEnabled = enabled,
                LifecycleVersion = version,
            },
            enabled);
    }

    private QuotaAccountState? CreateLocalStateLocked(QuotaRefreshStatus status, bool suspended)
    {
        if (_account is not { } account)
        {
            _localState = null;
            return null;
        }

        var observation = _coordinator?.ReadRetainedObservation() ?? _localState?.Observation;
        _localState = CreateLocalState(
            account,
            status,
            suspended,
            IsNotificationEligibleLocked(),
            IsExplicitManualLocked()) with
        {
            Observation = observation,
        };
        return _localState;
    }

    private void SetLifecycleLocked(bool enabled)
    {
        var version = LifecycleVersionOf(_lifecycle) + 1;
        _enabled = enabled;
        _lifecycle = (version << 1) | (enabled ? EnabledBit : 0);
    }

    private static bool IsLifecycleEnabled(long lifecycle) => (lifecycle & EnabledBit) != 0;

    private static long LifecycleVersionOf(long lifecycle) => lifecycle >> 1;

    private static QuotaAccountState CreateLocalState(
        QuotaAccount account,
        QuotaRefreshStatus status,
        bool suspended,
        bool isNotificationEligible,
        bool isExplicitManual) =>
        new()
        {
            Account = account,
            Status = status,
            IsSuspended = suspended,
            CanRequestManualRefresh = false,
            IsNotificationEligible = isNotificationEligible,
            IsExplicitManual = isExplicitManual,
        };

    private bool IsNotificationEligibleFor(AccountConfiguration configuration) =>
        _providerFactory.AllowsNotifications(configuration);

    private bool IsNotificationEligibleLocked() =>
        _configuration is { } configuration &&
        _providerFactory.AllowsNotifications(configuration);

    private bool IsExplicitManualFor(AccountConfiguration configuration) =>
        _providerFactory.IsExplicitManual(configuration);

    private bool IsExplicitManualLocked() =>
        _configuration is { } configuration &&
        _providerFactory.IsExplicitManual(configuration);

    private sealed class OwnedQuotaResources : IDisposable
    {
        private readonly HmacQuotaBindingVerifier _verifier;
        private readonly IDisposable? _providerResource;
        private bool _disposed;

        internal OwnedQuotaResources(
            HmacQuotaBindingVerifier verifier,
            IQuotaProvider provider)
        {
            _verifier = verifier;
            Provider = provider;
            _providerResource = provider as IDisposable;
        }

        internal IQuotaProvider Provider { get; }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _providerResource?.Dispose();
            _verifier.Dispose();
        }
    }
}
