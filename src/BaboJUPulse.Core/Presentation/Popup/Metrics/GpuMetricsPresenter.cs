using System.Globalization;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

/// <summary>
/// Projects one coherent GPU acquisition into its two rows and its tooltip headline.
/// Availability, freshness, units, capacity, and retained observations stay explicit per
/// metric. Shared GPU memory has no row; it only decides whether a headline without a
/// current utilization reads as stale.
/// </summary>
internal static class GpuMetricsPresenter
{
    internal static (MetricRowState Utilization, MetricRowState Dedicated, string Headline) Describe(
        GpuMetricsReading reading,
        DateTimeOffset now,
        TimeSpan freshnessExpiry)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(freshnessExpiry, TimeSpan.Zero);

        var label = FormatGpuLabel(reading);
        var utilization = DescribeUtilization(reading.Utilization, now, freshnessExpiry);
        var dedicated = DescribeDedicated(reading.Dedicated, now, freshnessExpiry);
        var hasCurrent = utilization.VisualState is MetricVisualState.Current or MetricVisualState.Saturated;
        var isStale = utilization.IsRetained ||
            dedicated.IsRetained ||
            IsSharedStale(reading.Shared, now, freshnessExpiry);
        return (
            BuildRowState(
                "GPU utilization",
                label,
                BuildRowRetained(reading),
                BuildRowAccessibleName(label, "GPU utilization", utilization.Value, utilization.Status),
                utilization),
            BuildRowState(
                "Dedicated GPU memory",
                $"{label}\n{dedicated.Detail}",
                string.Empty,
                BuildRowAccessibleName(label, "Dedicated GPU memory", dedicated.Detail, dedicated.Status),
                dedicated),
            hasCurrent ? utilization.Value : isStale ? "Stale" : "n/a");
    }

    private static bool IsSharedStale(
        GpuSharedMemoryReading reading,
        DateTimeOffset now,
        TimeSpan freshnessExpiry) =>
        reading is { Availability: GpuMetricAvailability.Available, Current: { } sample }
            ? !IsFresh(sample.ObservedAt, now, freshnessExpiry)
            : reading.Retained is not null;

    private static GpuMetricDescription DescribeUtilization(
        GpuUtilizationReading reading,
        DateTimeOffset now,
        TimeSpan freshnessExpiry)
    {
        if (reading.Availability == GpuMetricAvailability.Available && reading.Current is not null)
        {
            var sample = reading.Current;
            if (IsFresh(sample.ObservedAt, now, freshnessExpiry))
            {
                var freshValue = FormatGpuUtilization(sample);
                var freshStatus = sample.IsSaturated
                    ? $"Utilization saturated; observed {FormatClock(sample.ObservedAt)}"
                    : $"Utilization observed {FormatClock(sample.ObservedAt)}";
                return new GpuMetricDescription(
                    freshValue,
                    string.Empty,
                    freshStatus,
                    MeterPercent: MetricPercentage.Normalize(sample.Percent),
                    VisualState: sample.IsSaturated ? MetricVisualState.Saturated : MetricVisualState.Current,
                    ObservedAt: sample.ObservedAt,
                    IsRetained: false);
            }

            return new GpuMetricDescription(
                FormatStaleGpuUtilization(sample),
                string.Empty,
                $"Utilization stale; last {FormatClock(sample.ObservedAt)}",
                MeterPercent: null,
                VisualState: MetricVisualState.Stale,
                ObservedAt: sample.ObservedAt,
                IsRetained: true);
        }

        if (reading.Availability == GpuMetricAvailability.WarmingUp)
        {
            return new GpuMetricDescription(
                "Warming up",
                string.Empty,
                "Waiting for the first GPU baseline.",
                MeterPercent: null,
                VisualState: MetricVisualState.WarmingUp,
                ObservedAt: reading.Retained?.ObservedAt,
                IsRetained: reading.Retained is not null);
        }

        var reason = DescribeGpuReason(reading.Reason);
        var unsupported = reading.Availability == GpuMetricAvailability.Unsupported;
        var value = unsupported ? "Unsupported" : "Unavailable";
        var retained = reading.Retained is null
            ? reason
            : $"{reason} Last sample {FormatClock(reading.Retained.ObservedAt)}.";
        return new GpuMetricDescription(
            value,
            string.Empty,
            retained,
            MeterPercent: null,
            VisualState: unsupported ? MetricVisualState.Unsupported : MetricVisualState.Unavailable,
            ObservedAt: reading.Retained?.ObservedAt,
            IsRetained: reading.Retained is not null);
    }

    private static GpuMetricDescription DescribeDedicated(
        GpuDedicatedMemoryReading reading,
        DateTimeOffset now,
        TimeSpan freshnessExpiry)
    {
        if (reading.Availability == GpuMetricAvailability.Available && reading.Current is not null)
        {
            var sample = reading.Current;
            var fresh = IsFresh(sample.ObservedAt, now, freshnessExpiry);
            var detail = FormatDedicated(sample) + (fresh ? string.Empty : " (stale)");
            var status = fresh
                ? $"Dedicated observed {FormatClock(sample.ObservedAt)}"
                : $"Dedicated stale; last {FormatClock(sample.ObservedAt)}";
            var meterPercent = fresh && sample.CapacityBytes > 0 && sample.UsedPercent is double percent
                ? MetricPercentage.Normalize(percent)
                : null;
            return new GpuMetricDescription(
                FormatDedicatedRowValue(sample, fresh),
                detail,
                status,
                MeterPercent: meterPercent,
                VisualState: fresh ? MetricVisualState.Current : MetricVisualState.Stale,
                ObservedAt: sample.ObservedAt,
                IsRetained: !fresh);
        }

        return DescribeUnavailableDedicated(reading);
    }

    private static string FormatDedicatedRowValue(GpuDedicatedMemorySample sample, bool fresh)
    {
        if (!fresh)
        {
            return "Stale";
        }

        if (sample.CapacityBytes == 0)
        {
            return "Capacity unknown";
        }

        return sample.UsedPercent is double percent
            ? FormatPercent(percent)
            : "Unavailable";
    }

    private static GpuMetricDescription DescribeUnavailableDedicated(GpuDedicatedMemoryReading reading)
    {
        var unsupported = reading.Availability == GpuMetricAvailability.Unsupported;
        var value = unsupported ? "Unsupported" : "Unavailable";
        var status = $"Dedicated unavailable: {DescribeGpuReason(reading.Reason)}";
        return new GpuMetricDescription(
            value,
            reading.Retained is null
                ? $"Dedicated {value.ToLowerInvariant()}"
                : FormatDedicated(reading.Retained) + " (stale)",
            reading.Retained is null
                ? status
                : $"{status} Last sample {FormatClock(reading.Retained.ObservedAt)}.",
            MeterPercent: null,
            VisualState: unsupported ? MetricVisualState.Unsupported : MetricVisualState.Unavailable,
            ObservedAt: reading.Retained?.ObservedAt,
            IsRetained: reading.Retained is not null);
    }

    private static MetricRowState BuildRowState(
        string label,
        string detail,
        string retained,
        string accessibleName,
        GpuMetricDescription description) =>
        new(label, description.Value, detail, description.Status, retained, accessibleName)
        {
            MeterPercent = description.MeterPercent,
            VisualState = description.VisualState,
            ObservedAt = description.ObservedAt,
            IsRetained = description.IsRetained,
        };

    private static bool IsFresh(DateTimeOffset observedAt, DateTimeOffset now, TimeSpan expiry) =>
        now - observedAt < expiry;

    private static string FormatGpuLabel(GpuMetricsReading reading)
    {
        if (!string.IsNullOrWhiteSpace(reading.AdapterLabel))
        {
            return reading.AdapterLabel;
        }

        var reason = reading.Utilization.Reason ?? reading.Dedicated.Reason ?? reading.Shared.Reason;
        return reason switch
        {
            GpuUnavailableReason.NoHardwareAdapter => "No GPU",
            GpuUnavailableReason.MultipleHardwareAdapters => "Multiple GPUs",
            GpuUnavailableReason.SnapshotInvalidated or GpuUnavailableReason.MappingUnavailable => "GPU changed",
            GpuUnavailableReason.UnsupportedEnvironment => "GPU unsupported",
            _ => "GPU",
        };
    }

    private static string BuildRowRetained(GpuMetricsReading reading) =>
        reading.Utilization.Current is null && reading.Utilization.Retained is { } retained
            ? string.Create(
                CultureInfo.CurrentCulture,
                $"Last sample {FormatGpuUtilization(retained)} at {FormatClock(retained.ObservedAt)} (stale)")
            : string.Empty;

    private static string BuildRowAccessibleName(
        string adapter,
        string label,
        string value,
        string status)
    {
        var parts = new List<string>(4) { adapter, label };
        AddAccessible(parts, value);
        AddAccessible(parts, status);
        return string.Join(". ", parts).Replace('\n', ',');
    }

    private static void AddAccessible(List<string> parts, string text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            parts.Add(text);
        }
    }

    private static string FormatDedicated(GpuDedicatedMemorySample sample)
    {
        var used = FormatBytes(sample.UsedBytes);
        if (sample.CapacityBytes == 0)
        {
            return $"Dedicated {used} (capacity unknown)";
        }

        var capacity = FormatBytes(sample.CapacityBytes);
        return sample.UsedPercent is double percent
            ? string.Create(CultureInfo.CurrentCulture, $"Dedicated {used} / {capacity} ({percent:0.0}%)")
            : $"Dedicated {used} / {capacity} (percentage unavailable)";
    }

    private static string FormatGpuUtilization(GpuUtilizationSample sample) =>
        sample.IsSaturated
            ? string.Create(CultureInfo.CurrentCulture, $"{sample.Percent:0.0}% (sat.)")
            : FormatPercent(sample.Percent);

    private static string FormatStaleGpuUtilization(GpuUtilizationSample sample) =>
        sample.IsSaturated
            ? string.Create(CultureInfo.CurrentCulture, $"{sample.Percent:0.0}% (sat., stale)")
            : string.Create(CultureInfo.CurrentCulture, $"{sample.Percent:0.0}% (stale)");

    private static string FormatBytes(ulong bytes)
    {
        if (bytes < 1024)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{bytes} B");
        }

        var value = (double)bytes;
        var unitIndex = -1;
        do
        {
            value /= 1024;
            unitIndex++;
        }
        while (value >= 1024 && unitIndex < 3);

        var units = unitIndex switch
        {
            0 => "KiB",
            1 => "MiB",
            2 => "GiB",
            _ => "TiB",
        };
        return string.Create(CultureInfo.CurrentCulture, $"{value:0.0} {units}");
    }

    private static string DescribeGpuReason(GpuUnavailableReason? reason) => reason switch
    {
        GpuUnavailableReason.NoHardwareAdapter => "No hardware GPU adapter detected.",
        GpuUnavailableReason.MultipleHardwareAdapters => "Multiple hardware GPUs are not supported in this view.",
        GpuUnavailableReason.SnapshotInvalidated => "GPU adapter mapping changed; values are withheld.",
        GpuUnavailableReason.MappingUnavailable => "GPU physical node mapping is ambiguous.",
        GpuUnavailableReason.AdapterEnumerationFailed => "GPU adapter enumeration failed.",
        GpuUnavailableReason.QueryFailed => "GPU acquisition failed.",
        GpuUnavailableReason.CounterUnavailable => "GPU counter is unavailable.",
        GpuUnavailableReason.NoEngineInstances => "No GPU engine instances are available.",
        GpuUnavailableReason.NoMemoryInstance => "No GPU memory instances are available.",
        GpuUnavailableReason.MalformedInstance => "GPU counter data was malformed.",
        GpuUnavailableReason.DuplicateInstance => "GPU counter instances were ambiguous.",
        GpuUnavailableReason.UnknownAdapter => "GPU counter identity did not match the adapter.",
        GpuUnavailableReason.InvalidStatus => "GPU counter status was invalid.",
        GpuUnavailableReason.ConflictingEngineType => "GPU engine identity was inconsistent.",
        GpuUnavailableReason.InvalidValue => "GPU counter value was invalid.",
        GpuUnavailableReason.EngineOutOfRange => "GPU utilization was outside the accepted range.",
        GpuUnavailableReason.UnsupportedEnvironment => "GPU metrics are not supported on this system.",
        GpuUnavailableReason.UnexpectedFailure => "GPU sampling failed unexpectedly.",
        _ => "GPU metric is unavailable.",
    };

    private static string FormatPercent(double percent) =>
        string.Create(CultureInfo.CurrentCulture, $"{percent:0.0}%");

    private static string FormatClock(DateTimeOffset observedAt) =>
        observedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);

    private readonly record struct GpuMetricDescription(
        string Value,
        string Detail,
        string Status,
        double? MeterPercent,
        MetricVisualState VisualState,
        DateTimeOffset? ObservedAt,
        bool IsRetained);
}
