using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Accounts;

public sealed record AccountProviderChoice(
    ProviderId ProviderId,
    string DisplayName,
    string Detail);

/// <summary>
/// Facade for the local **Account Collection**. Enrollment, composition resolution,
/// local settings, and every running refresh runtime are separate modules; lifecycle
/// commands target one explicit **QuotaAccountId** and never an alias or list index.
/// </summary>
internal sealed class AccountManager : IDisposable
{
    internal const string ReadOnlyCollectionRecoveryMessage =
        "The saved account collection needs recovery. Quota monitoring is paused; no account was changed. Exit BaboJUPulse and follow the account recovery guide in the README.";

    internal const string AccountLimitMessage =
        "The local limit of 32 configured or recoverable accounts has been reached. Remove an account before adding another.";

    private readonly LocalAccountStore _store;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentCoordinator _enrollment;
    private readonly AccountSettingsService _settings;
    private readonly AccountRefreshControl _refresh;
    private readonly IDisposable? _ownership;
    private bool _disposed;

    internal AccountManager(
        LocalAccountStore store,
        TimeProvider timeProvider,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Action<string> showMessage,
        IDisposable? ownership = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(compositions);
        ArgumentNullException.ThrowIfNull(publish);
        ArgumentNullException.ThrowIfNull(showMessage);

        if (compositions.Count == 0)
        {
            throw new ArgumentException("At least one provider composition is required.", nameof(compositions));
        }

        var components = AccountManagerComposition.Create(
            new AccountManagerInputs(
                store,
                timeProvider,
                compositions,
                publish,
                showMessage));
        _store = store;
        _runtimes = components.Runtimes;
        _enrollment = components.Enrollment;
        _settings = components.Settings;
        _refresh = new AccountRefreshControl(_runtimes);
        _ownership = ownership;
    }

    internal AccountRefreshControl Refresh => _refresh;

    internal IReadOnlyList<AccountProviderChoice> Providers => _enrollment.Providers;

    /// <summary>
    /// Reads one coherent availability snapshot for the Add account window from the
    /// current local **Account Collection** and the supported provider compositions. The
    /// projection shares provider-local reservation policy and reason logic in Core; it
    /// never enables a provider from a stale list or mutates local state.
    /// </summary>
    internal async Task<AddAccountAvailability> GetAddAccountAvailabilityAsync(
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var supportedProviders = new ProviderId[_enrollment.Providers.Count];
        for (var index = 0; index < supportedProviders.Length; index++)
        {
            supportedProviders[index] = _enrollment.Providers[index].ProviderId;
        }

        return AddAccountAvailabilityProjector.Project(
            load,
            supportedProviders,
            ReadOnlyCollectionRecoveryMessage,
            AccountLimitMessage);
    }

    internal AccountConfiguration? GetConfiguration(QuotaAccountId accountId) =>
        _runtimes.TryGet(accountId, out var runtime) ? runtime.Configuration : null;

    /// <summary>The Accounts that exist now. A runtime without an Account yet is left out.</summary>
    internal IReadOnlyList<QuotaAccountId> AccountIds =>
        [.. _runtimes.Runtimes.Select(runtime => runtime.Account).OfType<QuotaAccount>().Select(account => account.AccountId)];

    internal bool TryReadQuotaState(QuotaAccountId accountId, out QuotaAccountState? state) =>
        _runtimes.TryReadCurrentState(accountId, out state);

    internal Task<LocalAccountLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _settings.LoadAsync(cancellationToken);

    /// <summary>
    /// Reads configured accounts for the display-order settings surface. This is a
    /// non-provider local read and never activates, binds, or edits an Account.
    /// </summary>
    internal async Task<AccountOrderSnapshot> LoadAccountOrderSnapshotAsync(
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return AccountOrderSnapshotFactory.Create(load);
    }

    internal Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        _enrollment.EnrollAsync(providerId, request, cancellationToken);

    internal Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        _enrollment.EnrollAsync(providerId, request, providerSecret, cancellationToken);

    internal Task<AccountOperationResult> RebindAsync(
        QuotaAccountId accountId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        _enrollment.RebindAsync(accountId, request, cancellationToken);

    internal Task<AccountOperationResult> EnableAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken) =>
        _settings.EnableAsync(accountId, cancellationToken);

    internal Task<AccountOperationResult> DisableAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken) =>
        _settings.DisableAsync(accountId, cancellationToken);

    internal Task<AccountOperationResult> UpdateAliasAsync(
        QuotaAccountId accountId,
        string alias,
        CancellationToken cancellationToken) =>
        _settings.UpdateAliasAsync(accountId, alias, cancellationToken);

    internal Task<AccountOperationResult> RemoveAsync(
        QuotaAccountId accountId,
        CancellationToken cancellationToken) =>
        _settings.RemoveAsync(accountId, cancellationToken);

    internal Task<bool> StopAsync() => _runtimes.StopAllAsync();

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
