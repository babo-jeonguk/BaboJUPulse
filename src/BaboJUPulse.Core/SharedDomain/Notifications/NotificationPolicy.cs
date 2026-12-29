using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// A deterministic, in-memory notification policy. It turns fresh typed current readings
/// and valid quota observations into candidates, keeps only bounded per-condition state,
/// and never starts a collector, calls a provider, or persists an event history.
///
/// Resource rules: a resource must be at or above the high threshold on successive fresh
/// samples with distinct observation times and bounded monotonic gaps for the sustained
/// monotonic dwell before one alert. It is rearmed only after a fresh sample at or below
/// the clear threshold; a missing, stale, failed, unsupported, out-of-order, or repeated
/// sample breaks or does not advance the streak but does not rearm a fired condition. One
/// breach alerts at most once until positive recovery. GPU adapter label changes discard
/// old GPU condition state instead of attaching it to a replacement adapter.
///
/// Quota rules: only a valid percentage window from an enabled, unsuspended, current Ready
/// observation with no failure or mismatch is considered. Consumed values are complemented
/// to remaining. A window at or below the low threshold alerts once; it is rearmed only by
/// a fresh comparable observation at or above the clear threshold, which produces an
/// observed recovery event. A window absent from a newer eligible observation expires its
/// condition state, so a reappearance is a fresh baseline. A wall-clock discontinuity keeps
/// the fired condition; a fresh high observation can silently rearm it, but an unobserved
/// transition never produces a recovery alert. Amount-only, expired-reset, stale, disabled,
/// unchanged passive content, missing evidence, and elapsed reset time do not trigger,
/// rearm loudly, or imply a reset.
///
/// This type coordinates the two condition policies. Delivery rate limiting and candidate
/// selection belong to <see cref="NotificationDelivery"/>.
/// </summary>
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

    /// <summary>
    /// Applies a committed settings change and clears all condition state. Clearing is a
    /// baseline: a currently breached condition must build a new sustained streak, and no
    /// historical or queued alert is replayed.
    /// </summary>
    public void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
        _resources.ApplyPreferences(preferences);
        _quotas.ApplyPreferences(preferences);
        _lastEvaluationAt = null;
    }

    /// <summary>
    /// Evaluates the latest snapshot. The streak and observation state always advances, but
    /// candidates are returned only when <paramref name="allowSubmission"/> is true, so the
    /// caller can apply a global submission interval without losing sustained-sample
    /// accounting.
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
            // A backward change or a long jump (sleep/resume, a stalled dispatcher) is not
            // positive recovery evidence. Preserve fired/rearm state and monotonic cooldown,
            // break an incomplete resource dwell, and never report a quota recovery for a
            // transition that was not observed. Only a settings change, a real identity or
            // window lifecycle change, or a process restart starts a new baseline.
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

    /// <summary>
    /// Revalidates a candidate against the state that produced it. Delivery calls
    /// this immediately before submission so a candidate is not delivered after its
    /// condition changed or was already accepted.
    /// </summary>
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

    /// <summary>
    /// Marks one submitted candidate with the monotonic timestamp used for cooldown. The
    /// caller invokes this whether or not the operating system reports delivery, because
    /// the attempt is rate-limited, not only success.
    /// </summary>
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
