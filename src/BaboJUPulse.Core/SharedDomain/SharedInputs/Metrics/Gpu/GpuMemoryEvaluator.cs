namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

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

        if (selection.UnavailableReason is { } reason)
        {
            return GpuMemoryEvaluation.Unavailable(reason, Array.Empty<uint>());
        }

        var adapter = selection.Adapter ??
            throw new InvalidOperationException("A selected GPU adapter must be present.");

        return EvaluateSelected(new GpuCounterAttribution(adapter.Luid, adapters), read);
    }

    internal static GpuMemoryEvaluation EvaluateSelected(
        GpuCounterAttribution attribution,
        GpuCounterRead<GpuMemoryCounterItem> read)
    {
        ArgumentNullException.ThrowIfNull(attribution);
        ArgumentNullException.ThrowIfNull(read);

        return read.Status switch
        {
            GpuCounterReadStatus.Available => EvaluateAvailable(attribution, read.Items),
            GpuCounterReadStatus.CollectionFailed => GpuMemoryEvaluation.Unavailable(
                GpuUnavailableReason.QueryFailed,
                Array.Empty<uint>()),
            GpuCounterReadStatus.CounterUnavailable or GpuCounterReadStatus.Baseline =>
                GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.CounterUnavailable, Array.Empty<uint>()),
            _ => throw new ArgumentOutOfRangeException(nameof(read), read.Status, "Unknown GPU counter read status."),
        };
    }

    private static GpuMemoryEvaluation EvaluateAvailable(
        GpuCounterAttribution attribution,
        IReadOnlyList<GpuMemoryCounterItem> items)
    {
        var (reason, selected, physicalNodes) = attribution.Attribute(
            items,
            TryParse,
            GpuUnavailableReason.NoMemoryInstance);
        if (reason is not null)
        {
            return GpuMemoryEvaluation.Unavailable(reason.Value, physicalNodes);
        }

        if (selected.Count != 1)
        {
            return GpuMemoryEvaluation.Unavailable(GpuUnavailableReason.DuplicateInstance, physicalNodes);
        }

        var counterItem = selected[0];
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

    private static (GpuLuid Luid, uint PhysicalNode, GpuMemoryCounterItem Row)? TryParse(GpuMemoryCounterItem item) =>
        GpuMemoryInstanceParser.TryParse(item.InstanceName, out var instance)
            ? (instance.Luid, instance.PhysicalNode, item)
            : null;
}
