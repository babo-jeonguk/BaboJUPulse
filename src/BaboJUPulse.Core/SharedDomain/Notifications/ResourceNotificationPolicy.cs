using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// Owns the bounded resource-alert condition state and its sustained-sample, hysteresis,
/// rearm, and cooldown rules. It is separate from quota state so each policy keeps one
/// concern and a small dependency surface. A changed GPU display label is a conservative
/// invalidation because the old condition no longer has known mapping context; equal
/// labels do not prove that two samples came from the same hardware adapter.
/// </summary>
internal sealed class ResourceNotificationPolicy
{
    private static readonly NotificationConditionKey CpuKey =
        NotificationConditionKey.ForResource(NotificationMetric.CpuUtilization);

    private static readonly NotificationConditionKey RamKey =
        NotificationConditionKey.ForResource(NotificationMetric.RamUsage);

    private static readonly NotificationConditionKey GpuKey =
        NotificationConditionKey.ForResource(NotificationMetric.GpuUtilization);

    private static readonly NotificationConditionKey DedicatedGpuKey =
        NotificationConditionKey.ForResource(NotificationMetric.DedicatedGpuMemory);

    private readonly NotificationPolicyOptions _options;
    private readonly Dictionary<NotificationConditionKey, ResourceConditionState> _conditions = [];
    private string? _gpuAdapterLabel;
    private NotificationPreferences _preferences;

    internal ResourceNotificationPolicy(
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
        _conditions.Clear();
        _gpuAdapterLabel = null;
    }

    internal void Clear()
    {
        _conditions.Clear();
        _gpuAdapterLabel = null;
    }

    /// <summary>
    /// Breaks an incomplete sustained streak after a wall-clock discontinuity without
    /// discarding a fired condition or its monotonic cooldown. The next distinct fresh
    /// sample starts a new dwell baseline, and missing evidence never rearms a fired
    /// condition.
    /// </summary>
    internal void SuspendContinuity()
    {
        foreach (var state in _conditions.Values)
        {
            state.StreakStartedMonotonicTicks = null;
            state.LastSampleMonotonicTicks = null;
        }
    }

    internal void Evaluate(
        NotificationSnapshot snapshot,
        bool allowSubmission,
        List<NotificationCandidate> candidates)
    {
        var monotonicTicks = snapshot.MonotonicTicks;
        if (!string.Equals(snapshot.GpuAdapterLabel, _gpuAdapterLabel, StringComparison.Ordinal))
        {
            _conditions.Remove(GpuKey);
            _conditions.Remove(DedicatedGpuKey);
            _gpuAdapterLabel = snapshot.GpuAdapterLabel;
        }

        EvaluateResource(
            NotificationMetric.CpuUtilization,
            CpuKey,
            snapshot.Cpu,
            _options.CpuFreshness,
            snapshot.Now,
            monotonicTicks,
            allowSubmission,
            candidates);
        EvaluateResource(
            NotificationMetric.RamUsage,
            RamKey,
            snapshot.Ram,
            _options.RamFreshness,
            snapshot.Now,
            monotonicTicks,
            allowSubmission,
            candidates);
        EvaluateResource(
            NotificationMetric.GpuUtilization,
            GpuKey,
            snapshot.GpuUtilization,
            _options.GpuFreshness,
            snapshot.Now,
            monotonicTicks,
            allowSubmission,
            candidates);
        EvaluateResource(
            NotificationMetric.DedicatedGpuMemory,
            DedicatedGpuKey,
            snapshot.DedicatedGpuMemory,
            _options.GpuFreshness,
            snapshot.Now,
            monotonicTicks,
            allowSubmission,
            candidates);
    }

    internal bool Validate(NotificationCandidate candidate, NotificationSnapshot snapshot)
    {
        if (candidate.Key.Metric is not { } metric ||
            !_conditions.TryGetValue(candidate.Key, out var state) ||
            state.IsFired ||
            state.LastObservedAt != candidate.EvaluatedAt ||
            !TryGetObservation(snapshot, metric, out var observation) ||
            observation is not { Percent: { } value } ||
            value < _preferences.ResourceHighPercent ||
            observation.ObservedAt != candidate.EvaluatedAt ||
            observation.ContinuityInterrupted)
        {
            return false;
        }

        return IsFresh(observation.ObservedAt, snapshot.Now, FreshnessFor(metric));
    }

    internal void Accept(
        NotificationCandidate candidate,
        DateTimeOffset acceptedAt,
        long acceptedMonotonicTicks)
    {
        _ = acceptedAt;
        if (_conditions.TryGetValue(candidate.Key, out var state))
        {
            state.IsFired = true;
            state.NextAllowedAlertTicks =
                acceptedMonotonicTicks + _options.PerConditionCooldown.Ticks;
        }
    }

