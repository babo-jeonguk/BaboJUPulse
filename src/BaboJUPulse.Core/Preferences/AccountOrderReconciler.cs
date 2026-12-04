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
        var draftCurrent = new List<Guid>(configuredAccountIds.Count);
        var seen = new HashSet<Guid>();

        foreach (var accountId in draftOrder)
        {
            if (configured.Contains(accountId) && seen.Add(accountId))
            {
                draftCurrent.Add(accountId);
            }
        }

        foreach (var accountId in configuredAccountIds
                     .Distinct()
                     .Where(accountId => !seen.Contains(accountId))
                     .OrderBy(accountId => accountId.ToString("N", CultureInfo.InvariantCulture), StringComparer.Ordinal))
        {
            _ = seen.Add(accountId);
            draftCurrent.Add(accountId);
        }

        if (configuredAccountsAuthoritative)
        {
            return draftCurrent
                .Take(DisplayPreferencesValidator.MaximumAccountOrderEntries)
                .ToArray();
        }

        var maximum = DisplayPreferencesValidator.MaximumAccountOrderEntries;
        var result = new List<Guid>(Math.Min(
            draftCurrent.Count + preservedOrder.Count,
            maximum));
        var absentBudget = Math.Max(0, maximum - Math.Min(draftCurrent.Count, maximum));
        var draftIndex = 0;
        foreach (var accountId in preservedOrder)
        {
            if (!configured.Contains(accountId))
            {
                if (absentBudget > 0)
                {
                    result.Add(accountId);
                    absentBudget--;
                }

                continue;
            }

            if (result.Count >= maximum)
            {
                return result;
            }

            // Fill the preserved current-account slots with the draft order so a
            // temporarily absent ID keeps its position relative to its siblings.
            result.Add(draftIndex < draftCurrent.Count ? draftCurrent[draftIndex++] : accountId);
        }

        while (draftIndex < draftCurrent.Count &&
               result.Count < DisplayPreferencesValidator.MaximumAccountOrderEntries)
        {
            result.Add(draftCurrent[draftIndex++]);
        }

        return result;
    }
}
