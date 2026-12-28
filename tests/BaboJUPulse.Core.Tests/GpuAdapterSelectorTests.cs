using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuAdapterSelectorTests
{
    [Fact]
    public void SelectsExactlyOneHardwareAdapterAndIgnoresSoftware()
    {
        var selection = GpuAdapterSelector.Select([GpuTestSupport.Software, GpuTestSupport.Hardware]);

        Assert.Equal(GpuAdapterSelectionStatus.Selected, selection.Status);
        Assert.Same(GpuTestSupport.Hardware, selection.Adapter);
    }

    [Fact]
    public void NoAdapterIsExplicitlyUnsupported()
    {
        var selection = GpuAdapterSelector.Select([]);

        Assert.Equal(GpuAdapterSelectionStatus.NoHardwareAdapter, selection.Status);
        Assert.Null(selection.Adapter);
    }

    [Fact]
    public void SoftwareOnlyIsNoHardwareAdapter()
    {
        var selection = GpuAdapterSelector.Select([GpuTestSupport.Software]);

        Assert.Equal(GpuAdapterSelectionStatus.NoHardwareAdapter, selection.Status);
        Assert.Null(selection.Adapter);
    }

    [Fact]
    public void MultipleHardwareAdaptersAreNeverMergedOrDefaulted()
    {
        var duplicateDescription = new GpuAdapterDescriptor(
            GpuTestSupport.Hardware.Description,
            GpuTestSupport.OtherHardwareLuid,
            GpuTestSupport.OtherHardware.DedicatedVideoMemoryBytes,
            isSoftware: false);

        var selection = GpuAdapterSelector.Select(
            [GpuTestSupport.Hardware, duplicateDescription, GpuTestSupport.Software]);

        Assert.Equal(GpuAdapterSelectionStatus.MultipleHardwareAdapters, selection.Status);
        Assert.Null(selection.Adapter);
    }

    [Fact]
    public void SoftwareAdapterCannotBeSelectedAsHardware()
    {
        Assert.Throws<ArgumentException>(() => GpuAdapterSelection.Selected(GpuTestSupport.Software));
    }
}
