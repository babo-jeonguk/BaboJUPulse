using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Keeps the latest authoritative quota publication for each local **Account** so the
/// notification snapshot sees one current source per account. Reconciliation is
/// generation-aware and lifecycle-aware: a replacement runtime generation, a
/// disablement, a failure, staleness, suspension, or removal supersedes older content,
/// and a superseded generation or older eligible content cannot overwrite the current
/// source or resurrect an invalidated condition. The set is bounded by the published
/// account count and never starts a provider request.
/// </summary>
public sealed class QuotaNotificationSourceSet
{
    private readonly Dictionary<QuotaAccountId, NotificationQuotaSource> _sources = [];

    public int Count => _sources.Count;

    public IReadOnlyList<NotificationQuotaSource> ActiveSources => [.. _sources.Values];

    /// <summary>
    /// Publishes one account state. A null state is an authoritative removal. Callers
    /// serialize access with the owner that assembles the notification snapshot.
    /// </summary>
    public void Publish(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        if (state is null)
        {
            _sources.Remove(accountId);
            return;
        }

        var incoming = new NotificationQuotaSource(state.Account, isEnabled, state);
        if (_sources.TryGetValue(accountId, out var existing) && !Supersedes(existing, incoming))
        {
            return;
        }

        _sources[accountId] = incoming;
    }

    public void Clear() => _sources.Clear();

    private static bool Supersedes(NotificationQuotaSource existing, NotificationQuotaSource incoming)
    {
        var currentGeneration = existing.State?.RuntimeGeneration;
        var nextGeneration = incoming.State?.RuntimeGeneration;
        var invalidates = IsAuthoritativeInvalidation(incoming.State);

        if (currentGeneration is { } current &&
            nextGeneration is { } next &&
            current != next)
        {
            // Two annotated runtime generations are ordered numerically. A newer generation
            // supersedes old content even when its content time is older, and a superseded
            // generation cannot overwrite the current one.
            return next > current;
        }

        if (nextGeneration is null &&
            currentGeneration is not null &&
            !invalidates &&
            existing.IsEnabled == incoming.IsEnabled)
        {
            // An unannotated eligible read cannot overwrite a known generation. Local
            // disable and failure publications carry no generation, so they are handled as
            // authoritative invalidation below instead of being discarded.
            return false;
        }

        if (existing.IsEnabled != incoming.IsEnabled)
        {
            // Enablement is authoritative lifecycle state, not stale content.
            return true;
        }

        if (invalidates)
        {
            // A failure, suspension, staleness, disabled state, or removed observation
            // supersedes an older eligible source so a stale condition cannot survive it.
            return true;
        }

        if (incoming.State?.Observation is not { } nextObservation)
        {
            // Defensive: an eligible state always carries an observation. Never replace
            // current content when the incoming content cannot be identified.
            return false;
        }

        if (existing.State?.Observation is not { } currentObservation)
        {
            return true;
        }

        if (nextObservation.ObservedAt != currentObservation.ObservedAt)
        {
            // Eligible content is ordered by its value-content time. An older observation
            // cannot replace newer content or resurrect an invalidated condition.
            return nextObservation.ObservedAt > currentObservation.ObservedAt;
        }

        // Equal content: an invalidation transition at the same content was handled above.
        // Returning to eligibility at the same content must not resurrect a condition that
        // an authoritative invalidation superseded.
        return !IsAuthoritativeInvalidation(existing.State);
    }

    private static bool IsAuthoritativeInvalidation(QuotaAccountState? state) =>
        state is null ||
        state.Failure is not null ||
        state.IsSuspended ||
        state.IsStale ||
        state.Status != QuotaRefreshStatus.Ready ||
        state.Observation is null;
}