    private void EvaluateResource(
        NotificationMetric metric,
        NotificationConditionKey key,
        NotificationResourceObservation? observation,
        TimeSpan freshness,
        DateTimeOffset now,
        long monotonicTicks,
        bool allowSubmission,
        List<NotificationCandidate> candidates)
    {
        if (observation is not { Percent: { } value } ||
            !double.IsFinite(value) ||
            !IsFresh(observation.ObservedAt, now, freshness))
        {
            if (_conditions.TryGetValue(key, out var invalid))
            {
                invalid.StreakStartedMonotonicTicks = null;
                invalid.LastSampleMonotonicTicks = null;
                invalid.LastObservedAt = null;
            }

            return;
        }

        if (!_conditions.TryGetValue(key, out var state))
        {
            state = new ResourceConditionState();
            _conditions[key] = state;
        }

        if (observation.ContinuityInterrupted)
        {
            // A publication arrived between evaluations that cannot support a
            // sustained streak: an unavailable or non-finite sample, a value below the
            // high threshold, or an out-of-order observation. Break incomplete dwell
            // before considering the coalesced latest reading. Fired state and its
            // monotonic cooldown remain untouched; a visible low sample below still
            // provides the only positive recovery evidence.
            state.StreakStartedMonotonicTicks = null;
            state.LastSampleMonotonicTicks = null;
        }

        if (state.LastObservedAt is { } last)
        {
            if (observation.ObservedAt < last)
            {
                // A delayed or out-of-order content time is not continuity evidence. It
                // breaks an incomplete dwell and never rearms the fired condition.
                state.StreakStartedMonotonicTicks = null;
                state.LastSampleMonotonicTicks = null;
                return;
            }

            if (observation.ObservedAt == last)
            {
                // Equal content time identifies the same observation even if a repeated
                // publication carries a different value. It does not advance sustained
                // elapsed time and it does not break the existing continuity.
                return;
            }
        }

        var isContinuous = state.LastSampleMonotonicTicks is { } previous &&
            monotonicTicks >= previous &&
            monotonicTicks - previous <= _options.MaximumSampleGap.Ticks;

        state.LastObservedAt = observation.ObservedAt;
        state.LastSampleMonotonicTicks = monotonicTicks;

        if (value >= _preferences.ResourceHighPercent)
        {
            if (state.IsFired)
            {
                return;
            }

            if (!isContinuous || state.StreakStartedMonotonicTicks is null)
            {
                state.StreakStartedMonotonicTicks = monotonicTicks;
            }

            if (allowSubmission &&
                monotonicTicks - state.StreakStartedMonotonicTicks >= _options.SustainedDwell.Ticks &&
                monotonicTicks >= state.NextAllowedAlertTicks)
            {
                candidates.Add(CreateCandidate(metric, value, observation.ObservedAt));
            }

            return;
        }

        state.StreakStartedMonotonicTicks = null;
        if (value <= _preferences.ResourceClearPercent && state.IsFired)
        {
            state.IsFired = false;
            state.NextAllowedAlertTicks = monotonicTicks + _options.PerConditionCooldown.Ticks;
        }
    }

    private NotificationCandidate CreateCandidate(
        NotificationMetric metric,
        double value,
        DateTimeOffset observedAt)
    {
        var label = ResourceLabel(metric);
        return new NotificationCandidate(
            NotificationConditionKey.ForResource(metric),
            NotificationCandidateKind.ResourceHigh,
            $"{label} is high",
            string.Create(
                CultureInfo.CurrentCulture,
                $"{label} has stayed at or above {_preferences.ResourceHighPercent}% for at least {FormatDuration(_options.SustainedDwell)} (currently {value:0.0}%)."),
            NotificationSeverity.Warning,
            observedAt);
    }

    private static bool IsFresh(DateTimeOffset observedAt, DateTimeOffset now, TimeSpan freshness) =>
        observedAt <= now && now - observedAt < freshness;

    private TimeSpan FreshnessFor(NotificationMetric metric) => metric switch
    {
        NotificationMetric.CpuUtilization => _options.CpuFreshness,
        NotificationMetric.RamUsage => _options.RamFreshness,
        NotificationMetric.GpuUtilization or NotificationMetric.DedicatedGpuMemory =>
            _options.GpuFreshness,
        _ => _options.CpuFreshness,
    };

    private static bool TryGetObservation(
        NotificationSnapshot snapshot,
        NotificationMetric metric,
        out NotificationResourceObservation? observation)
    {
        observation = metric switch
        {
            NotificationMetric.CpuUtilization => snapshot.Cpu,
            NotificationMetric.RamUsage => snapshot.Ram,
            NotificationMetric.GpuUtilization => snapshot.GpuUtilization,
            NotificationMetric.DedicatedGpuMemory => snapshot.DedicatedGpuMemory,
            _ => null,
        };

        return observation is not null;
    }

    private static string ResourceLabel(NotificationMetric metric) => metric switch
    {
        NotificationMetric.CpuUtilization => "CPU utilization",
        NotificationMetric.RamUsage => "RAM usage",
        NotificationMetric.GpuUtilization => "GPU utilization",
        NotificationMetric.DedicatedGpuMemory => "Dedicated GPU memory",
        _ => "A resource",
    };

    private static string FormatDuration(TimeSpan duration) =>
        duration.TotalMinutes >= 1 && duration.Seconds == 0
            ? string.Create(CultureInfo.CurrentCulture, $"{duration.TotalMinutes:0} minutes")
            : string.Create(CultureInfo.CurrentCulture, $"{duration.TotalSeconds:0} seconds");

    private sealed class ResourceConditionState
    {
        internal long? StreakStartedMonotonicTicks { get; set; }

        internal long? LastSampleMonotonicTicks { get; set; }

        internal DateTimeOffset? LastObservedAt { get; set; }

        internal bool IsFired { get; set; }

        internal long NextAllowedAlertTicks { get; set; }
    }
}
