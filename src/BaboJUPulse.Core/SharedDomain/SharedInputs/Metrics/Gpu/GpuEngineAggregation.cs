namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// The busiest physical engine's summed process utilization for one adapter.
/// The raw percentage is retained; saturation is explicit above 100.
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
/// A successful engine aggregation, an explicit unavailable reason, or the first
/// rate-counter baseline. Detected nodes are returned even on some failures so the
/// tracker can reject inconsistent mapping instead of guessing.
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
