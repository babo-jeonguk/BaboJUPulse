namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// The process utilization of the busiest physical engine. The raw percentage is kept, and above 100 it
/// is saturated.
/// </summary>
public sealed record GpuEngineAggregation
{
    public GpuEngineAggregation(
        double percent,
        uint physicalNode,
        uint engineIndex,
        string engineType)
    {
        if (!double.IsFinite(percent) || percent is < 0 or > GpuUtilizationLimits.MaximumPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(percent));
        }

        ArgumentNullException.ThrowIfNull(engineType);

        Percent = percent;
        PhysicalNode = physicalNode;
        EngineIndex = engineIndex;
        EngineType = engineType;
    }

    public double Percent { get; }

    public uint PhysicalNode { get; }

    public uint EngineIndex { get; }

    public string EngineType { get; }

    public bool IsSaturated => Percent > 100;
}

/// <summary>
/// Detected nodes are also returned with some failures, so that the tracker can reject an inconsistent
/// mapping.
/// </summary>
public sealed record GpuEngineEvaluation
{
    private GpuEngineEvaluation(
        GpuEngineAggregation? aggregation,
        bool isBaseline,
        GpuUnavailableReason? reason,
        IReadOnlyList<uint> physicalNodes)
    {
        Aggregation = aggregation;
        IsBaseline = isBaseline;
        Reason = reason;
        PhysicalNodes = physicalNodes;
    }

    public GpuEngineAggregation? Aggregation { get; }

    public bool IsBaseline { get; }

    public GpuUnavailableReason? Reason { get; }

    public IReadOnlyList<uint> PhysicalNodes { get; }

    public static GpuEngineEvaluation Available(
        GpuEngineAggregation aggregation,
        IReadOnlyList<uint> physicalNodes)
    {
        ArgumentNullException.ThrowIfNull(aggregation);
        ArgumentNullException.ThrowIfNull(physicalNodes);
        return new GpuEngineEvaluation(aggregation, false, null, physicalNodes);
    }

    public static GpuEngineEvaluation Baseline() =>
        new(null, true, null, Array.Empty<uint>());

    public static GpuEngineEvaluation Unavailable(
        GpuUnavailableReason reason,
        IReadOnlyList<uint> physicalNodes)
    {
        ArgumentNullException.ThrowIfNull(physicalNodes);
        return new GpuEngineEvaluation(null, false, reason, physicalNodes);
    }
}
