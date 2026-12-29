namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// The physical nodes of selected rows are reported even for a rejected counter, so that the tracker
/// notices a changed mapping before it publishes the other counters.
/// </summary>
internal sealed class GpuCounterAttribution
{
    private readonly GpuLuid _selectedLuid;
    private readonly IReadOnlyList<GpuAdapterDescriptor> _adapters;
    private HashSet<GpuLuid>? _softwareLuids;

    internal GpuCounterAttribution(GpuLuid selectedLuid, IReadOnlyList<GpuAdapterDescriptor> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        _selectedLuid = selectedLuid;
        _adapters = adapters;
    }

    /// <summary>
    /// The rows keep the input order. The physical nodes are distinct and ascending, also with a
    /// reason.
    /// </summary>
    internal (GpuUnavailableReason? Reason, IReadOnlyList<TRow> Rows, IReadOnlyList<uint> PhysicalNodes)
        Attribute<TItem, TRow>(
            IReadOnlyList<TItem> items,
            Func<TItem, (GpuLuid Luid, uint PhysicalNode, TRow Row)?> tryParse,
            GpuUnavailableReason missingReason)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(tryParse);

        var softwareLuids = _softwareLuids ??= IndexSoftwareLuids(_adapters);
        var rows = new List<TRow>(items.Count);
        var nodes = new HashSet<uint>();
        var hasMalformed = false;
        var hasUnknownAdapter = false;

        foreach (var item in items)
        {
            if (tryParse(item) is not { } parsed)
            {
                hasMalformed = true;
                continue;
            }

            if (softwareLuids.Contains(parsed.Luid))
            {
                continue;
            }

            if (parsed.Luid != _selectedLuid)
            {
                hasUnknownAdapter = true;
                continue;
            }

            _ = nodes.Add(parsed.PhysicalNode);
            rows.Add(parsed.Row);
        }

        GpuUnavailableReason? reason =
            hasMalformed ? GpuUnavailableReason.MalformedInstance :
            hasUnknownAdapter ? GpuUnavailableReason.UnknownAdapter :
            rows.Count == 0 ? missingReason :
            nodes.Count > 1 ? GpuUnavailableReason.MappingUnavailable :
            null;
        return (reason, reason is null ? rows : Array.Empty<TRow>(), SortedNodes(nodes));
    }

    private static HashSet<GpuLuid> IndexSoftwareLuids(IReadOnlyList<GpuAdapterDescriptor> adapters)
    {
        var softwareLuids = new HashSet<GpuLuid>();
        foreach (var descriptor in adapters)
        {
            if (descriptor.IsSoftware)
            {
                _ = softwareLuids.Add(descriptor.Luid);
            }
        }

        return softwareLuids;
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
