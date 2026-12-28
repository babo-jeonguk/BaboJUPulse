namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Decides which rows of one acquisition's counters belong to the selected GPU. Rows of
/// recognized software adapters are ignored; a malformed name, an unknown adapter, no
/// matching row, or more than one physical node rejects that counter only. The physical
/// nodes seen on selected rows are reported even for a rejected counter, because the
/// tracker must notice a changed mapping before it publishes the other counters.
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
    /// Returns the selected rows in input order, or a reason and no rows. The physical
    /// nodes are distinct and ascending in both cases.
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
