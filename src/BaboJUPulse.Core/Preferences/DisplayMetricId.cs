namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// Stable identifiers for the five supported display metrics. The identifier is not a
/// label, index, or localized string, so visibility and ordering survive presentation
/// changes.
/// </summary>
public enum DisplayMetricId
{
    CpuUtilization,
    GpuUtilization,
    GpuDedicatedMemory,
    GpuSharedMemory,
    RamUsage,
}

/// <summary>
/// Stable serialized metric identifiers and their default order.
/// </summary>
public static class DisplayMetricIds
{
    public const string CpuUtilization = "cpuUtilization";
    public const string GpuUtilization = "gpuUtilization";
    public const string GpuDedicatedMemory = "gpuDedicatedMemory";
    public const string GpuSharedMemory = "gpuSharedMemory";
    public const string RamUsage = "ramUsage";

    private static readonly DisplayMetricId[] DefaultOrderValue =
    [
        DisplayMetricId.CpuUtilization,
        DisplayMetricId.GpuUtilization,
        DisplayMetricId.GpuDedicatedMemory,
        DisplayMetricId.GpuSharedMemory,
        DisplayMetricId.RamUsage,
    ];

    public static IReadOnlyList<DisplayMetricId> DefaultOrder => DefaultOrderValue;

    public static string ToStableId(DisplayMetricId metric) => metric switch
    {
        DisplayMetricId.CpuUtilization => CpuUtilization,
        DisplayMetricId.GpuUtilization => GpuUtilization,
        DisplayMetricId.GpuDedicatedMemory => GpuDedicatedMemory,
        DisplayMetricId.GpuSharedMemory => GpuSharedMemory,
        DisplayMetricId.RamUsage => RamUsage,
        _ => throw new ArgumentOutOfRangeException(nameof(metric)),
    };

    public static bool TryParse(string? value, out DisplayMetricId metric)
    {
        switch (value)
        {
            case CpuUtilization:
                metric = DisplayMetricId.CpuUtilization;
                return true;
            case GpuUtilization:
                metric = DisplayMetricId.GpuUtilization;
                return true;
            case GpuDedicatedMemory:
                metric = DisplayMetricId.GpuDedicatedMemory;
                return true;
            case GpuSharedMemory:
                metric = DisplayMetricId.GpuSharedMemory;
                return true;
            case RamUsage:
                metric = DisplayMetricId.RamUsage;
                return true;
            default:
                metric = default;
                return false;
        }
    }

    public static bool IsHeadline(DisplayMetricId metric) =>
        metric is DisplayMetricId.CpuUtilization or DisplayMetricId.GpuUtilization or DisplayMetricId.RamUsage;

    public static string FormatLabel(DisplayMetricId metric) => metric switch
    {
        DisplayMetricId.CpuUtilization => "CPU utilization",
        DisplayMetricId.GpuUtilization => "GPU utilization",
        DisplayMetricId.GpuDedicatedMemory => "Dedicated GPU memory",
        DisplayMetricId.GpuSharedMemory => "Shared GPU memory",
        DisplayMetricId.RamUsage => "RAM usage",
        _ => throw new ArgumentOutOfRangeException(nameof(metric)),
    };
}
