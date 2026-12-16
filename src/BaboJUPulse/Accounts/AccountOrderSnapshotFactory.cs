using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Maps the local **Account Collection** load result to the compact ordering surface.
/// Invalid or ambiguously owned collections remain non-authoritative so absent
/// identifiers are preserved rather than treated as confirmed removals.
/// </summary>
internal static class AccountOrderSnapshotFactory
{
    internal static AccountOrderSnapshot Create(LocalAccountLoadResult load)
    {
        ArgumentNullException.ThrowIfNull(load);

        var accounts = load.Accounts
            .Select(account => new AccountOrderEntry(
                account.AccountId,
                ProviderDisplayName.Format(new ProviderId(account.ProviderId)),
                account.Alias,
                account.Enabled,
                account.PendingCleanupTargets is { Count: > 0 }))
            .ToArray();
        return new AccountOrderSnapshot(accounts, IsAuthoritative: !load.IsReadOnly);
    }
}
