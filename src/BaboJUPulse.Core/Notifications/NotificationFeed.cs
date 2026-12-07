using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Bounded latest-publication state used by the tray notification feed. It keeps one
/// current reading per resource, one continuity marker per resource, and one reconciled
/// quota source per Account. A resource publication at or above the current high
/// threshold continues the candidate streak; an unavailable, non-finite, below-threshold,
/// or out-of-order publication marks that a hidden interruption happened before the next
/// evaluation snapshot. The marker breaks an incomplete dwell but never rearms a fired
/// condition by itself. The type keeps no history and starts no collector or provider
/// request. The owning feed serializes access; this type is not independently thread-safe.
/// </summary>
public sealed class NotificationFeed
{
    private readonly QuotaNotificationSourceSet _quotas = new();
    private readonly ResourceFeedState _cpu = new();
    private readonly ResourceFeedState _ram = new();
    private readonly ResourceFeedState _gpuUtilization = new();
    private readonly ResourceFeedState _dedicatedGpuMemory = new();
    private NotificationPreferences _preferences;
    private string? _gpuAdapterLabel;

    public NotificationFeed(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
    }

    public int QuotaSourceCount => _quotas.Count;

    public void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
        _cpu.ResetContinuity();
        _ram.ResetContinuity();
        _gpuUtilization.ResetContinuity();
        _dedicatedGpuMemory.ResetContinuity();
    }

    public void PublishCpu(NotificationResourceObservation? observation) =>
        _cpu.Publish(observation, _preferences.ResourceHighPercent);

    public void PublishRam(NotificationResourceObservation? observation) =>
        _ram.Publish(observation, _preferences.ResourceHighPercent);

    public void PublishGpu(
        NotificationResourceObservation? utilization,
        NotificationResourceObservation? dedicatedGpuMemory,
        string? adapterLabel)
    {
        _gpuAdapterLabel = string.IsNullOrWhiteSpace(adapterLabel) ? null : adapterLabel.Trim();
        _gpuUtilization.Publish(utilization, _preferences.ResourceHighPercent);
        _dedicatedGpuMemory.Publish(dedicatedGpuMemory, _preferences.ResourceHighPercent);
    }

    public void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled) =>
        _quotas.Publish(accountId, state, isEnabled);

    public void Clear()
    {
        _quotas.Clear();
        _cpu.Clear();
        _ram.Clear();
        _gpuUtilization.Clear();
        _dedicatedGpuMemory.Clear();
        _gpuAdapterLabel = null;
    }

    /// <summary>
    /// Builds the snapshot for one policy evaluation and consumes any continuity
    /// interruptions observed since the previous evaluation.
    /// </summary>
    public NotificationSnapshot CreateEvaluationSnapshot(DateTimeOffset now, long monotonicTicks) =>
        CreateSnapshot(now, monotonicTicks, consumeContinuity: true);

    /// <summary>
    /// Builds a detached view of the current publications for delivery-time revalidation
    /// without consuming an interruption that the policy has not evaluated yet.
    /// </summary>
    public NotificationSnapshot CreateCurrentSnapshot(DateTimeOffset now, long monotonicTicks) =>
        CreateSnapshot(now, monotonicTicks, consumeContinuity: false);

    private NotificationSnapshot CreateSnapshot(
        DateTimeOffset now,
        long monotonicTicks,
        bool consumeContinuity) =>
        new(
            now,
            _cpu.CreateObservation(consumeContinuity),
            _ram.CreateObservation(consumeContinuity),
            _gpuUtilization.CreateObservation(consumeContinuity),
            _dedicatedGpuMemory.CreateObservation(consumeContinuity),
            _gpuAdapterLabel,
            _quotas.ActiveSources,
            monotonicTicks);

    private sealed class ResourceFeedState
    {
        private NotificationResourceObservation? _latest;
        private long _breakVersion;
        private long _consumedBreakVersion;

        internal void Publish(NotificationResourceObservation? observation, int highPercent)
        {
            if (observation is not { Percent: { } value } ||
                !double.IsFinite(value) ||
                value < highPercent ||
                (_latest is { } previous && observation.ObservedAt < previous.ObservedAt))
            {
                _breakVersion++;
            }

            _latest = observation;
        }

        internal NotificationResourceObservation? CreateObservation(bool consumeContinuity)
        {
            var observation = _latest;
            if (observation is not null && _breakVersion > _consumedBreakVersion)
            {
                observation = observation with { ContinuityInterrupted = true };
            }

            if (consumeContinuity)
            {
                _consumedBreakVersion = _breakVersion;
            }

            return observation;
        }

        internal void ResetContinuity()
        {
            _breakVersion = 0;
            _consumedBreakVersion = 0;
        }

        internal void Clear()
        {
            _latest = null;
            ResetContinuity();
        }
    }
}
