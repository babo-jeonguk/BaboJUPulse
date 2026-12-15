using System.Collections.ObjectModel;
using System.ComponentModel;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// The ordered metric rows and the headline token order for the **Tray Icon** tooltip.
/// Visibility and order are presentation state only; a hidden row keeps receiving its
/// latest reading so freshness continues to age exactly like a visible row.
/// </summary>
public sealed class MetricPresentationViewModel : INotifyPropertyChanged
{
    private readonly Dictionary<DisplayMetricId, MetricRowViewModel> _rows;
    private DisplayPreferences _preferences = DisplayPreferences.Default;
    private bool _useLegacyTooltipOrder = true;
    private bool _hasVisibleMetrics = true;

    public MetricPresentationViewModel()
    {
        _rows = DisplayMetricIds.DefaultOrder.ToDictionary(
            metric => metric,
            metric => new MetricRowViewModel(metric));
        ApplyMetricLayout();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<MetricRowViewModel> VisibleMetrics { get; } = [];

    public bool HasVisibleMetrics
    {
        get => _hasVisibleMetrics;
        private set
        {
            if (_hasVisibleMetrics == value)
            {
                return;
            }

            _hasVisibleMetrics = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasVisibleMetrics)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EmptyMetricsMessage)));
        }
    }

    public string EmptyMetricsMessage =>
        _hasVisibleMetrics ? string.Empty : "All metrics are hidden. Open Settings to choose visible metrics.";

    public void ApplyDisplayPreferences(DisplayPreferences preferences, bool useLegacyTooltipOrder)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        _preferences = preferences;
        _useLegacyTooltipOrder = useLegacyTooltipOrder;
        ApplyMetricLayout();
    }

    public void UpdateCpu(MetricRowState state) => _rows[DisplayMetricId.CpuUtilization].Update(state);

    public void UpdateRam(MetricRowState state) => _rows[DisplayMetricId.RamUsage].Update(state);

    public void UpdateGpu(MetricRowState utilization, MetricRowState dedicated, MetricRowState shared)
    {
        _rows[DisplayMetricId.GpuUtilization].Update(utilization);
        _rows[DisplayMetricId.GpuDedicatedMemory].Update(dedicated);
        _rows[DisplayMetricId.GpuSharedMemory].Update(shared);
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
        var order = _useLegacyTooltipOrder
            ? new[]
            {
                DisplayMetricId.CpuUtilization,
                DisplayMetricId.RamUsage,
                DisplayMetricId.GpuUtilization,
            }
            : _preferences.Metrics
                .Select(preference => preference.Id)
                .Where(DisplayMetricIds.IsHeadline)
                .ToArray();

        var parts = new List<string>(order.Length + 1) { "BaboJUPulse" };
        foreach (var metric in order)
        {
            if (!_preferences.IsVisible(metric))
            {
                continue;
            }

            parts.Add(metric switch
            {
                DisplayMetricId.CpuUtilization =>
                    cpuHasCurrent ? $"CPU {cpuValue}" : cpuIsStale ? "CPU Stale" : "CPU n/a",
                DisplayMetricId.RamUsage =>
                    ramHasCurrent ? $"RAM {ramValue}" : ramIsStale ? "RAM Stale" : "RAM n/a",
                DisplayMetricId.GpuUtilization =>
                    gpuHasCurrent ? $"GPU {gpuValue}" : gpuIsStale ? "GPU Stale" : "GPU n/a",
                _ => string.Empty,
            });
        }

        return string.Join("  ", parts.Where(part => !string.IsNullOrEmpty(part)));
    }

    private void ApplyMetricLayout()
    {
        VisibleMetrics.Clear();
        var index = 0;
        foreach (var preference in _preferences.Metrics)
        {
            if (!preference.Visible || !_rows.TryGetValue(preference.Id, out var row))
            {
                continue;
            }

            row.SetShowTopSeparator(index > 0);
            VisibleMetrics.Add(row);
            index++;
        }

        HasVisibleMetrics = VisibleMetrics.Count > 0;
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
