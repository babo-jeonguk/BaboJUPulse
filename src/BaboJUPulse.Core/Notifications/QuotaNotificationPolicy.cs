using System.Globalization;
using BaboJUPulse.Core.Presentation;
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
    private readonly Dictionary<Guid, object?> _accountIdentities = [];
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
                if (!ReferenceEquals(knownIdentity, state.RuntimeIdentity))
                {
                    RemoveAccount(accountId);
                    _accountIdentities[accountId] = state.RuntimeIdentity;
                }
            }
            else
            {
                _accountIdentities[accountId] = state.RuntimeIdentity;
            }

            if (!IsEligibleQuotaState(state) || state.Observation is not { } observation)
            {
                continue;
            }

            EvaluateObservation(source.Account, observation, snapshot.Now, allowSubmission, candidates);
        }

        foreach (var accountId in _accountIdentities.Keys.ToArray())
        {
            if (!activeAccounts.Contains(accountId))
            {
                RemoveAccount(accountId);
            }
        }
    }

    internal bool Validate(NotificationCandidate candidate)
    {
        if (!_conditions.TryGetValue(candidate.Key, out var state))
        {
            return false;
        }

        return candidate.Kind == NotificationCandidateKind.QuotaRecovery
            ? state.IsFired
            : !state.IsFired;
    }

    internal void Accept(NotificationCandidate candidate, DateTimeOffset acceptedAt)
    {
        if (!_conditions.TryGetValue(candidate.Key, out var state))
        {
            return;
        }

        var rearmed = candidate.Kind == NotificationCandidateKind.QuotaRecovery;
        state.IsFired = !rearmed;
        state.NextAllowedAlertAt = acceptedAt + _options.PerConditionCooldown;
    }

    private void EvaluateObservation(
        QuotaAccount account,
        QuotaObservation observation,
        DateTimeOffset now,
        bool allowSubmission,
        List<NotificationCandidate> candidates)
    {
        if (observation.ObservedAt > now)
        {
            return;
        }

        foreach (var window in observation.Windows)
        {
            if (window.ValueKind != QuotaWindowValueKind.Percent ||
                (window.ResetsAt is { } resetsAt && resetsAt <= now))
            {
                continue;
            }

            var remaining = window.Direction == QuotaWindowDirection.Remaining
                ? window.Value
                : QuotaWindow.MaximumPercent - window.Value;
            if (remaining < 0m || remaining > QuotaWindow.MaximumPercent)
            {
                continue;
            }

            var key = NotificationConditionKey.ForQuota(
                account.AccountId.Value,
                account.ProviderId.Value,
                window.Key);

            if (remaining <= _preferences.QuotaLowRemainingPercent)
            {
                var quota = GetOrCreateQuota(key);
                if (quota is null ||
                    quota.IsFired ||
                    (quota.NextAllowedAlertAt is { } allowed && now < allowed))
                {
                    continue;
                }

                if (allowSubmission)
                {
                    candidates.Add(CreateLowCandidate(
                        key,
                        account,
                        window,
                        remaining,
                        observation.ObservedAt));
                }

                continue;
            }

            if (remaining >= _preferences.QuotaClearRemainingPercent &&
                _conditions.TryGetValue(key, out var fired) &&
                fired.IsFired &&
                allowSubmission)
            {
                candidates.Add(CreateRecoveryCandidate(
                    key,
                    account,
                    window,
                    remaining,
                    observation.ObservedAt));
            }
        }
    }

    private static NotificationCandidate CreateLowCandidate(
        NotificationConditionKey key,
        QuotaAccount account,
        QuotaWindow window,
        decimal remaining,
        DateTimeOffset observedAt)
    {
        var provider = ProviderDisplayName.Format(account.ProviderId);
        var windowLabel = WindowLabel(window);
        var exhausted = remaining <= 0m;
        return new NotificationCandidate(
            key,
            exhausted ? NotificationCandidateKind.QuotaExhausted : NotificationCandidateKind.QuotaLow,
            exhausted ? "Quota exhausted" : "Quota low",
            string.Create(
                CultureInfo.CurrentCulture,
                $"{provider}, {windowLabel}: {remaining:0.#}% remaining. This is an observation, not a guaranteed provider reset or banked reset."),
            exhausted ? NotificationSeverity.Warning : NotificationSeverity.Info,
            observedAt);
    }

    private static NotificationCandidate CreateRecoveryCandidate(
        NotificationConditionKey key,
        QuotaAccount account,
        QuotaWindow window,
        decimal remaining,
        DateTimeOffset observedAt)
    {
        var provider = ProviderDisplayName.Format(account.ProviderId);
        var windowLabel = WindowLabel(window);
        return new NotificationCandidate(
            key,
            NotificationCandidateKind.QuotaRecovery,
            "Observed quota recovery",
            string.Create(
                CultureInfo.CurrentCulture,
                $"{provider}, {windowLabel}: {remaining:0.#}% remaining in a fresh observation. This is an observed recovery, not a guaranteed provider reset or new banked reset."),
            NotificationSeverity.Info,
            observedAt);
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
    }

    private static bool IsEligibleQuotaState(QuotaAccountState state) =>
        !state.IsSuspended &&
        !state.IsStale &&
        state.Failure is null &&
        state.Status == QuotaRefreshStatus.Ready &&
        state.Observation is not null;

    private static string WindowLabel(QuotaWindow window) =>
        string.IsNullOrWhiteSpace(window.Label) ? "a quota window" : window.Label;

    private sealed class QuotaConditionState
    {
        internal bool IsFired { get; set; }

        internal DateTimeOffset? NextAllowedAlertAt { get; set; }
    }
}
