namespace BaboJUPulse.Core.Metrics;

/// <summary>
/// Pure adapter-memory validation. A valid counter contributes exactly one matching
/// instance for the selected adapter and node; its exact signed-to-unsigned value is
/// retained or rejected without clamping.
/// </summary>
public static class GpuMemoryEvaluator
{
    public static GpuMemoryEvaluation Evaluate(
        GpuAdapterSelection selection,
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        GpuCounterRead<GpuMemoryCounterItem> read)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(adapters);
        ArgumentNullException.ThrowIfNull(read);

        if (selection.Status == GpuAdapterSelectionStatus.NoHardwareAdapter)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.NoHardwareAdapter, Array.Empty<uint>());
        }

        if (selection.Status == GpuAdapterSelectionStatus.MultipleHardwareAdapters)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.MultipleHardwareAdapters, Array.Empty<uint>());
        }

        var adapter = selection.Adapter ??
            throw new InvalidOperationException("A selected GPU adapter must be present.");

        return read.Status switch
        {
            GpuCounterReadStatus.Available => EvaluateAvailable(adapter, adapters, read.Items),
            GpuCounterReadStatus.CollectionFailed => GpuMemoryEvaluation.Unavailable(
                GpuUnavailableReason.QueryFailed,
                Array.Empty<uint>()),
            GpuCounterReadStatus.CounterUnavailable or GpuCounterReadStatus.Baseline =>
                GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.CounterUnavailable, Array.Empty<uint>()),
            _ => throw new ArgumentOutOfRangeException(nameof(read), read.Status, "Unknown GPU counter read status."),
        };
    }

    private static GpuMemoryEvaluation EvaluateAvailable(
        GpuAdapterDescriptor adapter,
        IReadOnlyList<GpuAdapterDescriptor> adapters,
        IReadOnlyList<GpuMemoryCounterItem> items)
    {
        var softwareLuids = new HashSet<GpuLuid>();
        foreach (var descriptor in adapters)
        {
            if (descriptor.IsSoftware)
            {
                _ = softwareLuids.Add(descriptor.Luid);
            }
        }

        var selected = new List<(GpuMemoryCounterItem Item, GpuMemoryInstance Instance)>(items.Count);
        var nodes = new HashSet<uint>();
        var malformed = false;
        var unknownAdapter = false;

        foreach (var item in items)
        {
            if (!GpuMemoryInstanceParser.TryParse(item.InstanceName, out var instance))
            {
                malformed = true;
                continue;
            }

            if (softwareLuids.Contains(instance.Luid))
            {
                continue;
            }

            if (instance.Luid != adapter.Luid)
            {
                unknownAdapter = true;
                continue;
            }

            _ = nodes.Add(instance.PhysicalNode);
            selected.Add((item, instance));
        }

        var physicalNodes = SortedNodes(nodes);
        if (malformed)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.MalformedInstance, physicalNodes);
        }

        if (unknownAdapter)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.UnknownAdapter, physicalNodes);
        }

        if (selected.Count == 0)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.NoMemoryInstance, physicalNodes);
        }

        if (nodes.Count > 1)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.MappingUnavailable, physicalNodes);
        }

        if (selected.Count != 1)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.DuplicateInstance, physicalNodes);
        }

        var (counterItem, _) = selected[0];
        if (!counterItem.Status.IsValidValue())
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.InvalidStatus, physicalNodes);
        }

        if (counterItem.ValueBytes < 0)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.InvalidValue, physicalNodes);
        }

        return GpuMemoryEvaluation.Available((ulong)counterItem.ValueBytes, physicalNodes);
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
}
