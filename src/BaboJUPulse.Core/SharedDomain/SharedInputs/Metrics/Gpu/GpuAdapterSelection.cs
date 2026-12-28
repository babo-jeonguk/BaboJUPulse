namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

public enum GpuAdapterSelectionStatus
{
    Selected,
    NoHardwareAdapter,
    MultipleHardwareAdapters,
}

/// <summary>
/// Chooses the one non-software adapter the initial GPU contract supports. A missing
/// or multiple hardware adapter is an explicit unsupported outcome; there is no
/// guessed default and no cross-adapter aggregation.
/// </summary>
public sealed record GpuAdapterSelection
{
    private GpuAdapterSelection(GpuAdapterSelectionStatus status, GpuAdapterDescriptor? adapter)
    {
        Status = status;
        Adapter = adapter;
    }

    public GpuAdapterSelectionStatus Status { get; }

    public GpuAdapterDescriptor? Adapter { get; }

    internal GpuUnavailableReason? UnavailableReason => Status switch
    {
        GpuAdapterSelectionStatus.Selected => null,
        GpuAdapterSelectionStatus.NoHardwareAdapter => GpuUnavailableReason.NoHardwareAdapter,
        GpuAdapterSelectionStatus.MultipleHardwareAdapters => GpuUnavailableReason.MultipleHardwareAdapters,
        _ => throw new InvalidOperationException("Unknown GPU adapter selection status."),
    };

    public static GpuAdapterSelection Selected(GpuAdapterDescriptor adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        if (adapter.IsSoftware)
        {
            throw new ArgumentException("A software adapter cannot be selected as a hardware GPU.", nameof(adapter));
        }

        return new GpuAdapterSelection(GpuAdapterSelectionStatus.Selected, adapter);
    }

    public static GpuAdapterSelection NoHardwareAdapter() =>
        new(GpuAdapterSelectionStatus.NoHardwareAdapter, null);

    public static GpuAdapterSelection MultipleHardwareAdapters() =>
        new(GpuAdapterSelectionStatus.MultipleHardwareAdapters, null);
}

public static class GpuAdapterSelector
{
    public static GpuAdapterSelection Select(IReadOnlyList<GpuAdapterDescriptor> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);

        GpuAdapterDescriptor? selected = null;
        foreach (var adapter in adapters)
        {
            if (adapter.IsSoftware)
            {
                continue;
            }

            if (selected is not null)
            {
                return GpuAdapterSelection.MultipleHardwareAdapters();
            }

            selected = adapter;
        }

        return selected is null
            ? GpuAdapterSelection.NoHardwareAdapter()
            : GpuAdapterSelection.Selected(selected);
    }
}
