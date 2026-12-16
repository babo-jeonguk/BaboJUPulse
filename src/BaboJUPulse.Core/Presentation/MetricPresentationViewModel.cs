using System.Collections.ObjectModel;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// The fixed metric rows and the headline token order for the **Tray Icon** tooltip.
/// Presentation keeps the four supported metrics in one permanent order; preferences
/// no longer control visibility or ordering.
/// </summary>
public sealed class MetricPresentationViewModel
{
    private readonly Dictionary<DisplayMetricId, MetricRowViewModel> _rows;

    public MetricPresentationViewModel()
    {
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

    public void UpdateCpu(MetricRowState state) => _rows[DisplayMetricId.CpuUtilization].Update(state);

    public void UpdateRam(MetricRowState state) => _rows[DisplayMetricId.RamUsage].Update(state);

    public void UpdateGpu(MetricRowState utilization, MetricRowState dedicated)
    {
        _rows[DisplayMetricId.GpuUtilization].Update(utilization);
        _rows[DisplayMetricId.GpuDedicatedMemory].Update(dedicated);
    }

    public string BuildTrayText(
        string cpuValue,
        bool cpuHasCurrent,
        bool cpuIsStale,
        string ramValue,
        bool ramHasCurrent,
        bool ramIsStale,
        string gpuValue,
        bool gpuHasCurrent,
        bool gpuIsStale)
    {
        var parts = new List<string>(VisibleMetrics.Count + 1) { "BaboJUPulse" };
        parts.Add(cpuHasCurrent ? $"CPU {cpuValue}" : cpuIsStale ? "CPU Stale" : "CPU n/a");
        parts.Add(ramHasCurrent ? $"RAM {ramValue}" : ramIsStale ? "RAM Stale" : "RAM n/a");
        parts.Add(gpuHasCurrent ? $"GPU {gpuValue}" : gpuIsStale ? "GPU Stale" : "GPU n/a");
        return string.Join("  ", parts);
    }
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
