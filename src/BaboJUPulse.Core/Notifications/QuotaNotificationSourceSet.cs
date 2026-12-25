using BaboJUPulse.Core.Accounts;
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
///
/// A numeric runtime generation is also retained after a local invalidation or removal,
/// so a late read from a retired generation cannot resurrect an earlier lifecycle. A
/// coherent lifecycle version rejects an in-flight read captured before a later local
/// disable or failure within the same runtime generation. A genuinely new activation
/// advances the session-local generation, starts a new version baseline, and is accepted
/// even when its content time is older. Removal retains only the generation fence, not the
/// stale source;
/// retained fences are bounded and trimmed independently of active sources. Equal content
/// at the same receipt time remains the same evidence, while a newer local receipt can
/// make a genuinely current passive observation eligible without turning a changed
/// timestamp or alias into a new generation.
/// </summary>
internal sealed class QuotaNotificationSourceSet
{
    private const int MaximumRetainedGenerations = ProviderEnrollmentPolicy.MaximumAccounts;

    private readonly Dictionary<QuotaAccountId, SourceEntry> _entries = [];
    private readonly Dictionary<QuotaAccountId, long> _retiredOrder = [];
    private long _retirementSequence;

    public int Count
    {
        get
        {
            var count = 0;
            foreach (var entry in _entries.Values)
            {
                if (entry.Source is not null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    internal int RetainedGenerationCount
    {
        get
        {
            var count = 0;
            foreach (var entry in _entries.Values)
            {
                if (entry.Source is null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public IReadOnlyList<NotificationQuotaSource> ActiveSources
    {
        get
        {
            var sources = new List<NotificationQuotaSource>(_entries.Count);
            foreach (var entry in _entries.Values)
            {
                if (entry.Source is { } source)
                {
                    sources.Add(source);
                }
            }

            return sources;
        }
    }

    /// <summary>
    /// Publishes one account state. A null state is an authoritative removal that keeps
    /// the last known generation as a bounded fence. Callers serialize access with the
    /// owner that assembles the notification snapshot.
    /// </summary>
    public void Publish(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        if (state is null)
        {
            Retire(accountId);
            return;
        }

        var nextGeneration = state.RuntimeGeneration;
        var nextVersion = state.LifecycleVersion;
        var isNewGeneration = false;
        if (!_entries.TryGetValue(accountId, out var entry))
        {
            entry = new SourceEntry();
            _entries[accountId] = entry;
        }
        else
        {
            isNewGeneration = nextGeneration is { } candidateGeneration &&
                (entry.HighestGeneration is not { } highestGeneration ||
                    candidateGeneration > highestGeneration);

            if (!isNewGeneration)
            {
                if (nextVersion > 0 &&
                    entry.HighestLifecycleVersion > 0 &&
                    nextVersion < entry.HighestLifecycleVersion)
                {
                    // An in-flight read captured before a later local invalidation cannot
                    // resurrect the older enabled state within the same lifecycle.
                    return;
                }

                if (nextGeneration is { } next &&
                    entry.HighestGeneration is { } highest &&
                    next < highest)
                {
                    // A retired or superseded generation cannot overwrite a known later
                    // lifecycle, even when an enabled transition or missing current source
                    // would otherwise look acceptable.
                    return;
                }

                if (entry.Source is null)
                {
                    if (nextGeneration is not { } activation)
                    {
                        // A local state without a generation is not evidence of a new
                        // activation after removal. Only a later generation can rebind the
                        // account.
                        return;
                    }

                    if (entry.HighestGeneration is { } retired &&
                        activation <= retired)
                    {
                        return;
                    }

                    _retiredOrder.Remove(accountId);
                }
            }
        }

        // A local disable or failure carries no new generation. Keep the last known numeric
        // generation on that authoritative invalidation instead of erasing the lifecycle
        // identity, so a temporarily invalid same-generation observation is distinguishable
        // from a real new activation.
        var incomingState = state;
        if (nextGeneration is null &&
            IsAuthoritativeInvalidation(state) &&
            entry.HighestGeneration is { } retainedGeneration)
        {
            incomingState = state with { RuntimeGeneration = retainedGeneration };
        }

        var incoming = new NotificationQuotaSource(state.Account, isEnabled, incomingState);
        if (!isNewGeneration &&
            entry.Source is { } current &&
            !Supersedes(current, incoming))
        {
            return;
        }

        entry.Source = incoming;
        if (nextGeneration is { } generation)
        {
            entry.HighestGeneration = generation;
        }

        if (isNewGeneration)
        {
            // A replacement runtime has its own lifecycle counter, so adopting a newer
            // generation also starts a new version baseline instead of keeping the retired
            // runtime's larger value.
            entry.HighestLifecycleVersion = nextVersion;
        }
        else if (nextVersion > entry.HighestLifecycleVersion)
        {
            entry.HighestLifecycleVersion = nextVersion;
        }

        _retiredOrder.Remove(accountId);
        TrimRetainedGenerations();
    }

    public void Clear()
    {
        _entries.Clear();
        _retiredOrder.Clear();
        _retirementSequence = 0;
    }

    private void Retire(QuotaAccountId accountId)
    {
        if (!_entries.TryGetValue(accountId, out var entry))
        {
            return;
        }

        entry.Source = null;
        if (entry.HighestGeneration is null)
        {
            _entries.Remove(accountId);
            _retiredOrder.Remove(accountId);
            return;
        }

        _retiredOrder[accountId] = ++_retirementSequence;
        TrimRetainedGenerations();
    }

    private void TrimRetainedGenerations()
    {
        // The feed bound is defensive state, not the authority for a late read. The
        // Account runtime publication gate suppresses a read from an invalidated lifecycle
        // before it reaches this set; trimming only prevents retired fences from growing
        // without limit across process lifetime.
        while (_retiredOrder.Count > MaximumRetainedGenerations)
        {
            QuotaAccountId? oldest = null;
            var oldestSequence = long.MaxValue;
            foreach (var pair in _retiredOrder)
            {
                if (pair.Value < oldestSequence)
                {
                    oldest = pair.Key;
                    oldestSequence = pair.Value;
                }
            }

            if (oldest is not { } retired)
            {
                return;
            }

            _retiredOrder.Remove(retired);
            if (_entries.TryGetValue(retired, out var entry) && entry.Source is null)
            {
                _entries.Remove(retired);
            }
        }
    }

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
            // disable and failure publications are annotated with the retained generation
            // before this comparison and are handled as authoritative invalidation below.
            return false;
        }

        if (existing.IsEnabled != incoming.IsEnabled)
        {
            return SupersedesEnablementChange(existing, incoming);
        }

        if (invalidates)
        {
            // A failure, suspension, staleness, disabled state, or removed observation
            // supersedes an older eligible source so a stale condition cannot survive it.
            return true;
        }

        return SupersedesObservation(existing, incoming);
    }

    private static bool SupersedesEnablementChange(
        NotificationQuotaSource existing,
        NotificationQuotaSource incoming)
    {
        if (existing.IsEnabled || !incoming.IsEnabled)
        {
            // Disablement is authoritative lifecycle state, not stale content.
            return true;
        }

        // A newer runtime generation is accepted before this helper is reached. Within the
        // same generation, allow a genuinely newer lifecycle version to recover a temporary
        // invalidation, but reject a same-generation in-flight enabled read from before the
        // disable.
        var currentVersion = existing.State?.LifecycleVersion ?? 0;
        var nextVersion = incoming.State?.LifecycleVersion ?? 0;
        return nextVersion > currentVersion;
    }

    private static bool SupersedesObservation(
        NotificationQuotaSource existing,
        NotificationQuotaSource incoming)
    {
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

        if (nextObservation.AcquiredAt != currentObservation.AcquiredAt)
        {
            // Passive capture may preserve its value-content time across repeated receipts.
            // A newer local receipt is genuinely current evidence even when the content is
            // identical, while the policy still sees an equal content time and does not
            // duplicate an alert.
            return nextObservation.AcquiredAt > currentObservation.AcquiredAt;
        }

        // Equal content and receipt: an invalidation transition at the same evidence was
        // handled above. Returning to eligibility at the same evidence must not resurrect a
        // condition that an authoritative invalidation superseded.
        return !IsAuthoritativeInvalidation(existing.State);
    }

    private static bool IsAuthoritativeInvalidation(QuotaAccountState? state) =>
        state is null ||
        !state.IsNotificationEligible ||
        state.Failure is not null ||
        state.IsSuspended ||
        state.IsStale ||
        state.Status != QuotaRefreshStatus.Ready ||
        state.Observation is null;

    private sealed class SourceEntry
    {
        internal NotificationQuotaSource? Source { get; set; }

        internal long? HighestGeneration { get; set; }

        internal long HighestLifecycleVersion { get; set; }
    }
}
