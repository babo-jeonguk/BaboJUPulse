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
    private readonly IQuotaProviderComposition _composition;
    private readonly Action<QuotaAccountState?, bool> _publish;
    private readonly QuotaPublicationGate _publicationGate = new();
    private readonly object _stateGate = new();
    private AccountConfiguration? _configuration;
    private QuotaAccount? _account;
    private QuotaRefreshCoordinator? _coordinator;
    private Task<QuotaRefreshShutdownResult>? _stopTask;
    private QuotaAccountState? _localState;
    private bool _enabled;
    private bool _disposed;

    public AccountRuntime(
        TimeProvider timeProvider,
        QuotaRefreshPolicy policy,
        IQuotaProviderComposition composition,
        Action<QuotaAccountState?, bool> publish)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(publish);

        _timeProvider = timeProvider;
        _policy = policy;
        _composition = composition;
        _publish = publish;
    }

    public bool IsEnabled => _enabled;

    public bool HasAccount => _configuration is not null;

    public AccountConfiguration? Configuration => _configuration;

    public QuotaAccount? Account => _account;

    public QuotaAccountState? GetCurrentState() =>
        !_enabled && _localState is not null
            ? _localState
            : _coordinator?.GetState() ?? _localState;

    public bool TryRequestRefresh(QuotaRefreshTrigger trigger) =>
        _enabled && _coordinator?.RequestRefresh(trigger) == true;

    public void SetLocalAccount(AccountConfiguration configuration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
        _stopTask = null;
        _enabled = false;
        _localState = CreateLocalState(
            _account,
            QuotaRefreshStatus.Waiting,
            failureKind: null,
            suspended: true);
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

        var generation = QuotaPublicationGate.CreateGeneration();
        var coordinator = CreateCoordinator(configuration, key, generation);
        var previousCoordinator = _coordinator;
        _enabled = false;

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
                _enabled = true;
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

            ObserveCompletion(completion);
        }

        cancellationToken.ThrowIfCancellationRequested();
        previousCoordinator.Dispose();
        return true;
    }

    private void PublishActivationDeferred() =>
        PublishLocalState(
            QuotaRefreshStatus.ActivationDeferred,
            failureKind: null,
            suspended: true);

    private static void ObserveCompletion(Task completion) =>
        _ = completion.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None);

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
        _account = account;
        if (!_enabled && _localState is { } local)
        {
            _localState = local with { Account = account };
            _publish(_localState, _enabled);
            return;
        }

        var coordinator = _coordinator;
        if (coordinator is not null)
        {
            coordinator.UpdateAccount(account);
            return;
        }

        if (_localState is { } state)
        {
            _localState = state with { Account = account };
            _publish(_localState, _enabled);
        }
    }

    public void PublishDisabled()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _enabled = false;
        PublishLocalState(
            QuotaRefreshStatus.Waiting,
            failureKind: null,
            suspended: true);
    }

    public void PublishBindingFailure()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _enabled = false;
        PublishLocalState(
            QuotaRefreshStatus.BindingUnavailable,
            failureKind: null,
            suspended: true);
    }

    public async Task<bool> StopAsync()
    {
        QuotaRefreshCoordinator? coordinator;
        Task<QuotaRefreshShutdownResult>? existing;
        lock (_stateGate)
        {
            existing = _stopTask;
            if (existing is null)
            {
                if (_disposed)
                {
                    return false;
                }

                _publicationGate.Invalidate();
                coordinator = _coordinator;
                _enabled = false;
            }
            else
            {
                coordinator = null;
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

    public async Task RemoveAsync()
    {
        QuotaRefreshCoordinator? coordinator;
        lock (_stateGate)
        {
            if (_disposed)
            {
                return;
            }

            _publicationGate.Invalidate();
            coordinator = _coordinator;
            _coordinator = null;
            _enabled = false;
            _configuration = null;
            _account = null;
            _localState = null;
        }

        if (coordinator is not null)
        {
            _ = await coordinator.StopAsync(ShutdownGrace).ConfigureAwait(false);
            coordinator.Dispose();
        }

        _publish(null, false);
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
            _enabled = false;
        }

        if (coordinator is null)
        {
            return;
        }

        var stopTask = coordinator.StopAsync(ShutdownGrace);
        lock (_stateGate)
        {
            _stopTask ??= stopTask;
        }

        coordinator.Dispose();
    }

    private QuotaRefreshCoordinator CreateCoordinator(
        AccountConfiguration configuration,
        byte[] key,
        object generation)
    {
        var verifier = new HmacQuotaBindingVerifier(key, configuration.BindingFingerprint);
        try
        {
            return CreateCoordinator(configuration, verifier, generation);
        }
        catch
        {
            verifier.Dispose();
            throw;
        }
    }

    private QuotaRefreshCoordinator CreateCoordinator(
        AccountConfiguration configuration,
        HmacQuotaBindingVerifier verifier,
        object generation)
    {
        var provider = _composition.CreateProvider(configuration, verifier);
        return new QuotaRefreshCoordinator(
            configuration.CreateQuotaAccount(),
            provider,
            _policy,
            _timeProvider,
            state => _publicationGate.TryPublish(generation, () => _publish(state, _enabled)),
            ownedResource: verifier);
    }

    private void PublishLocalState(
        QuotaRefreshStatus status,
        QuotaFailureKind? failureKind,
        bool suspended)
    {
        if (_account is not { } account)
        {
            _publish(null, false);
            return;
        }

        var observation = _coordinator?.GetState().Observation ?? _localState?.Observation;
        _localState = CreateLocalState(account, status, failureKind, suspended) with
        {
            Observation = observation,
        };
        _publish(_localState, _enabled);
    }

    private static QuotaAccountState CreateLocalState(
        QuotaAccount account,
        QuotaRefreshStatus status,
        QuotaFailureKind? failureKind,
        bool suspended) =>
        new()
        {
            Account = account,
            Failure = failureKind is { } kind ? new QuotaReadFailure(kind) : null,
            Status = status,
            IsSuspended = suspended,
            CanRequestManualRefresh = false,
        };
}
