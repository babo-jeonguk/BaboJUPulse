namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// The description is a label, not an identity. The LUID joins the adapter to its PDH instances.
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
