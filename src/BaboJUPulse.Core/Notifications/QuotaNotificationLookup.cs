using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Finds the current eligible observation for a quota condition so delivery-time
/// revalidation and evaluation share one definition of a valid source.
/// </summary>
internal static class QuotaNotificationLookup
{
    internal static bool TryFindCurrentWindow(
        NotificationSnapshot snapshot,
        NotificationConditionKey key,
        long? identity,
        out DateTimeOffset observedAt,
        out decimal remaining)
    {
        observedAt = default;
        remaining = 0m;

        if (key.AccountId is not { } accountId ||
            key.ProviderId is not { } providerId ||
            key.WindowKey is not { } windowKey)
        {
            return false;
        }

        foreach (var source in snapshot.Quotas)
        {
            if (source.Account.AccountId.Value != accountId ||
                source.Account.ProviderId.Value != providerId ||
                !source.IsEnabled ||
                source.State is not { } state ||
                state.RuntimeGeneration != identity ||
                !IsEligible(state) ||
                state.Observation is not { } observation ||
                observation.ObservedAt > snapshot.Now)
            {
                continue;
            }

            foreach (var candidate in observation.Windows)
            {
                // An elapsed reset instant is not current eligible evidence.
                if (string.Equals(candidate.Key, windowKey, StringComparison.Ordinal) &&
                    !candidate.IsExpiredAt(snapshot.Now) &&
                    candidate.RemainingPercent is decimal remainingPercent)
                {
                    observedAt = observation.ObservedAt;
                    remaining = remainingPercent;
                    return true;
                }
            }
        }

        return false;
    }

    internal static bool IsEligible(QuotaAccountState state) =>
        state.IsNotificationEligible &&
        !state.IsSuspended &&
        !state.IsStale &&
        state.Failure is null &&
        state.Status == QuotaRefreshStatus.Ready &&
        state.Observation is not null;
}
