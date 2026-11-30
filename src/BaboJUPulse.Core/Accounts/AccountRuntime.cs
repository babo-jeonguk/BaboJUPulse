using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Holds the running quota runtime for one local account. It owns the Codex adapter
/// instance, its protected binding verifier, the per-account refresh coordinator, and
/// the publication gate that prevents an old account generation from reaching the UI.
/// </summary>
public sealed class AccountRuntime : IDisposable, IAccountActivation
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _timeProvider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly Action<QuotaAccountState?, bool> _publish;
    private readonly QuotaPublicationGate _publicationGate = new();
    private AccountConfiguration? _configuration;
    private QuotaAccount? _account;
    private QuotaRefreshCoordinator? _coordinator;
    private HmacQuotaBindingVerifier? _verifier;
    private QuotaAccountState? _localState;
    private bool _enabled;
    private bool _disposed;

    public AccountRuntime(
        TimeProvider timeProvider,
        QuotaRefreshPolicy policy,
        Action<QuotaAccountState?, bool> publish)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(publish);

        _timeProvider = timeProvider;
        _policy = policy;
        _publish = publish;
    }

    public bool IsEnabled => _enabled;

    public bool HasAccount => _configuration is not null;

    public AccountConfiguration? Configuration => _configuration;

    public QuotaAccount? Account => _account;

    public QuotaAccountState? GetCurrentState() =>
        _coordinator?.GetState() ?? _localState;

    public bool TryRequestRefresh(QuotaRefreshTrigger trigger) =>
        _enabled && _coordinator?.RequestRefresh(trigger) == true;

    public void SetLocalAccount(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
        _enabled = false;
        _localState = CreateLocalState(
            _account,
            QuotaRefreshStatus.Waiting,
            failureKind: null,
            suspended: true);
    }

    public async Task ActivateAsync(AccountConfiguration configuration, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(key);

        var generation = QuotaPublicationGate.CreateGeneration();
        var (coordinator, verifier) = CreateComponents(configuration, key, generation);
        var previousCoordinator = _coordinator;
        var previousVerifier = _verifier;
        _enabled = false;

        if (previousCoordinator is not null)
        {
            _ = await previousCoordinator.StopAsync(ShutdownGrace).ConfigureAwait(false);
            previousCoordinator.Dispose();
        }

        previousVerifier?.Dispose();

        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
        _coordinator = coordinator;
        _verifier = verifier;
        _localState = null;
        _publicationGate.Activate(generation);
        _enabled = true;
        coordinator.Start();
    }

    public void UpdateConfiguration(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
    }

    public void UpdateAccount(QuotaAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        _account = account;
        var coordinator = _coordinator;
        if (coordinator is not null)
        {
            coordinator.UpdateAccount(account);
            return;
        }

        if (_localState is { } local)
        {
            _localState = local with { Account = account };
            _publish(_localState, _enabled);
        }
    }

    public void PublishDisabled()
    {
        _enabled = false;
        PublishLocalState(
            QuotaRefreshStatus.Waiting,
            failureKind: null,
            suspended: true);
    }

    public void PublishBindingFailure()
    {
        _enabled = false;
        PublishLocalState(
            QuotaRefreshStatus.BindingUnavailable,
            failureKind: null,
            suspended: true);
    }

    public async Task<bool> StopAsync()
    {
        _publicationGate.Invalidate();
        var coordinator = _coordinator;
        if (coordinator is null)
        {
            _enabled = false;
            _verifier?.Dispose();
            _verifier = null;
            return false;
        }

        _enabled = false;
        var result = await coordinator.StopAsync(ShutdownGrace).ConfigureAwait(false);
        _verifier?.Dispose();
        _verifier = null;
        return result.Outcome == QuotaRefreshShutdownOutcome.TimedOut;
    }

    public async Task RemoveAsync()
    {
        _publicationGate.Invalidate();
        var coordinator = _coordinator;
        _coordinator = null;
        _enabled = false;
        if (coordinator is not null)
        {
            _ = await coordinator.StopAsync(ShutdownGrace).ConfigureAwait(false);
            coordinator.Dispose();
        }

        _verifier?.Dispose();
        _verifier = null;
        _configuration = null;
        _account = null;
        _localState = null;
        _publish(null, false);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _verifier?.Dispose();
        _coordinator?.Dispose();
    }

    private (QuotaRefreshCoordinator Coordinator, HmacQuotaBindingVerifier Verifier) CreateComponents(
        AccountConfiguration configuration,
        byte[] key,
        object generation)
    {
        var verifier = new HmacQuotaBindingVerifier(key, configuration.BindingFingerprint);
        try
        {
            return (CreateCoordinator(configuration, verifier, generation), verifier);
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
        var provider = CreateProvider(configuration, verifier);
        return new QuotaRefreshCoordinator(
            configuration.CreateQuotaAccount(),
            provider,
            _policy,
            _timeProvider,
            state => _publicationGate.TryPublish(generation, () => _publish(state, _enabled)));
    }

    private CodexQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        HmacQuotaBindingVerifier verifier)
    {
        var options = new CodexProviderOptions(configuration.ExecutablePath, configuration.CodexHome);
        return new CodexQuotaProvider(options, _timeProvider, verifier);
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

        _localState = CreateLocalState(account, status, failureKind, suspended);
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
