using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Facade for the local **Account Collection**. Enrollment, composition resolution,
/// local settings, and every running refresh runtime are separate modules; lifecycle
/// commands target one explicit **QuotaAccountId** and never an alias or list index.
/// </summary>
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

    /// <summary>The providers that can enroll an **Account** in this application.</summary>
    public IReadOnlyList<ProviderId> SupportedProviders => _enrollment.Providers;

    /// <summary>
    /// Reads the saved **Account Collection** once. It never calls a provider and never
    /// activates, binds, or edits an **Account**.
    /// </summary>
    public Task<LocalAccountLoadResult> ReadSavedCollectionAsync(CancellationToken cancellationToken) =>
        _store.LoadAsync(cancellationToken);

    public AccountConfiguration? GetConfiguration(QuotaAccountId accountId) =>
        _runtimes.TryGet(accountId, out var runtime) ? runtime.Configuration : null;

    /// <summary>The Accounts that exist now. A runtime without an Account yet is left out.</summary>
    public IReadOnlyList<QuotaAccountId> AccountIds =>
        [.. _runtimes.Runtimes.Select(runtime => runtime.Account).OfType<QuotaAccount>().Select(account => account.AccountId)];

    public bool TryReadQuotaState(QuotaAccountId accountId, out QuotaAccountState? state) =>
        _runtimes.TryReadCurrentState(accountId, out state);

    /// <summary>Loads the saved **Account Collection** and starts its enabled **Accounts**.</summary>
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

    /// <summary>
    /// Requests the refresh of the row action: one explicit manual attempt when the active
    /// coordinator is explicit-manual, and the existing Manual trigger otherwise.
    /// </summary>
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
