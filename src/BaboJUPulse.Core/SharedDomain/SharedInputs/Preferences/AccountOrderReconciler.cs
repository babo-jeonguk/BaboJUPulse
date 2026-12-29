using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

/// <summary>
/// Reconciles a user's account order with a current **Account Collection** snapshot.
/// A confirmed, readable collection prunes removed identifiers. A read-only, unreadable,
/// or unavailable collection preserves absent identifiers instead of guessing ownership.
/// New identifiers append in a deterministic local-ID order. When a non-authoritative
/// union exceeds the stored bound, previously preserved identifiers win and surplus newly
/// observed identifiers are left for deterministic presentation append.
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

        // A non-authoritative snapshot must not silently discard an identifier that a
        // previous durable order preserved. Every preserved position is kept, and newly
        // observed current identifiers fill any remaining capacity. If the union exceeds
        // the existing 32-entry bound, the surplus identifiers are the newly observed
        // ones, which presentation appends deterministically as unlisted accounts.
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
                // Fill preserved current-account slots from the draft order so a
                // temporarily absent ID keeps its position relative to its siblings.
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
