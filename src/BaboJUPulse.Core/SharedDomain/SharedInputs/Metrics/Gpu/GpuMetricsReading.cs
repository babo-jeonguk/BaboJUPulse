namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public sealed record GpuMetricsReading
{
    public GpuMetricsReading(
        string? adapterLabel,
        GpuUtilizationReading utilization,
        GpuDedicatedMemoryReading dedicated,
        GpuSharedMemoryReading shared)
    {
        ArgumentNullException.ThrowIfNull(utilization);
        ArgumentNullException.ThrowIfNull(dedicated);
        ArgumentNullException.ThrowIfNull(shared);

        AdapterLabel = adapterLabel;
        Utilization = utilization;
        Dedicated = dedicated;
        Shared = shared;
    }

    public string? AdapterLabel { get; }

    public GpuUtilizationReading Utilization { get; }

    public GpuDedicatedMemoryReading Dedicated { get; }

    public GpuSharedMemoryReading Shared { get; }
}
