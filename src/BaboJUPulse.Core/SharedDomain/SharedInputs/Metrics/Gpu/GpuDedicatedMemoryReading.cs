namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// One available dedicated GPU memory sample. Capacity is the DXGI dedicated video
/// memory value; a percentage is present only when capacity is positive and usage
/// does not exceed it. Bytes remain valid in the zero-capacity and above-capacity
/// cases.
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

/// <summary>
/// The current dedicated GPU memory outcome plus the last successful sample when
/// retained. A retained sample keeps its original observation time and is stale.
/// </summary>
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
