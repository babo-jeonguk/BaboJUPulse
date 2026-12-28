namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Session-local adapter metadata from DXGI. The description is a display label,
/// not an identity; the LUID is the join key to PDH instances.
/// </summary>
public sealed record GpuAdapterDescriptor
{
    public GpuAdapterDescriptor(
        string description,
        GpuLuid luid,
        ulong dedicatedVideoMemoryBytes,
        bool isSoftware)
    {
        ArgumentNullException.ThrowIfNull(description);

        Description = description;
        Luid = luid;
        DedicatedVideoMemoryBytes = dedicatedVideoMemoryBytes;
        IsSoftware = isSoftware;
    }

    public string Description { get; }

    public GpuLuid Luid { get; }

    public ulong DedicatedVideoMemoryBytes { get; }

    public bool IsSoftware { get; }
}
