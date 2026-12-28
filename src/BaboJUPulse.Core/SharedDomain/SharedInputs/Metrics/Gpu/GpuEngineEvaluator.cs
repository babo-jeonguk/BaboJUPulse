namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Pure GPU utilization aggregation. Valid process contributions on one physical
/// engine are summed; the busiest engine is the adapter estimate. Different engines
/// and adapters are never added or averaged.
/// </summary>
public static class GpuEngineEvaluator
{
    private const double MaximumAcceptedEngineSum = GpuUtilizationLimits.MaximumPercent;
    private const double MaximumAcceptedItemValue = GpuUtilizationLimits.MaximumPercent;

    public static GpuEngineEvaluation Evaluate(
        GpuAdapterSelection selection,
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        GpuCounterRead<GpuEngineCounterItem> read)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(adapters);
        ArgumentNullException.ThrowIfNull(read);

        if (selection.UnavailableReason is { } reason)
        {
            return GpuEngineEvaluation.Unavailable(reason, Array.Empty<uint>());
        }

        var adapter = selection.Adapter ??
            throw new InvalidOperationException("A selected GPU adapter must be present.");

        return EvaluateSelected(new GpuCounterAttribution(adapter.Luid, adapters), read);
    }

    internal static GpuEngineEvaluation EvaluateSelected(
        GpuCounterAttribution attribution,
        GpuCounterRead<GpuEngineCounterItem> read)
    {
        ArgumentNullException.ThrowIfNull(attribution);
        ArgumentNullException.ThrowIfNull(read);

        return read.Status switch
        {
            GpuCounterReadStatus.Baseline => GpuEngineEvaluation.Baseline(),
            GpuCounterReadStatus.CounterUnavailable => GpuEngineEvaluation.Unavailable(
                GpuUnavailableReason.CounterUnavailable,
                Array.Empty<uint>()),
            GpuCounterReadStatus.CollectionFailed => GpuEngineEvaluation.Unavailable(
                GpuUnavailableReason.QueryFailed,
                Array.Empty<uint>()),
            GpuCounterReadStatus.Available => EvaluateAvailable(attribution, read.Items),
            _ => throw new ArgumentOutOfRangeException(nameof(read), read.Status, "Unknown GPU counter read status."),
        };
    }

    private static GpuEngineEvaluation EvaluateAvailable(
        GpuCounterAttribution attribution,
        IReadOnlyList<GpuEngineCounterItem> items)
    {
        var (attributionReason, selected, physicalNodes) = attribution.Attribute(
            items,
            TryParse,
            GpuUnavailableReason.NoEngineInstances);
        var reason = attributionReason ?? ValidateItems(selected);
        return reason is null
            ? AggregateBusiestEngine(selected, physicalNodes)
            : GpuEngineEvaluation.Unavailable(reason.Value, physicalNodes);
    }

    private static (GpuLuid Luid, uint PhysicalNode, EngineItem Row)? TryParse(GpuEngineCounterItem item) =>
        GpuEngineInstanceParser.TryParse(item.InstanceName, out var instance)
            ? (instance.Luid, instance.PhysicalNode, new EngineItem(item, instance))
            : null;

    private static GpuUnavailableReason? ValidateItems(IReadOnlyList<EngineItem> selected)
    {
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        var seenProcesses = new HashSet<(GpuLuid Luid, uint PhysicalNode, uint EngineIndex, uint ProcessId)>();
        foreach (var entry in selected)
        {
            var semanticKey = (
                entry.Instance.Luid,
                entry.Instance.PhysicalNode,
                entry.Instance.EngineIndex,
                entry.Instance.ProcessId);
            if (!seenNames.Add(entry.Instance.InstanceName) || !seenProcesses.Add(semanticKey))
            {
                return GpuUnavailableReason.DuplicateInstance;
            }
        }

        foreach (var entry in selected)
        {
            if (!entry.Item.Status.IsValidValue())
            {
                return GpuUnavailableReason.InvalidStatus;
            }
        }

        return ValidateGroups(selected);
    }

    private static GpuUnavailableReason? ValidateGroups(IReadOnlyList<EngineItem> selected)
    {
        foreach (var group in selected.GroupBy(entry => (entry.Instance.PhysicalNode, entry.Instance.EngineIndex)))
        {
            var engineTypes = group.Select(entry => entry.Instance.EngineType).Distinct(StringComparer.Ordinal).ToList();
            if (engineTypes.Count != 1)
            {
                return GpuUnavailableReason.ConflictingEngineType;
            }

            var sum = 0.0;
            foreach (var entry in group)
            {
                if (!double.IsFinite(entry.Item.UtilizationPercent) ||
                    entry.Item.UtilizationPercent < 0 ||
                    entry.Item.UtilizationPercent > MaximumAcceptedItemValue)
                {
                    return GpuUnavailableReason.InvalidValue;
                }

                sum += entry.Item.UtilizationPercent;
            }

            if (!double.IsFinite(sum) || sum > MaximumAcceptedEngineSum)
            {
                return GpuUnavailableReason.EngineOutOfRange;
            }
        }

        return null;
    }

    private static GpuEngineEvaluation AggregateBusiestEngine(
        IReadOnlyList<EngineItem> selected,
        IReadOnlyList<uint> physicalNodes)
    {
        GpuEngineAggregation? busiest = null;
        foreach (var group in selected
            .GroupBy(entry => (entry.Instance.PhysicalNode, entry.Instance.EngineIndex))
            .OrderBy(group => group.Key.PhysicalNode)
            .ThenBy(group => group.Key.EngineIndex))
        {
            var sum = group.Sum(entry => entry.Item.UtilizationPercent);
            if (busiest is null || sum > busiest.Percent)
            {
                var first = group.First().Instance;
                busiest = new GpuEngineAggregation(sum, first.PhysicalNode, first.EngineIndex, first.EngineType);
            }
        }

        return busiest is null
            ? GpuEngineEvaluation.Unavailable(GpuUnavailableReason.NoEngineInstances, physicalNodes)
            : GpuEngineEvaluation.Available(busiest, physicalNodes);
    }

    private readonly record struct EngineItem(GpuEngineCounterItem Item, GpuEngineInstance Instance);
}
