namespace BaboJUPulse.Core.Metrics;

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

        if (selection.Status == GpuAdapterSelectionStatus.NoHardwareAdapter)
        {
            return GpuEngineEvaluation.Unavailable(GpuUnavailableReason.NoHardwareAdapter, Array.Empty<uint>());
        }

        if (selection.Status == GpuAdapterSelectionStatus.MultipleHardwareAdapters)
        {
            return GpuEngineEvaluation.Unavailable(GpuUnavailableReason.MultipleHardwareAdapters, Array.Empty<uint>());
        }

        var adapter = selection.Adapter ??
            throw new InvalidOperationException("A selected GPU adapter must be present.");

        return read.Status switch
        {
            GpuCounterReadStatus.Baseline => GpuEngineEvaluation.Baseline(),
            GpuCounterReadStatus.CounterUnavailable => GpuEngineEvaluation.Unavailable(
                GpuUnavailableReason.CounterUnavailable,
                Array.Empty<uint>()),
            GpuCounterReadStatus.CollectionFailed => GpuEngineEvaluation.Unavailable(
                GpuUnavailableReason.QueryFailed,
                Array.Empty<uint>()),
            GpuCounterReadStatus.Available => EvaluateAvailable(adapter, adapters, read.Items),
            _ => throw new ArgumentOutOfRangeException(nameof(read), read.Status, "Unknown GPU counter read status."),
        };
    }

    private static GpuEngineEvaluation EvaluateAvailable(
        GpuAdapterDescriptor adapter,
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        IReadOnlyList<GpuEngineCounterItem> items)
    {
        var filtered = FilterItems(adapter, adapters, items);
        var physicalNodes = SortedNodes(filtered.Nodes);

        if (filtered.HasMalformedInstance)
        {
            return GpuEngineEvaluation.Unavailable(GpuUnavailableReason.MalformedInstance, physicalNodes);
        }

        if (filtered.HasUnknownAdapter)
        {
            return GpuEngineEvaluation.Unavailable(GpuUnavailableReason.UnknownAdapter, physicalNodes);
        }

        if (filtered.Selected.Count == 0)
        {
            return GpuEngineEvaluation.Unavailable(GpuUnavailableReason.NoEngineInstances, physicalNodes);
        }

        if (filtered.Nodes.Count > 1)
        {
            return GpuEngineEvaluation.Unavailable(GpuUnavailableReason.MappingUnavailable, physicalNodes);
        }

        var invalidReason = ValidateItems(filtered.Selected);
        if (invalidReason is not null)
        {
            return GpuEngineEvaluation.Unavailable(invalidReason.Value, physicalNodes);
        }

        return AggregateBusiestEngine(filtered.Selected, physicalNodes);
    }

    private static FilteredEngineItems FilterItems(
        GpuAdapterDescriptor adapter,
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        IReadOnlyList<GpuEngineCounterItem> items)
    {
        var softwareLuids = new HashSet<GpuLuid>();
        foreach (var descriptor in adapters)
        {
            if (descriptor.IsSoftware)
            {
                _ = softwareLuids.Add(descriptor.Luid);
            }
        }

        var selected = new List<EngineItem>(items.Count);
        var nodes = new HashSet<uint>();
        var hasMalformed = false;
        var hasUnknownAdapter = false;

        foreach (var item in items)
        {
            if (!GpuEngineInstanceParser.TryParse(item.InstanceName, out var instance))
            {
                hasMalformed = true;
                continue;
            }

            if (softwareLuids.Contains(instance.Luid))
            {
                continue;
            }

            if (instance.Luid != adapter.Luid)
            {
                hasUnknownAdapter = true;
                continue;
            }

            _ = nodes.Add(instance.PhysicalNode);
            selected.Add(new EngineItem(item, instance));
        }

        return new FilteredEngineItems(selected, nodes, hasMalformed, hasUnknownAdapter);
    }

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

    private static uint[] SortedNodes(HashSet<uint> nodes)
    {
        if (nodes.Count == 0)
        {
            return Array.Empty<uint>();
        }

        var ordered = nodes.ToArray();
        Array.Sort(ordered);
        return ordered;
    }

    private readonly record struct EngineItem(GpuEngineCounterItem Item, GpuEngineInstance Instance);

    private sealed record FilteredEngineItems(
        List<EngineItem> Selected,
        HashSet<uint> Nodes,
        bool HasMalformedInstance,
        bool HasUnknownAdapter);
}
