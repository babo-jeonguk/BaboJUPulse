using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuEvaluatorSelectionTests
{
    [Fact]
    public void AnUnsupportedSelectionIsReportedBeforeTheReadOutcome()
    {
        AssertUnsupported(GpuAdapterSelection.NoHardwareAdapter(), GpuUnavailableReason.NoHardwareAdapter);
        AssertUnsupported(
            GpuAdapterSelection.MultipleHardwareAdapters(),
            GpuUnavailableReason.MultipleHardwareAdapters);
    }

    [Fact]
    public void TheAdapterListOnlyIdentifiesSoftwareRows()
    {
        var selection = GpuTestSupport.Selection();
        var engine = GpuCounterRead.Available([GpuTestSupport.Engine(1, 0, 0, "3D", 40)]);
        var memory = GpuCounterRead.Available([GpuTestSupport.Memory(100)]);

        Assert.Equal(40.0, GpuEngineEvaluator.Evaluate(selection, [], engine).Aggregation?.Percent);
        Assert.Equal(100UL, GpuMemoryEvaluator.Evaluate(selection, [], memory).UsedBytes);

        var softwareWithSelectedLuid = new GpuAdapterDescriptor(
            "Software", GpuTestSupport.HardwareLuid, 0, isSoftware: true);
        Assert.Equal(
            GpuUnavailableReason.NoEngineInstances,
            GpuEngineEvaluator.Evaluate(selection, [softwareWithSelectedLuid], engine).Reason);
        Assert.Equal(
            GpuUnavailableReason.NoMemoryInstance,
            GpuMemoryEvaluator.Evaluate(selection, [softwareWithSelectedLuid], memory).Reason);
    }

    private static void AssertUnsupported(GpuAdapterSelection selection, GpuUnavailableReason reason)
    {
        var engine = GpuEngineEvaluator.Evaluate(
            selection, [], GpuCounterRead.Baseline<GpuEngineCounterItem>());
        var memory = GpuMemoryEvaluator.Evaluate(
            selection, [], GpuCounterRead.CollectionFailed<GpuMemoryCounterItem>());

        Assert.Equal(reason, engine.Reason);
        Assert.False(engine.IsBaseline);
        Assert.Empty(engine.PhysicalNodes);
        Assert.Equal(reason, memory.Reason);
        Assert.Null(memory.UsedBytes);
        Assert.Empty(memory.PhysicalNodes);
    }
}
