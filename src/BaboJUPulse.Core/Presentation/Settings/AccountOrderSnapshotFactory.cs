using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// An invalid or ambiguous collection is not authoritative, so its missing accounts do not count as
/// removed.
/// </summary>
public static class AccountOrderSnapshotFactory
{
    public static async Task<AccountOrderSnapshot> ReadAsync(
        AccountManager accounts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var load = await accounts.ReadSavedCollectionAsync(cancellationToken).ConfigureAwait(false);
        return Create(load, accounts.Providers);
    }

    private static AccountOrderSnapshot Create(LocalAccountLoadResult load, ProviderCatalog providers)
    {
        var accounts = load.Accounts
            .Select(account => new AccountOrderEntry(
                account.AccountId,
                providers.Describe(new ProviderId(account.ProviderId)).AccountLabel,
                account.Alias,
                account.Enabled,
                account.PendingCleanupTargets is { Count: > 0 }))
            .ToArray();
        return new AccountOrderSnapshot(accounts, IsAuthoritative: !load.IsReadOnly);
    }
}
