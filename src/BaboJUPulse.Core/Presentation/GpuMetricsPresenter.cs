using System.Globalization;
using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Core.Presentation;

internal sealed record GpuPresentation(
    string Label,
    string Value,
    string Detail,
    string Status,
    string Retained,
    string AccessibleName,
    bool UtilizationHasCurrent,
    bool IsStale,
    MetricRowState UtilizationRow,
    MetricRowState DedicatedRow);

/// <summary>
/// Formats one coherent GPU acquisition into the existing combined detail and three
/// independently displayable metric rows. Availability, freshness, units, capacity, and
/// retained observations stay explicit per metric.
/// </summary>
internal static class GpuMetricsPresenter
{
    internal static GpuPresentation Describe(
        GpuMetricsReading reading,
        DateTimeOffset now,
        TimeSpan freshnessExpiry)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(freshnessExpiry, TimeSpan.Zero);

        var utilization = DescribeUtilization(reading.Utilization, now, freshnessExpiry);
        var dedicated = DescribeDedicated(reading.Dedicated, now, freshnessExpiry);
        var shared = DescribeShared(reading.Shared, now, freshnessExpiry);
        var label = FormatGpuLabel(reading);
        var retained = BuildRowRetained(reading);
        return new GpuPresentation(
            label,
            utilization.Value,
            CombineDetail(dedicated.Detail, shared.Detail),
            CombineStatus(utilization.Status, dedicated.Status, shared.Status),
            BuildGpuRetained(reading),
            BuildGpuAccessibleName(reading, utilization, dedicated, shared),
            utilization.HasCurrent,
            utilization.IsStale || dedicated.IsStale || shared.IsStale,
            BuildRowState(
                "GPU utilization",
                utilization.Value,
                label,
                utilization.Status,
                retained,
                BuildRowAccessibleName(label, "GPU utilization", utilization.Value, utilization.Status),
                utilization),
            BuildRowState(
                "Dedicated GPU memory",
                dedicated.Value,
                CombineDedicatedRowDetail(label, dedicated.Detail),
                dedicated.Status,
                string.Empty,
                BuildRowAccessibleName(label, "Dedicated GPU memory", dedicated.Detail, dedicated.Status),
                dedicated));
    }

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
                    HasCurrent: true,
                    IsStale: false,
                    MeterPercent: MetricPercentage.Normalize(sample.Percent),
                    VisualState: sample.IsSaturated ? MetricVisualState.Saturated : MetricVisualState.Current,
                    ObservedAt: sample.ObservedAt,
                    IsRetained: false);
            }

            return new GpuMetricDescription(
                FormatStaleGpuUtilization(sample),
                string.Empty,
                $"Utilization stale; last {FormatClock(sample.ObservedAt)}",
                HasCurrent: false,
                IsStale: true,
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
                HasCurrent: false,
                IsStale: reading.Retained is not null,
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
            HasCurrent: false,
            IsStale: reading.Retained is not null,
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
                fresh,
                !fresh,
                MeterPercent: meterPercent,
                VisualState: fresh ? MetricVisualState.Current : MetricVisualState.Stale,
                ObservedAt: sample.ObservedAt,
                IsRetained: !fresh);
        }

        return DescribeUnavailableMemory(
            "Dedicated",
            reading.Availability,
            reading.Reason,
            reading.Retained is null ? null : FormatDedicated(reading.Retained),
            reading.Retained?.ObservedAt);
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

    private static GpuMetricDescription DescribeShared(
        GpuSharedMemoryReading reading,
        DateTimeOffset now,
        TimeSpan freshnessExpiry)
    {
        if (reading.Availability == GpuMetricAvailability.Available && reading.Current is not null)
        {
            var sample = reading.Current;
            var fresh = IsFresh(sample.ObservedAt, now, freshnessExpiry);
            var detail = FormatShared(sample) + (fresh ? string.Empty : " (stale)");
            var status = fresh
                ? $"Shared observed {FormatClock(sample.ObservedAt)}"
                : $"Shared stale; last {FormatClock(sample.ObservedAt)}";
            return new GpuMetricDescription(
                string.Empty,
                detail,
                status,
                fresh,
                !fresh,
                MeterPercent: null,
                VisualState: fresh ? MetricVisualState.Current : MetricVisualState.Stale,
                ObservedAt: sample.ObservedAt,
                IsRetained: !fresh);
        }

        return DescribeUnavailableMemory(
            "Shared",
            reading.Availability,
            reading.Reason,
            reading.Retained is null ? null : FormatShared(reading.Retained),
            reading.Retained?.ObservedAt);
    }

    private static GpuMetricDescription DescribeUnavailableMemory(
        string name,
        GpuMetricAvailability availability,
        GpuUnavailableReason? reason,
        string? retainedDetail,
        DateTimeOffset? retainedAt)
    {
        var reasonText = DescribeGpuReason(reason);
        var unsupported = availability == GpuMetricAvailability.Unsupported;
        var value = unsupported ? "Unsupported" : "Unavailable";
        var visualState = unsupported
            ? MetricVisualState.Unsupported
            : MetricVisualState.Unavailable;
        if (retainedDetail is not null && retainedAt is not null)
        {
            return new GpuMetricDescription(
                value,
                retainedDetail + " (stale)",
                $"{name} unavailable: {reasonText} Last sample {FormatClock(retainedAt.Value)}.",
                HasCurrent: false,
                IsStale: true,
                MeterPercent: null,
                VisualState: visualState,
                ObservedAt: retainedAt,
                IsRetained: true);
        }

        return new GpuMetricDescription(
            value,
            $"{name} {value.ToLowerInvariant()}",
            $"{name} unavailable: {reasonText}",
            HasCurrent: false,
            IsStale: false,
            MeterPercent: null,
            VisualState: visualState,
            ObservedAt: null,
            IsRetained: false);
    }

    private static MetricRowState BuildRowState(
        string label,
        string value,
        string detail,
        string status,
        string retained,
        string accessibleName,
        GpuMetricDescription description) =>
        new(label, value, detail, status, retained, accessibleName)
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

    private static string CombineDedicatedRowDetail(string adapter, string detail) =>
        string.IsNullOrEmpty(detail)
            ? adapter
            : string.IsNullOrEmpty(adapter)
                ? detail
                : $"{adapter}\n{detail}";

    private static string CombineDetail(string dedicated, string shared)
    {
        if (string.IsNullOrEmpty(dedicated))
        {
            return shared;
        }

        return string.IsNullOrEmpty(shared) ? dedicated : $"{dedicated}\n{shared}";
    }

    private static string CombineStatus(string utilization, string dedicated, string shared)
    {
        var parts = new List<string>(3);
        AddStatus(parts, utilization);
        AddStatus(parts, dedicated);
        AddStatus(parts, shared);
        return string.Join(" · ", parts);
    }

    private static void AddStatus(List<string> parts, string status)
    {
        if (!string.IsNullOrEmpty(status))
        {
            parts.Add(status);
        }
    }

    private static string BuildGpuRetained(GpuMetricsReading reading)
    {
        if (reading.Utilization.Current is null && reading.Utilization.Retained is { } utilization)
        {
            return $"Last utilization {FormatGpuUtilization(utilization)} at {FormatClock(utilization.ObservedAt)}";
        }

        return string.Empty;
    }

    private static string BuildRowRetained(GpuMetricsReading reading) =>
        reading.Utilization.Current is null && reading.Utilization.Retained is { } retained
            ? string.Create(
                CultureInfo.CurrentCulture,
                $"Last sample {FormatGpuUtilization(retained)} at {FormatClock(retained.ObservedAt)} (stale)")
            : string.Empty;

    private static string BuildGpuAccessibleName(
        GpuMetricsReading reading,
        GpuMetricDescription utilization,
        GpuMetricDescription dedicated,
        GpuMetricDescription shared)
    {
        var parts = new List<string>(5)
        {
            FormatGpuLabel(reading),
            $"GPU utilization {utilization.Value}",
        };
        AddAccessible(parts, dedicated.Detail);
        AddAccessible(parts, shared.Detail);
        AddAccessible(parts, utilization.Status);
        AddAccessible(parts, dedicated.Status);
        AddAccessible(parts, shared.Status);
        return string.Join(". ", parts).Replace('\n', ',');
    }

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

    private static string FormatShared(GpuSharedMemorySample sample) =>
        string.Create(CultureInfo.CurrentCulture, $"Shared {FormatBytes(sample.UsedBytes)}");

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
        bool HasCurrent,
        bool IsStale,
        double? MeterPercent,
        MetricVisualState VisualState,
        DateTimeOffset? ObservedAt,
        bool IsRetained);
}
