using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Keeps the latest typed readings and quota publications for notification evaluation. It
/// is the only tray type that translates metrics and quota state into the bounded
/// notification snapshot, so the UI updater stays a delivery path and the sink stays a
/// host seam. It never starts a collector or provider request. Publication, evaluation,
/// settings application, and the admission-time current-snapshot read are serialized by
/// the same gate, so a publication cannot invalidate a candidate between evaluation and
/// submission.
/// </summary>
internal sealed class TrayNotificationFeed : IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly long _monotonicOrigin;
    private readonly NotificationFeed _feed;
    private readonly TrayNotificationRuntime _runtime;
    private readonly object _gate = new();
    private bool _stopped;

    internal TrayNotificationFeed(
        TrayIconHost trayIcon,
        TimeProvider timeProvider,
        NotificationPreferences initialPreferences)
    {
        ArgumentNullException.ThrowIfNull(trayIcon);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(initialPreferences);

        _timeProvider = timeProvider;
        _monotonicOrigin = timeProvider.GetTimestamp();
        _feed = new NotificationFeed(initialPreferences);
        _runtime = new TrayNotificationRuntime(
            trayIcon,
            initialPreferences,
            currentSnapshotProvider: CreateCurrentSnapshot);
    }

    internal static TrayNotificationFeed Create(TrayIconHost trayIcon, TimeProvider timeProvider) =>
        new(trayIcon, timeProvider, NotificationPreferences.Default);

    public void PublishCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _feed.PublishCpu(ObserveCpu(reading));
            }
        }
    }

    public void PublishRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _feed.PublishRam(ObserveRam(reading));
            }
        }
    }

    public void PublishGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _feed.PublishGpu(
                    ObserveGpuUtilization(reading),
                    ObserveDedicatedGpuMemory(reading),
                    reading.AdapterLabel);
            }
        }
    }

    public void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        lock (_gate)
        {
            if (!_stopped)
            {
                _feed.PublishQuota(accountId, state, isEnabled);
            }
        }
    }

    internal void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _feed.ApplyPreferences(preferences);
            _runtime.ApplyPreferences(preferences);
        }
    }

    /// <summary>
    /// Builds one snapshot from the latest publications and submits it. This runs on the
    /// tray dispatcher only. The publication gate remains held through policy evaluation
    /// and sink submission, so a concurrent publication cannot invalidate the candidate
    /// before admission. The sink is not a provider or storage boundary.
    /// </summary>
    internal void Evaluate()
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            var snapshot = _feed.CreateEvaluationSnapshot(
                _timeProvider.GetUtcNow(),
                CurrentMonotonicTicks());
            _runtime.Observe(snapshot);
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            _feed.Clear();
        }

        _runtime.Stop();
    }

    public void Dispose() => Stop();

    private NotificationSnapshot CreateCurrentSnapshot()
    {
        lock (_gate)
        {
            return _feed.CreateCurrentSnapshot(
                _timeProvider.GetUtcNow(),
                CurrentMonotonicTicks());
        }
    }

    private long CurrentMonotonicTicks() =>
        _timeProvider.GetElapsedTime(_monotonicOrigin).Ticks;

    private static NotificationResourceObservation? ObserveCpu(CpuUtilizationReading reading) =>
        reading is { Availability: CpuUtilizationAvailability.Available, Current: { } sample }
            ? new NotificationResourceObservation(sample.Percent, sample.ObservedAt)
            : null;

    private static NotificationResourceObservation? ObserveRam(RamUsageReading reading) =>
        reading is { Availability: RamUsageAvailability.Available, Current: { } sample }
            ? new NotificationResourceObservation(sample.UsedPercent, sample.ObservedAt)
            : null;

    private static NotificationResourceObservation? ObserveGpuUtilization(GpuMetricsReading reading) =>
        reading is
        {
            Utilization.Availability: GpuMetricAvailability.Available,
            Utilization.Current: { } sample,
        }
            ? new NotificationResourceObservation(sample.Percent, sample.ObservedAt)
            : null;

    private static NotificationResourceObservation? ObserveDedicatedGpuMemory(GpuMetricsReading reading) =>
        reading is
        {
            Dedicated.Availability: GpuMetricAvailability.Available,
            Dedicated.Current: { } sample,
        }
            ? new NotificationResourceObservation(sample.UsedPercent, sample.ObservedAt)
            : null;
}
