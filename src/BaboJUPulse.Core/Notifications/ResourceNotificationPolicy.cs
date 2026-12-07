using System.Globalization;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Owns the bounded resource-alert condition state and its sustained-sample, hysteresis,
/// rearm, and cooldown rules. It is separate from quota state so each policy keeps one
/// concern and a small dependency surface.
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
            value < _preferences.ResourceHighPercent)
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
                invalid.StreakStartedAt = null;
                invalid.LastObservedAt = null;
            }

            return;
        }

        if (!_conditions.TryGetValue(key, out var state))
        {
            state = new ResourceConditionState();
            _conditions[key] = state;
        }

        if (state.LastObservedAt is { } last && observation.ObservedAt <= last)
        {
            return;
        }

        if (value >= _preferences.ResourceHighPercent)
        {
            if (state.IsFired)
            {
                state.LastObservedAt = observation.ObservedAt;
                return;
            }

            if (state.StreakStartedAt is null ||
                state.LastObservedAt is not { } previous ||
                observation.ObservedAt - previous > _options.MaximumSampleGap)
            {
                state.StreakStartedAt = observation.ObservedAt;
            }

            state.LastObservedAt = observation.ObservedAt;
            if (allowSubmission &&
                observation.ObservedAt - state.StreakStartedAt >= _options.SustainedDwell &&
                monotonicTicks >= state.NextAllowedAlertTicks)
            {
                candidates.Add(CreateCandidate(metric, value, observation.ObservedAt));
            }

            return;
        }

        state.StreakStartedAt = null;
        state.LastObservedAt = observation.ObservedAt;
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
        internal DateTimeOffset? StreakStartedAt { get; set; }

        internal DateTimeOffset? LastObservedAt { get; set; }

        internal bool IsFired { get; set; }

        internal long NextAllowedAlertTicks { get; set; }
    }
}
