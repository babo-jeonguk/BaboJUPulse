namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// One available shared GPU memory sample. Shared usage is bytes only; no
/// denominator or percentage is established for it.
/// </summary>
public sealed record GpuSharedMemorySample(ulong UsedBytes, DateTimeOffset ObservedAt);

/// <summary>
/// The current shared GPU memory outcome plus the last successful sample when
/// retained. A retained sample keeps its original observation time and is stale.
/// </summary>
public sealed record GpuSharedMemoryReading
{
    private GpuSharedMemoryReading(
        GpuMetricAvailability availability,
        GpuSharedMemorySample? current,
        GpuSharedMemorySample? retained,
        GpuUnavailableReason? reason)
    {
        Availability = availability;
        Current = current;
        Retained = retained;
        Reason = reason;
    }

    public GpuMetricAvailability Availability { get; }

    public GpuSharedMemorySample? Current { get; }

    public GpuSharedMemorySample? Retained { get; }

    public GpuUnavailableReason? Reason { get; }

    public bool IsStale => Current is null && Retained is not null;

    public static GpuSharedMemoryReading Available(GpuSharedMemorySample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new GpuSharedMemoryReading(GpuMetricAvailability.Available, sample, null, null);
    }

    public static GpuSharedMemoryReading Unavailable(
        GpuUnavailableReason reason,
        GpuSharedMemorySample? retained)
    {
        RequireReason(reason);
        return new GpuSharedMemoryReading(GpuMetricAvailability.Unavailable, null, retained, reason);
    }

    public static GpuSharedMemoryReading Unsupported(
        GpuUnavailableReason reason,
        GpuSharedMemorySample? retained)
    {
        RequireReason(reason);
        return new GpuSharedMemoryReading(GpuMetricAvailability.Unsupported, null, retained, reason);
    }

    private static void RequireReason(GpuUnavailableReason reason)
    {
        if (reason == GpuUnavailableReason.None)
        {
            throw new ArgumentOutOfRangeException(nameof(reason), "An unavailable GPU reading needs a reason.");
        }
    }
}
