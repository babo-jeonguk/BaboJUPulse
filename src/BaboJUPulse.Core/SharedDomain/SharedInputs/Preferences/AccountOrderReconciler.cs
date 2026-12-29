using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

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

        // A snapshot that is not authoritative must not drop an identifier that an earlier order kept.
        // Over the limit, the newly observed identifiers are left out instead.
        var maximum = DisplayPreferencesValidator.MaximumAccountOrderEntries;
        var result = new List<Guid>(Math.Min(
            draftCurrent.Count + preservedOrder.Count,
            maximum));
        var resultIds = new HashSet<Guid>();
        var seenPreserved = new HashSet<Guid>();
        var draftIndex = 0;
        foreach (var accountId in preservedOrder)
        {
            if (result.Count >= maximum)
            {
                break;
            }

            if (!seenPreserved.Add(accountId))
            {
                continue;
            }

            if (configured.Contains(accountId))
            {
                // A temporarily absent identifier keeps its position among the others.
                var fill = draftIndex < draftCurrent.Count ? draftCurrent[draftIndex++] : accountId;
                if (resultIds.Add(fill))
                {
                    result.Add(fill);
                }
            }
            else if (resultIds.Add(accountId))
            {
                result.Add(accountId);
            }
        }

        while (draftIndex < draftCurrent.Count &&
               result.Count < maximum)
        {
            var accountId = draftCurrent[draftIndex++];
            if (resultIds.Add(accountId))
            {
                result.Add(accountId);
            }
        }

        return result;
    }
}
