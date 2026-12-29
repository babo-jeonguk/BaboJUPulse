namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public sealed record GpuMemoryEvaluation
{
    private GpuMemoryEvaluation(ulong? usedBytes, GpuUnavailableReason? reason, IReadOnlyList<uint> physicalNodes)
    {
        UsedBytes = usedBytes;
        Reason = reason;
        PhysicalNodes = physicalNodes;
    }

    public ulong? UsedBytes { get; }

    public GpuUnavailableReason? Reason { get; }

    public IReadOnlyList<uint> PhysicalNodes { get; }

    public static GpuMemoryEvaluation Available(ulong usedBytes, IReadOnlyList<uint> physicalNodes)
    {
        ArgumentNullException.ThrowIfNull(physicalNodes);
        return new GpuMemoryEvaluation(usedBytes, null, physicalNodes);
    }

    public static GpuMemoryEvaluation Unavailable(
        GpuUnavailableReason reason,
        IReadOnlyList<uint> physicalNodes)
    {
        ArgumentNullException.ThrowIfNull(physicalNodes);
        return new GpuMemoryEvaluation(null, reason, physicalNodes);
    }
}
