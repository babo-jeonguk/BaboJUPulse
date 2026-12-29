using System.Collections.ObjectModel;
using System.Globalization;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

/// <summary>
/// The one projection of the latest metric readings: the fixed rows and the **Tray Icon**
/// tooltip text. It keeps the last delivered reading per collector and decides
/// availability, freshness, and retained values once, so the rows and the tooltip cannot
/// disagree. An update projects only its own metric; <see cref="RefreshFreshness"/> ages
/// every metric that has a reading. Use it from one thread.
/// </summary>
public sealed class MetricPresentationViewModel
{
    private const double Gibibyte = 1024.0 * 1024 * 1024;
    private const string NotAvailable = "n/a";

    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _freshnessExpiry;
    private readonly TimeSpan _gpuFreshnessExpiry;
    private readonly Dictionary<DisplayMetricId, MetricRowViewModel> _rows;
    private CpuUtilizationReading? _cpuReading;
    private RamUsageReading? _ramReading;
    private GpuMetricsReading? _gpuReading;
    private string _cpuHeadline = NotAvailable;
    private string _ramHeadline = NotAvailable;
    private string _gpuHeadline = NotAvailable;

    internal MetricPresentationViewModel(
        TimeProvider timeProvider,
        TimeSpan freshnessExpiry,
        TimeSpan? gpuFreshnessExpiry)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(freshnessExpiry, TimeSpan.Zero);
        _gpuFreshnessExpiry = gpuFreshnessExpiry ?? freshnessExpiry;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_gpuFreshnessExpiry, TimeSpan.Zero);

        _timeProvider = timeProvider;
        _freshnessExpiry = freshnessExpiry;
        _rows = DisplayMetricIds.DefaultOrder.ToDictionary(
            metric => metric,
            metric => new MetricRowViewModel(metric));
        for (var index = 0; index < DisplayMetricIds.DefaultOrder.Count; index++)
        {
            var row = _rows[DisplayMetricIds.DefaultOrder[index]];
            row.SetShowTopSeparator(index > 0);
            VisibleMetrics.Add(row);
        }
    }

    public ObservableCollection<MetricRowViewModel> VisibleMetrics { get; } = [];

    public bool HasVisibleMetrics => VisibleMetrics.Count > 0;

    public string EmptyMetricsMessage =>
        VisibleMetrics.Count > 0 ? string.Empty : "No metrics are available.";

    internal void UpdateCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _cpuReading = reading;
        var state = DescribeCpu(reading);
        _cpuHeadline = Headline(state);
        _rows[DisplayMetricId.CpuUtilization].Update(state);
    }

    internal void UpdateRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _ramReading = reading;
        var state = DescribeRam(reading);
        _ramHeadline = Headline(state);
        _rows[DisplayMetricId.RamUsage].Update(state);
    }

    internal void UpdateGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _gpuReading = reading;
        var (utilization, dedicated, headline) = GpuMetricsPresenter.Describe(
            reading,
            _timeProvider.GetUtcNow(),
            _gpuFreshnessExpiry);
        _gpuHeadline = headline;
        _rows[DisplayMetricId.GpuUtilization].Update(utilization);
        _rows[DisplayMetricId.GpuDedicatedMemory].Update(dedicated);
    }

    internal void RefreshFreshness()
    {
        if (_cpuReading is { } cpu)
        {
            UpdateCpu(cpu);
        }

        if (_ramReading is { } ram)
        {
            UpdateRam(ram);
        }

        if (_gpuReading is { } gpu)
        {
            UpdateGpu(gpu);
        }
    }

    internal string BuildTrayText() =>
        $"BaboJUPulse  CPU {_cpuHeadline}  RAM {_ramHeadline}  GPU {_gpuHeadline}";

    private static string Headline(MetricRowState state) => state.VisualState switch
    {
        MetricVisualState.Current => state.Value,
        MetricVisualState.Stale => "Stale",
        _ => NotAvailable,
    };

    private MetricRowState DescribeCpu(CpuUtilizationReading reading) => reading.Availability switch
    {
        CpuUtilizationAvailability.Available when reading.Current is { } current =>
            IsFresh(current.ObservedAt) ? DescribeCurrentCpu(current) : DescribeStaleCpu(current),
        CpuUtilizationAvailability.WarmingUp => DescribeCpuWithoutCurrent(
            reading,
            "Warming up",
            "Waiting for the first CPU baseline.",
            "CPU utilization warming up, waiting for the first baseline",
            MetricVisualState.WarmingUp),
        CpuUtilizationAvailability.UnsupportedAggregateCoverage => DescribeCpuWithoutCurrent(
            reading,
            "Unavailable",
            "System-wide CPU coverage is unavailable.",
            "CPU utilization unavailable, system-wide coverage unavailable",
            MetricVisualState.Unsupported),
        CpuUtilizationAvailability.Failed => DescribeCpuWithoutCurrent(
            reading,
            "Unavailable",
            "CPU read failed.",
            "CPU utilization unavailable, read failed",
            MetricVisualState.Unavailable),
        _ => DescribeCpuWithoutCurrent(
            reading,
            "Unavailable",
            "CPU state is unavailable.",
            "CPU utilization unavailable",
            MetricVisualState.Unavailable),
    };

    private static MetricRowState DescribeCurrentCpu(CpuUtilizationSample current) =>
        new(
            "CPU",
            FormatPercent(current.Percent),
            string.Empty,
            FormatObserved(current.ObservedAt),
            string.Empty,
            string.Create(
                CultureInfo.CurrentCulture,
                $"CPU utilization {current.Percent:0.0} percent, observed {FormatClock(current.ObservedAt)}"))
        {
            MeterPercent = MetricPercentage.Normalize(current.Percent),
            VisualState = MetricVisualState.Current,
            ObservedAt = current.ObservedAt,
        };

    private static MetricRowState DescribeStaleCpu(CpuUtilizationSample current) =>
        new(
            "CPU",
            "Stale",
            string.Empty,
            "No current CPU reading.",
            FormatRetainedCpu(current),
            string.Create(
                CultureInfo.CurrentCulture,
                $"CPU utilization stale, last sample {current.Percent:0.0} percent at {FormatClock(current.ObservedAt)}"))
        {
            VisualState = MetricVisualState.Stale,
            ObservedAt = current.ObservedAt,
            IsRetained = true,
        };

    private static MetricRowState DescribeCpuWithoutCurrent(
        CpuUtilizationReading reading,
        string value,
        string status,
        string accessibleName,
        MetricVisualState visualState) =>
        new("CPU", value, string.Empty, status, FormatRetainedCpu(reading.Retained), accessibleName)
        {
            VisualState = visualState,
            ObservedAt = reading.Retained?.ObservedAt,
            IsRetained = reading.Retained is not null,
        };

    private MetricRowState DescribeRam(RamUsageReading reading)
    {
        if (reading is { Availability: RamUsageAvailability.Available, Current: { } current })
        {
            return IsFresh(current.ObservedAt) ? DescribeCurrentRam(current) : DescribeStaleRam(current);
        }

        return new MetricRowState(
            "RAM",
            "Unavailable",
            "Physical memory",
            "RAM read failed.",
            FormatRetainedRam(reading.Retained),
            "RAM usage unavailable, read failed")
        {
            VisualState = MetricVisualState.Unavailable,
            ObservedAt = reading.Retained?.ObservedAt,
            IsRetained = reading.Retained is not null,
        };
    }

    private static MetricRowState DescribeCurrentRam(RamUsageSample current)
    {
        var used = current.UsedBytes / Gibibyte;
        var total = current.TotalBytes / Gibibyte;
        return new MetricRowState(
            "RAM",
            FormatPercent(current.UsedPercent),
            string.Create(CultureInfo.CurrentCulture, $"{used:0.0} / {total:0.0} GiB used"),
            FormatObserved(current.ObservedAt),
            string.Empty,
            string.Create(
                CultureInfo.CurrentCulture,
                $"RAM usage {current.UsedPercent:0.0} percent, {used:0.0} of {total:0.0} GiB used, observed {FormatClock(current.ObservedAt)}"))
        {
            MeterPercent = current.TotalBytes > 0 ? MetricPercentage.Normalize(current.UsedPercent) : null,
            VisualState = MetricVisualState.Current,
            ObservedAt = current.ObservedAt,
        };
    }

    private static MetricRowState DescribeStaleRam(RamUsageSample current)
    {
        var used = current.UsedBytes / Gibibyte;
        var total = current.TotalBytes / Gibibyte;
        return new MetricRowState(
            "RAM",
            "Stale",
            "Physical memory",
            "No current RAM reading.",
            FormatRetainedRam(current),
            string.Create(
                CultureInfo.CurrentCulture,
                $"RAM usage stale, last sample {used:0.0} of {total:0.0} GiB at {FormatClock(current.ObservedAt)}"))
        {
            VisualState = MetricVisualState.Stale,
            ObservedAt = current.ObservedAt,
            IsRetained = true,
        };
    }

    private bool IsFresh(DateTimeOffset observedAt) =>
        _timeProvider.GetUtcNow() - observedAt < _freshnessExpiry;

    private static string FormatPercent(double percent) =>
        string.Create(CultureInfo.CurrentCulture, $"{percent:0.0}%");

    private static string FormatClock(DateTimeOffset observedAt) =>
        observedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);

    private static string FormatObserved(DateTimeOffset observedAt) =>
        $"Observed {FormatClock(observedAt)}";

    private static string FormatRetainedCpu(CpuUtilizationSample? retained) =>
        retained is null
            ? string.Empty
            : string.Create(
                CultureInfo.CurrentCulture,
                $"Last sample {retained.Percent:0.0}% at {FormatClock(retained.ObservedAt)} (stale)");

    private static string FormatRetainedRam(RamUsageSample? retained) =>
        retained is null
            ? string.Empty
            : string.Create(
                CultureInfo.CurrentCulture,
                $"Last sample {retained.UsedBytes / Gibibyte:0.0} / {retained.TotalBytes / Gibibyte:0.0} GiB at {FormatClock(retained.ObservedAt)} (stale)");
}

public readonly record struct MetricRowState(
    string Label,
    string Value,
    string Detail,
    string Status,
    string Retained,
    string AccessibleName)
{
    public double? MeterPercent { get; init; }

    public MetricVisualState VisualState { get; init; } = MetricVisualState.Starting;

    public DateTimeOffset? ObservedAt { get; init; }

    public bool IsRetained { get; init; }
}
