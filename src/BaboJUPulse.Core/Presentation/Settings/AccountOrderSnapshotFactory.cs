using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Maps the local **Account Collection** load result to the compact ordering surface.
/// Invalid or ambiguously owned collections remain non-authoritative so absent
/// identifiers are preserved rather than treated as confirmed removals.
/// </summary>
public static class AccountOrderSnapshotFactory
{
    /// <summary>
    /// Reads configured accounts for the display-order settings surface. This is a
    /// non-provider local read and never activates, binds, or edits an Account.
    /// </summary>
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
