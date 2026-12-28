namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// The accepted raw utilization ceiling. Values above 100 through this bound are
/// retained as saturated measurements; values above it are unavailable.
/// </summary>
public static class GpuUtilizationLimits
{
    public const double MaximumPercent = 102.0;
}

public enum GpuMetricAvailability
{
    Available,
    WarmingUp,
    Unavailable,
    Unsupported,
}

/// <summary>
/// One available GPU utilization sample. A raw value above 100 through the accepted
/// tolerance is retained and flagged as saturated instead of being silently clamped.
/// </summary>
public sealed record GpuUtilizationSample
{
    public GpuUtilizationSample(double percent, DateTimeOffset observedAt)
    {
        if (!double.IsFinite(percent) || percent is < 0 or > GpuUtilizationLimits.MaximumPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(percent));
        }

        Percent = percent;
        ObservedAt = observedAt;
    }

    public double Percent { get; }

    public bool IsSaturated => Percent > 100;

    public DateTimeOffset ObservedAt { get; }
}

/// <summary>
/// The current GPU utilization outcome plus the last successful sample when retained.
/// A retained sample keeps its original observation time and is stale.
/// </summary>
public sealed record GpuUtilizationReading
{
    private GpuUtilizationReading(
        GpuMetricAvailability availability,
        GpuUtilizationSample? current,
        GpuUtilizationSample? retained,
        GpuUnavailableReason? reason)
    {
        Availability = availability;
        Current = current;
        Retained = retained;
        Reason = reason;
    }

    public GpuMetricAvailability Availability { get; }

    public GpuUtilizationSample? Current { get; }

    public GpuUtilizationSample? Retained { get; }

    public GpuUnavailableReason? Reason { get; }

    public bool IsStale => Current is null && Retained is not null;

    public static GpuUtilizationReading Available(GpuUtilizationSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new GpuUtilizationReading(GpuMetricAvailability.Available, sample, null, null);
    }

    public static GpuUtilizationReading WarmingUp(GpuUtilizationSample? retained) =>
        new(GpuMetricAvailability.WarmingUp, null, retained, null);

    public static GpuUtilizationReading Unavailable(GpuUnavailableReason reason, GpuUtilizationSample? retained)
    {
        RequireReason(reason);
        return new GpuUtilizationReading(GpuMetricAvailability.Unavailable, null, retained, reason);
    }

    public static GpuUtilizationReading Unsupported(GpuUnavailableReason reason, GpuUtilizationSample? retained)
    {
        RequireReason(reason);
        return new GpuUtilizationReading(GpuMetricAvailability.Unsupported, null, retained, reason);
    }

    private static void RequireReason(GpuUnavailableReason reason)
    {
        if (reason == GpuUnavailableReason.None)
        {
            throw new ArgumentOutOfRangeException(nameof(reason), "An unavailable GPU reading needs a reason.");
        }
    }
}
