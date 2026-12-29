namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public sealed record GpuSharedMemorySample(ulong UsedBytes, DateTimeOffset ObservedAt);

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
