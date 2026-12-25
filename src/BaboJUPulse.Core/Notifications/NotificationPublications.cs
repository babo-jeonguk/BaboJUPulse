using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Bounded latest-publication state for alert delivery. It keeps one current reading per resource, one continuity marker per resource, and one reconciled
/// quota source per Account. A resource publication at or above the current high
/// threshold continues the candidate streak; an unavailable, non-finite, below-threshold,
/// or out-of-order publication marks that a hidden interruption happened before the next
/// evaluation snapshot. The marker breaks an incomplete dwell but never rearms a fired
/// condition by itself. The type keeps no history and starts no collector or provider
/// request. <see cref="NotificationDelivery"/> serializes access; this type is not
/// independently thread-safe.
/// </summary>
internal sealed class NotificationPublications
{
    private readonly QuotaNotificationSourceSet _quotas = new();
    private readonly ResourcePublication _cpu = new();
    private readonly ResourcePublication _ram = new();
    private readonly ResourcePublication _gpuUtilization = new();
    private readonly ResourcePublication _dedicatedGpuMemory = new();
    private NotificationPreferences _preferences;
    private string? _gpuAdapterLabel;

    internal NotificationPublications(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
    }

    internal void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _preferences = preferences;
        _cpu.ResetContinuity();
        _ram.ResetContinuity();
        _gpuUtilization.ResetContinuity();
        _dedicatedGpuMemory.ResetContinuity();
    }

    internal void PublishCpu(CpuUtilizationReading reading) =>
        _cpu.Publish(
            reading is { Availability: CpuUtilizationAvailability.Available, Current: { } sample }
                ? new NotificationResourceObservation(sample.Percent, sample.ObservedAt)
                : null,
            _preferences.ResourceHighPercent);

    internal void PublishRam(RamUsageReading reading) =>
        _ram.Publish(
            reading is { Availability: RamUsageAvailability.Available, Current: { } sample }
                ? new NotificationResourceObservation(sample.UsedPercent, sample.ObservedAt)
                : null,
            _preferences.ResourceHighPercent);

    internal void PublishGpu(GpuMetricsReading reading)
    {
        _gpuAdapterLabel = string.IsNullOrWhiteSpace(reading.AdapterLabel) ? null : reading.AdapterLabel.Trim();
        _gpuUtilization.Publish(
            reading.Utilization is { Availability: GpuMetricAvailability.Available, Current: { } utilization }
                ? new NotificationResourceObservation(utilization.Percent, utilization.ObservedAt)
                : null,
            _preferences.ResourceHighPercent);
        _dedicatedGpuMemory.Publish(
            reading.Dedicated is { Availability: GpuMetricAvailability.Available, Current: { } dedicated }
                ? new NotificationResourceObservation(dedicated.UsedPercent, dedicated.ObservedAt)
                : null,
            _preferences.ResourceHighPercent);
    }

    internal void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled) =>
        _quotas.Publish(accountId, state, isEnabled);

    internal void Clear()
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
    internal NotificationSnapshot CreateEvaluationSnapshot(DateTimeOffset now, long monotonicTicks) =>
        CreateSnapshot(now, monotonicTicks, consumeContinuity: true);

    /// <summary>
    /// Builds a detached view of the current publications for delivery-time revalidation
    /// without consuming an interruption that the policy has not evaluated yet.
    /// </summary>
    internal NotificationSnapshot CreateCurrentSnapshot(DateTimeOffset now, long monotonicTicks) =>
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

    private sealed class ResourcePublication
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
