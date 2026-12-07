using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Keeps the latest typed readings and quota publications for notification evaluation. It
/// is the only tray type that translates metrics and quota state into the bounded
/// notification snapshot, so the UI updater stays a delivery path and the sink stays a
/// host seam. It never starts a collector or provider request.
/// </summary>
internal sealed class TrayNotificationFeed : INotificationObserver, IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly TrayNotificationRuntime _runtime;
    private readonly Dictionary<QuotaAccountId, NotificationQuotaSource> _quotaSources = [];
    private readonly object _gate = new();
    private CpuUtilizationReading? _cpuReading;
    private RamUsageReading? _ramReading;
    private GpuMetricsReading? _gpuReading;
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
        _runtime = new TrayNotificationRuntime(trayIcon, initialPreferences);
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
                _cpuReading = reading;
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
                _ramReading = reading;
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
                _gpuReading = reading;
            }
        }
    }

    public void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            if (state is null)
            {
                _quotaSources.Remove(accountId);
            }
            else
            {
                _quotaSources[accountId] = new NotificationQuotaSource(state.Account, isEnabled, state);
            }
        }
    }

    /// <summary>
    /// Pulls a current state after a popup-open refresh. It does not itself trigger a
    /// provider read.
    /// </summary>
    internal void SyncQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        PublishQuota(accountId, state, isEnabled);
    }

    internal void ApplyPreferences(NotificationPreferences preferences) =>
        _runtime.ApplyPreferences(preferences);

    public void Observe(NotificationSnapshot snapshot) => _runtime.Observe(snapshot);

    /// <summary>
    /// Builds one snapshot from the latest publications and submits it. This runs on the
    /// tray dispatcher only, so it cannot race a sampling thread into a sink call.
    /// </summary>
    internal void Evaluate()
    {
        NotificationSnapshot snapshot;
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            snapshot = new NotificationSnapshot(
                _timeProvider.GetUtcNow(),
                ObserveCpu(_cpuReading),
                ObserveRam(_ramReading),
                ObserveGpuUtilization(_gpuReading),
                ObserveDedicatedGpuMemory(_gpuReading),
                _gpuReading?.AdapterLabel,
                [.. _quotaSources.Values]);
        }

        _runtime.Observe(snapshot);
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
            _quotaSources.Clear();
            _runtime.Stop();
        }
    }

    public void Dispose() => Stop();

    private static NotificationResourceObservation? ObserveCpu(CpuUtilizationReading? reading) =>
        reading is { Availability: CpuUtilizationAvailability.Available, Current: { } sample }
            ? new NotificationResourceObservation(sample.Percent, sample.ObservedAt)
            : null;

    private static NotificationResourceObservation? ObserveRam(RamUsageReading? reading) =>
        reading is { Availability: RamUsageAvailability.Available, Current: { } sample }
            ? new NotificationResourceObservation(sample.UsedPercent, sample.ObservedAt)
            : null;

    private static NotificationResourceObservation? ObserveGpuUtilization(GpuMetricsReading? reading) =>
        reading is
        {
            Utilization.Availability: GpuMetricAvailability.Available,
            Utilization.Current: { } sample,
        }
            ? new NotificationResourceObservation(sample.Percent, sample.ObservedAt)
            : null;

    private static NotificationResourceObservation? ObserveDedicatedGpuMemory(GpuMetricsReading? reading) =>
        reading is
        {
            Dedicated.Availability: GpuMetricAvailability.Available,
            Dedicated.Current: { } sample,
        }
            ? new NotificationResourceObservation(sample.UsedPercent, sample.ObservedAt)
            : null;
}
