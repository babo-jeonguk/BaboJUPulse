using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed class AccountManager : IDisposable
{
    private readonly LocalAccountStore _store;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentCoordinator _enrollment;
    private readonly AccountSettingsService _settings;
    private readonly IDisposable? _ownership;
    private bool _disposed;

    public AccountManager(
        LocalAccountStore store,
        IAccountKeyStore keyStore,
        TimeProvider timeProvider,
        ProviderCatalog providers,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Action<string> showMessage,
        IDisposable? ownership = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(keyStore);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(compositions);
        ArgumentNullException.ThrowIfNull(publish);
        ArgumentNullException.ThrowIfNull(showMessage);

        var components = AccountManagerComposition.Create(
            new AccountManagerInputs(
                store,
                keyStore,
                timeProvider,
                providers,
                compositions,
                publish,
                showMessage));
        Providers = providers;
        _store = store;
        _runtimes = components.Runtimes;
        _enrollment = components.Enrollment;
        _settings = components.Settings;
        _ownership = ownership;
    }

    public ProviderCatalog Providers { get; }

    public IReadOnlyList<ProviderId> SupportedProviders => _enrollment.Providers;

    public Task<LocalAccountLoadResult> ReadSavedCollectionAsync(CancellationToken cancellationToken) =>
        _store.LoadAsync(cancellationToken);

    public AccountConfiguration? GetConfiguration(QuotaAccountId accountId) =>
        _runtimes.TryGet(accountId, out var runtime) ? runtime.Configuration : null;

    /// <summary>Leaves out a runtime that has no **Account** yet.</summary>
    public IReadOnlyList<QuotaAccountId> AccountIds =>
        [.. _runtimes.Runtimes.Select(runtime => runtime.Account).OfType<QuotaAccount>().Select(account => account.AccountId)];

    public bool TryReadQuotaState(QuotaAccountId accountId, out QuotaAccountState? state) =>
        _runtimes.TryReadCurrentState(accountId, out state);

    /// <summary>Also starts the enabled **Accounts**.</summary>
    public Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _settings.LoadAsync(cancellationToken);

    public Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        _enrollment.EnrollAsync(providerId, request, cancellationToken);

    public Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        _enrollment.EnrollAsync(providerId, request, providerSecret, cancellationToken);

    public Task<AccountOperationResult> RebindAsync(
        QuotaAccountId accountId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        _enrollment.RebindAsync(accountId, request, cancellationToken);

    public Task<AccountOperationResult> EnableAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken) =>
        _settings.EnableAsync(accountId, cancellationToken);

    public Task<AccountOperationResult> DisableAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken) =>
        _settings.DisableAsync(accountId, cancellationToken);

    public Task<AccountOperationResult> UpdateAliasAsync(
        QuotaAccountId accountId,
        string alias,
        CancellationToken cancellationToken) =>
        _settings.UpdateAliasAsync(accountId, alias, cancellationToken);

    public Task<AccountOperationResult> RemoveAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken) =>
        _settings.RemoveAsync(accountId, cancellationToken);

    public bool TryRequestRefresh(QuotaAccountId accountId, QuotaRefreshTrigger trigger) =>
        _runtimes.TryGet(accountId, out var runtime) && runtime.TryRequestRefresh(trigger);

    public bool TryRequestRowRefresh(QuotaAccountId accountId, out QuotaAccountState? explicitAdmission)
    {
        explicitAdmission = null;
        return _runtimes.TryGet(accountId, out var runtime) &&
            runtime.TryRequestRowRefresh(out explicitAdmission);
    }

    public Task<bool> StopAsync() => _runtimes.StopAllAsync();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AccountManagerShutdown.Dispose(_runtimes, _store, _ownership);
    }
}
