using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Holds the running quota runtime for one local account. It owns the Codex adapter
/// instance, its protected binding verifier, the per-account refresh coordinator, and
/// the publication guard that prevents an old account generation from reaching the UI.
/// </summary>
internal sealed class AccountRuntime : IDisposable, IAccountActivation
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _timeProvider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly Action<QuotaAccountState?, bool> _publish;
    private AccountConfiguration? _configuration;
    private QuotaAccount? _account;
    private QuotaRefreshCoordinator? _coordinator;
    private HmacQuotaBindingVerifier? _verifier;
    private bool _enabled;
    private bool _disposed;

    internal AccountRuntime(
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

    internal bool IsEnabled => _enabled;

    internal bool HasAccount => _configuration is not null;

    internal AccountConfiguration? Configuration => _configuration;

    internal QuotaAccount? Account => _account;

    internal QuotaAccountState? GetCurrentState()
    {
        var coordinator = _coordinator;
        if (coordinator is not null)
        {
            return coordinator.GetState();
        }

        return _account is null
            ? null
            : new QuotaAccountState
            {
                Account = _account,
                Status = QuotaRefreshStatus.Waiting,
                IsSuspended = true,
            };
    }

    internal bool TryRequestRefresh(QuotaRefreshTrigger trigger) =>
        _enabled && _coordinator?.RequestRefresh(trigger) == true;

    internal void SetLocalAccount(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
        _enabled = false;
    }

    public async Task ActivateAsync(AccountConfiguration configuration, byte[] key)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(key);

        var (coordinator, verifier) = CreateComponents(configuration, key);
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
        _enabled = true;
        coordinator.Start();
    }

    internal void UpdateConfiguration(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        _account = configuration.CreateQuotaAccount();
    }

    internal void UpdateAccount(QuotaAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        _account = account;
        var coordinator = _coordinator;
        if (coordinator is not null)
        {
            coordinator.UpdateAccount(account);
        }
        else
        {
            PublishLocalState(QuotaRefreshStatus.Waiting, failureKind: null, suspended: true);
        }
    }

    internal void PublishDisabled()
    {
        _enabled = false;
        PublishLocalState(QuotaRefreshStatus.Waiting, failureKind: null, suspended: true);
    }

    internal void PublishBindingFailure()
    {
        _enabled = false;
        PublishLocalState(
            QuotaRefreshStatus.AccountMismatch,
            QuotaFailureKind.AccountMismatch,
            suspended: true);
    }

    internal async Task<bool> StopAsync()
    {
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

    internal async Task RemoveAsync()
    {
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
        byte[] key)
    {
        var verifier = new HmacQuotaBindingVerifier(key, configuration.BindingFingerprint);
        try
        {
            return (CreateCoordinator(configuration, verifier), verifier);
        }
        catch
        {
            verifier.Dispose();
            throw;
        }
    }

    private QuotaRefreshCoordinator CreateCoordinator(
        AccountConfiguration configuration,
        HmacQuotaBindingVerifier verifier)
    {
        var options = new CodexProviderOptions(configuration.ExecutablePath, configuration.CodexHome);
        var provider = new CodexQuotaProvider(options, _timeProvider, verifier);
        QuotaRefreshCoordinator? coordinator = null;
        coordinator = new QuotaRefreshCoordinator(
            configuration.CreateQuotaAccount(),
            provider,
            _policy,
            _timeProvider,
            state =>
            {
                if (ReferenceEquals(_coordinator, coordinator))
                {
                    _publish(state, _enabled);
                }
            });
        return coordinator;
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

        _publish(
            new QuotaAccountState
            {
                Account = account,
                Failure = failureKind is { } kind ? new QuotaReadFailure(kind) : null,
                Status = status,
                IsSuspended = suspended,
            },
            _enabled);
    }
}
