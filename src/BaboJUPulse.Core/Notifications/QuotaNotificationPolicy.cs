using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Owns the bounded quota condition state and the eligibility, identity, hysteresis,
/// rearm, and observed-recovery rules. It reads only typed current observations and never
/// calls a provider or changes an account record.
/// </summary>
internal sealed class QuotaNotificationPolicy
{
    private readonly NotificationPolicyOptions _options;
    private readonly Dictionary<NotificationConditionKey, QuotaConditionState> _conditions = [];
    private readonly Dictionary<Guid, long?> _accountIdentities = [];
    private readonly Dictionary<Guid, DateTimeOffset> _lastObservationAt = [];
    private NotificationPreferences _preferences;

    internal QuotaNotificationPolicy(
        NotificationPreferences preferences,
        NotificationPolicyOptions options)
    {
        _preferences = preferences;
        _options = options;
    }

    internal int ConditionCount => _conditions.Count;

    internal void ApplyPreferences(NotificationPreferences preferences)
    {
        _preferences = preferences;
        Clear();
    }

    internal void Clear()
    {
        _conditions.Clear();
        _accountIdentities.Clear();
        _lastObservationAt.Clear();
    }

    /// <summary>
    /// Marks the current conditions as having lost evaluation continuity across a
    /// wall-clock discontinuity. Fired state and cooldown are preserved; positive evidence
    /// in the first following observation can rearm a condition, but the unobserved
    /// transition never produces a recovery alert. Disablement, identity change, window
    /// lifecycle change, settings change, or process restart still discard state normally.
    /// </summary>
    internal void SuspendContinuity()
    {
        foreach (var state in _conditions.Values)
        {
            state.RecoveryContinuitySuspended = true;
        }
    }

    internal void Evaluate(
        NotificationSnapshot snapshot,
        bool allowSubmission,
        List<NotificationCandidate> candidates)
    {
        var activeAccounts = new HashSet<Guid>();
        foreach (var source in snapshot.Quotas)
        {
            var accountId = source.Account.AccountId.Value;
            activeAccounts.Add(accountId);

            if (!source.IsEnabled || source.State is not { } state)
            {
                RemoveAccount(accountId);
                continue;
            }

            if (_accountIdentities.TryGetValue(accountId, out var knownIdentity))
            {
                if (knownIdentity != state.RuntimeGeneration)
                {
                    RemoveAccount(accountId);
                    _accountIdentities[accountId] = state.RuntimeGeneration;
                }
            }
            else
            {
                _accountIdentities[accountId] = state.RuntimeGeneration;
            }

            if (!QuotaNotificationLookup.IsEligible(state) || state.Observation is not { } observation)
            {
                continue;
            }

            EvaluateObservation(
                source.Account,
                observation,
                snapshot.Now,
                snapshot.MonotonicTicks,
                allowSubmission,
                candidates);
        }

        foreach (var accountId in _accountIdentities.Keys.ToArray())
        {
            if (!activeAccounts.Contains(accountId))
            {
                RemoveAccount(accountId);
            }
        }
    }

    internal bool Validate(NotificationCandidate candidate, NotificationSnapshot snapshot)
    {
        if (!_conditions.TryGetValue(candidate.Key, out var state) ||
            state.LastObservedAt != candidate.EvaluatedAt ||
            candidate.Key.AccountId is not { } accountId ||
            !_accountIdentities.TryGetValue(accountId, out var identity) ||
            !QuotaNotificationLookup.TryFindCurrentWindow(
                snapshot,
                candidate.Key,
                identity,
                out var observedAt,
                out _,
                out var remaining) ||
            observedAt != candidate.EvaluatedAt)
        {
            // The candidate must still describe the exact current observation. A changed
            // observation, identity, enablement, readiness, or expired reset is rejected
            // before submission instead of displaying stale values.
            return false;
        }

        if (candidate.Kind == NotificationCandidateKind.QuotaRecovery)
        {
            return state.IsFired && remaining >= _preferences.QuotaClearRemainingPercent;
        }

        return !state.IsFired && remaining <= _preferences.QuotaLowRemainingPercent;
    }

    internal void Accept(
        NotificationCandidate candidate,
        DateTimeOffset acceptedAt,
        long acceptedMonotonicTicks)
    {
        _ = acceptedAt;
        if (!_conditions.TryGetValue(candidate.Key, out var state))
        {
            return;
        }

        var rearmed = candidate.Kind == NotificationCandidateKind.QuotaRecovery;
        state.IsFired = !rearmed;
        state.NextAllowedAlertTicks = acceptedMonotonicTicks + _options.PerConditionCooldown.Ticks;
    }

