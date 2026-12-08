using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Preferences;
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

    private readonly LocalAccountStore _store;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentCoordinator _enrollment;
    private readonly AccountSettingsService _settings;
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
        _ownership = ownership;
    }

    internal IReadOnlyList<AccountProviderChoice> Providers => _enrollment.Providers;

    internal async Task<IReadOnlyList<AccountProviderChoice>> GetAvailableProvidersAsync(
        CancellationToken cancellationToken)
    {
        var load = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (load.IsReadOnly)
        {
            return [];
        }

        if (load.Accounts.Count >= ProviderEnrollmentPolicy.MaximumAccounts)
        {
            return [];
        }

        var reserved = load.Accounts
            .Select(account => account.ProviderId)
            .ToHashSet(StringComparer.Ordinal);
        return _enrollment.Providers
            .Where(provider =>
                ProviderEnrollmentPolicy.AllowsMultipleAccounts(provider.ProviderId.Value) ||
                !reserved.Contains(provider.ProviderId.Value))
            .ToArray();
    }

    internal static string DescribeUnavailableProviders(LocalAccountLoadResult load)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (load.IsReadOnly)
        {
            return ReadOnlyCollectionRecoveryMessage;
        }

        if (load.Accounts.Count >= ProviderEnrollmentPolicy.MaximumAccounts)
        {
            return "The local limit of 32 configured or recoverable accounts has been reached. Remove an account before adding another.";
        }

        return "Antigravity already has its one supported account in this release. Remove the existing Antigravity account before adding another; Claude Code, Codex, and OpenCode Go still allow another account with a distinct context.";
    }

    internal AccountConfiguration? GetConfiguration(QuotaAccountId accountId) =>
        _runtimes.TryGet(accountId, out var runtime) ? runtime.Configuration : null;

    internal QuotaAccountState? GetCurrentState(QuotaAccountId accountId) =>
        _runtimes.TryGet(accountId, out var runtime) ? runtime.GetCurrentState() : null;

    internal bool TryRequestRefresh(QuotaAccountId accountId, QuotaRefreshTrigger trigger) =>
        _runtimes.TryGet(accountId, out var runtime) && runtime.TryRequestRefresh(trigger);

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
