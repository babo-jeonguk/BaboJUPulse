using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

internal sealed class NotificationPolicy
{
    private static readonly TimeSpan MaximumClockJump = TimeSpan.FromMinutes(1);

    private readonly ResourceNotificationPolicy _resources;
    private readonly QuotaNotificationPolicy _quotas;
    private NotificationPreferences _preferences;
    private DateTimeOffset? _lastEvaluationAt;

    public NotificationPolicy(
        NotificationPreferences preferences,
        ProviderCatalog providers,
        NotificationPolicyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(providers);
        _preferences = preferences;
        var effectiveOptions = options ?? NotificationPolicyOptions.Default;
        _resources = new ResourceNotificationPolicy(preferences, effectiveOptions);
        _quotas = new QuotaNotificationPolicy(preferences, providers, effectiveOptions);
    }

    public int ConditionCount => _resources.ConditionCount + _quotas.ConditionCount;

    public void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
        _resources.ApplyPreferences(preferences);
        _quotas.ApplyPreferences(preferences);
        _lastEvaluationAt = null;
    }

    /// <summary>
    /// When <paramref name="allowSubmission"/> is false, the streaks still advance but no candidate is
    /// returned.
    /// </summary>
    public IReadOnlyList<NotificationCandidate> Evaluate(
        NotificationSnapshot snapshot,
        bool allowSubmission)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!_preferences.IsEnabled)
        {
            return [];
        }

        if (_lastEvaluationAt is { } last &&
            (snapshot.Now < last || snapshot.Now - last > MaximumClockJump))
        {
            // A backward change or a long jump, such as a sleep, is no evidence of a recovery.
            _resources.SuspendContinuity();
            _quotas.SuspendContinuity();
        }

        _lastEvaluationAt = snapshot.Now;
        var candidates = new List<NotificationCandidate>();
        if (_preferences.ResourceAlertsEnabled)
        {
            _resources.Evaluate(snapshot, allowSubmission, candidates);
        }
        else
        {
            _resources.Clear();
        }

        if (_preferences.QuotaAlertsEnabled)
        {
            _quotas.Evaluate(snapshot, allowSubmission, candidates);
        }
        else
        {
            _quotas.Clear();
        }

        return candidates;
    }

    public bool Validate(NotificationCandidate candidate, NotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(snapshot);

        return candidate.Key.Kind switch
        {
            NotificationConditionKind.Resource => _resources.Validate(candidate, snapshot),
            NotificationConditionKind.Quota => _quotas.Validate(candidate, snapshot),
            _ => false,
        };
    }

    /// <summary>Call this also after a failed delivery, because the cooldown counts attempts.</summary>
    public void Accept(
        NotificationCandidate candidate,
        DateTimeOffset acceptedAt,
        long acceptedMonotonicTicks)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (candidate.Key.Kind == NotificationConditionKind.Resource)
        {
            _resources.Accept(candidate, acceptedAt, acceptedMonotonicTicks);
        }
        else if (candidate.Key.Kind == NotificationConditionKind.Quota)
        {
            _quotas.Accept(candidate, acceptedAt, acceptedMonotonicTicks);
        }
    }
}
