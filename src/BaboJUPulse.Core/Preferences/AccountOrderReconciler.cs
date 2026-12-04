using System.Globalization;

namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// Reconciles a user's account order with a current **Account Collection** snapshot.
/// A confirmed, readable collection prunes removed identifiers. A read-only, unreadable,
/// or unavailable collection preserves absent identifiers instead of guessing ownership.
/// New identifiers append in a deterministic local-ID order.
/// </summary>
public static class AccountOrderReconciler
{
    public static IReadOnlyList<Guid> Reconcile(
        IReadOnlyList<Guid> draftOrder,
        IReadOnlyList<Guid> preservedOrder,
        IReadOnlyList<Guid> configuredAccountIds,
        bool configuredAccountsAuthoritative)
    {
        ArgumentNullException.ThrowIfNull(draftOrder);
        ArgumentNullException.ThrowIfNull(preservedOrder);
        ArgumentNullException.ThrowIfNull(configuredAccountIds);

        var configured = new HashSet<Guid>(configuredAccountIds);
        var result = new List<Guid>(Math.Min(
            configuredAccountIds.Count + preservedOrder.Count,
            DisplayPreferencesValidator.MaximumAccountOrderEntries));
        var seen = new HashSet<Guid>();

        foreach (var accountId in draftOrder)
        {
            if (configured.Contains(accountId) && seen.Add(accountId))
            {
                result.Add(accountId);
            }
        }

        if (!configuredAccountsAuthoritative)
        {
            foreach (var accountId in preservedOrder)
            {
                if (!configured.Contains(accountId) &&
                    seen.Add(accountId) &&
                    result.Count < DisplayPreferencesValidator.MaximumAccountOrderEntries)
                {
                    result.Add(accountId);
                }
            }
        }

        foreach (var accountId in configuredAccountIds
                     .Distinct()
                     .Where(accountId => !seen.Contains(accountId))
                     .OrderBy(accountId => accountId.ToString("N", CultureInfo.InvariantCulture), StringComparer.Ordinal))
        {
            if (result.Count >= DisplayPreferencesValidator.MaximumAccountOrderEntries)
            {
                break;
            }

            _ = seen.Add(accountId);
            result.Add(accountId);
        }

        return result;
    }
}