    private void EvaluateObservation(
        QuotaAccount account,
        QuotaObservation observation,
        DateTimeOffset now,
        long monotonicTicks,
        bool allowSubmission,
        List<NotificationCandidate> candidates)
    {
        if (observation.ObservedAt > now)
        {
            return;
        }

        var accountId = account.AccountId.Value;
        var isNewContent = !_lastObservationAt.TryGetValue(accountId, out var lastObserved) ||
            observation.ObservedAt > lastObserved;
        if (!isNewContent && observation.ObservedAt < lastObserved)
        {
            return;
        }

        if (isNewContent)
        {
            _lastObservationAt[accountId] = observation.ObservedAt;
            var presentWindowKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var window in observation.Windows)
            {
                if (window.ValueKind == QuotaWindowValueKind.Percent)
                {
                    presentWindowKeys.Add(window.Key);
                }
            }

            ExpireMissingWindows(accountId, presentWindowKeys);
        }

        foreach (var window in observation.Windows)
        {
            if (window.ValueKind == QuotaWindowValueKind.Percent)
            {
                EvaluateWindow(
                    account,
                    window,
                    observation.ObservedAt,
                    isNewContent,
                    now,
                    monotonicTicks,
                    allowSubmission,
                    candidates);
            }
        }
    }

    private void EvaluateWindow(
        QuotaAccount account,
        QuotaWindow window,
        DateTimeOffset observedAt,
        bool isNewContent,
        DateTimeOffset now,
        long monotonicTicks,
        bool allowSubmission,
        List<NotificationCandidate> candidates)
    {
        var key = NotificationConditionKey.ForQuota(
            account.AccountId.Value,
            account.ProviderId.Value,
            window.Key);

        if (window.ResetsAt is { } resetsAt && resetsAt <= now)
        {
            if (_conditions.TryGetValue(key, out var expired))
            {
                expired.LastObservedAt = observedAt;
            }

            return;
        }

        var remaining = QuotaNotificationMessageFactory.RemainingPercent(window);
        if (remaining < 0m || remaining > QuotaWindow.MaximumPercent)
        {
            return;
        }

        var quota = GetOrCreateQuota(key);
        if (quota is null || !IsNewer(quota, observedAt))
        {
            return;
        }

        quota.LastObservedAt = observedAt;
        var recoveryWasSuspended = quota.RecoveryContinuitySuspended;
        if (isNewContent)
        {
            // Only new content re-establishes evaluation continuity. Re-evaluating the same
            // passive content does not clear the suspension or confirm a transition.
            quota.RecoveryContinuitySuspended = false;
        }

        if (remaining <= _preferences.QuotaLowRemainingPercent)
        {
            if (quota.IsFired || monotonicTicks < quota.NextAllowedAlertTicks)
            {
                return;
            }

            if (allowSubmission)
            {
                candidates.Add(QuotaNotificationMessageFactory.CreateLow(
                    key,
                    account,
                    window,
                    remaining,
                    observedAt));
            }

            return;
        }

        if (remaining >= _preferences.QuotaClearRemainingPercent && quota.IsFired)
        {
            if (recoveryWasSuspended)
            {
                if (!isNewContent)
                {
                    // Unchanged passive content cannot confirm a recovery transition.
                    return;
                }

                // The transition happened while evaluation continuity was lost. The fresh
                // high observation rearms the condition, but no recovery is inferred from
                // the missing interval or reported as an observed recovery.
                quota.IsFired = false;
                quota.NextAllowedAlertTicks = monotonicTicks + _options.PerConditionCooldown.Ticks;
                return;
            }

            if (allowSubmission)
            {
                candidates.Add(QuotaNotificationMessageFactory.CreateRecovery(
                    key,
                    account,
                    window,
                    remaining,
                    observedAt));
            }
        }
    }

    private void ExpireMissingWindows(Guid accountId, HashSet<string> presentWindowKeys)
    {
        foreach (var key in _conditions.Keys.ToArray())
        {
            if (key.AccountId == accountId &&
                key.WindowKey is { } windowKey &&
                !presentWindowKeys.Contains(windowKey))
            {
                _conditions.Remove(key);
            }
        }
    }

    private QuotaConditionState? GetOrCreateQuota(NotificationConditionKey key)
    {
        if (_conditions.TryGetValue(key, out var state))
        {
            return state;
        }

        if (_conditions.Count >= _options.MaximumQuotaConditions)
        {
            return null;
        }

        state = new QuotaConditionState();
        _conditions[key] = state;
        return state;
    }

    private void RemoveAccount(Guid accountId)
    {
        foreach (var key in _conditions.Keys.ToArray())
        {
            if (key.AccountId == accountId)
            {
                _conditions.Remove(key);
            }
        }

        _accountIdentities.Remove(accountId);
        _lastObservationAt.Remove(accountId);
    }

    private static bool IsNewer(QuotaConditionState state, DateTimeOffset observedAt) =>
        state.LastObservedAt is not { } last || observedAt >= last;

    private sealed class QuotaConditionState
    {
        internal bool IsFired { get; set; }

        internal bool RecoveryContinuitySuspended { get; set; }

        internal long NextAllowedAlertTicks { get; set; }

        internal DateTimeOffset? LastObservedAt { get; set; }
    }
}
