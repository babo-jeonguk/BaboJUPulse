namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// The percentage is null when the capacity is zero or below the usage. The bytes stay valid.
/// </summary>
public sealed record GpuDedicatedMemorySample
{
    public GpuDedicatedMemorySample(ulong usedBytes, ulong capacityBytes, DateTimeOffset observedAt)
    {
        UsedBytes = usedBytes;
        CapacityBytes = capacityBytes;
        ObservedAt = observedAt;
    }

    public ulong UsedBytes { get; }

    public ulong CapacityBytes { get; }

    public DateTimeOffset ObservedAt { get; }

    public double? UsedPercent =>
        CapacityBytes > 0 && UsedBytes <= CapacityBytes
            ? 100.0 * UsedBytes / CapacityBytes
            : null;
}

public sealed record GpuDedicatedMemoryReading
{
    private GpuDedicatedMemoryReading(
        GpuMetricAvailability availability,
        GpuDedicatedMemorySample? current,
        GpuDedicatedMemorySample? retained,
        GpuUnavailableReason? reason)
    {
        Availability = availability;
        Current = current;
        Retained = retained;
        Reason = reason;
    }

    public GpuMetricAvailability Availability { get; }

    public GpuDedicatedMemorySample? Current { get; }

    public GpuDedicatedMemorySample? Retained { get; }

    public GpuUnavailableReason? Reason { get; }

    public bool IsStale => Current is null && Retained is not null;

    public static GpuDedicatedMemoryReading Available(GpuDedicatedMemorySample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new GpuDedicatedMemoryReading(GpuMetricAvailability.Available, sample, null, null);
    }

    public static GpuDedicatedMemoryReading Unavailable(
        GpuUnavailableReason reason,
        GpuDedicatedMemorySample? retained)
    {
        RequireReason(reason);
        return new GpuDedicatedMemoryReading(GpuMetricAvailability.Unavailable, null, retained, reason);
    }

    public static GpuDedicatedMemoryReading Unsupported(
        GpuUnavailableReason reason,
        GpuDedicatedMemorySample? retained)
    {
        RequireReason(reason);
        return new GpuDedicatedMemoryReading(GpuMetricAvailability.Unsupported, null, retained, reason);
    }

    private static void RequireReason(GpuUnavailableReason reason)
    {
        if (reason == GpuUnavailableReason.None)
        {
            throw new ArgumentOutOfRangeException(nameof(reason), "An unavailable GPU reading needs a reason.");
        }
    }
}
