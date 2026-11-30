using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuMemoryEvaluatorTests
{
    [Fact]
    public void ReturnsExactBytesForOneMatchingInstance()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Memory(unchecked((long)(1 * GpuTestSupport.Gibibyte + 123))));

        Assert.Equal(1 * GpuTestSupport.Gibibyte + 123, evaluation.UsedBytes);
        Assert.Null(evaluation.Reason);
        Assert.Equal([0U], evaluation.PhysicalNodes);
    }

    [Fact]
    public void ValidZeroIsAnAvailableZero()
    {
        var evaluation = Evaluate(GpuTestSupport.Memory(0));

        Assert.Equal(0UL, evaluation.UsedBytes);
        Assert.Null(evaluation.Reason);
    }

    [Fact]
    public void MissingInstanceIsUnavailable()
    {
        var evaluation = Evaluate();

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.NoMemoryInstance, evaluation.Reason);
    }

    [Fact]
    public void DuplicateMatchingInstancesAreAmbiguous()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Memory(100),
            GpuTestSupport.Memory(200));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.DuplicateInstance, evaluation.Reason);
    }

    [Fact]
    public void InvalidStatusMakesOnlyThatCounterUnavailable()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Memory(100, status: GpuCounterItemStatus.NoInstance));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.InvalidStatus, evaluation.Reason);
    }

    [Fact]
    public void NegativeSignedValueIsRejected()
    {
        var evaluation = Evaluate(GpuTestSupport.Memory(-1));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.InvalidValue, evaluation.Reason);
    }

    [Fact]
    public void SoftwareAdapterRowsAreIgnored()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Memory(100, luid: GpuTestSupport.SoftwareLuid),
            GpuTestSupport.Memory(200, luid: GpuTestSupport.HardwareLuid));

        Assert.Equal(200UL, evaluation.UsedBytes);
    }

    [Fact]
    public void UnknownAdapterRowsFailClosed()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Memory(100, luid: GpuTestSupport.OtherHardwareLuid));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.UnknownAdapter, evaluation.Reason);
    }

    [Fact]
    public void MalformedMemoryInstanceFailsClosed()
    {
        var evaluation = Evaluate(
            GpuTestSupport.NamedMemory("not-a-memory-instance", 100),
            GpuTestSupport.Memory(200));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.MalformedInstance, evaluation.Reason);
    }

    [Fact]
    public void MultiplePhysicalNodesAreRejected()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Memory(100, physicalNode: 0),
            GpuTestSupport.Memory(200, physicalNode: 1));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(GpuUnavailableReason.MappingUnavailable, evaluation.Reason);
        Assert.Equal([0U, 1U], evaluation.PhysicalNodes);
    }

    [Fact]
    public void CounterUnavailableAndCollectionFailedStayDistinct()
    {
        var unavailable = GpuMemoryEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.CounterUnavailable<GpuMemoryCounterItem>());
        var failed = GpuMemoryEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.CollectionFailed<GpuMemoryCounterItem>());

        Assert.Equal(GpuUnavailableReason.CounterUnavailable, unavailable.Reason);
        Assert.Equal(GpuUnavailableReason.QueryFailed, failed.Reason);
    }

    [Fact]
    public void UnsupportedAdapterSelectionIsExplicit()
    {
        var noAdapter = GpuMemoryEvaluator.Evaluate(
            GpuAdapterSelector.Select([]),
            [],
            GpuCounterRead.Available(Array.Empty<GpuMemoryCounterItem>()));
        var multipleAdapters = GpuMemoryEvaluator.Evaluate(
            GpuAdapterSelector.Select([GpuTestSupport.Hardware, GpuTestSupport.OtherHardware]),
            [GpuTestSupport.Hardware, GpuTestSupport.OtherHardware],
            GpuCounterRead.Available(Array.Empty<GpuMemoryCounterItem>()));

        Assert.Equal(GpuUnavailableReason.NoHardwareAdapter, noAdapter.Reason);
        Assert.Equal(GpuUnavailableReason.MultipleHardwareAdapters, multipleAdapters.Reason);
    }

    [Fact]
    public void DedicatedPercentageIsEligibleOnlyWithinKnownPositiveCapacity()
    {
        var zero = new GpuDedicatedMemorySample(0, 128 * GpuTestSupport.Mebibyte, GpuTestSupport.Time);
        var half = new GpuDedicatedMemorySample(64 * GpuTestSupport.Mebibyte, 128 * GpuTestSupport.Mebibyte, GpuTestSupport.Time);
        var full = new GpuDedicatedMemorySample(128 * GpuTestSupport.Mebibyte, 128 * GpuTestSupport.Mebibyte, GpuTestSupport.Time);
        var unknownCapacity = new GpuDedicatedMemorySample(0, 0, GpuTestSupport.Time);
        var aboveCapacity = new GpuDedicatedMemorySample(129 * GpuTestSupport.Mebibyte, 128 * GpuTestSupport.Mebibyte, GpuTestSupport.Time);

        Assert.Equal(0.0, zero.UsedPercent);
        Assert.Equal(50.0, half.UsedPercent);
        Assert.Equal(100.0, full.UsedPercent);
        Assert.Null(unknownCapacity.UsedPercent);
        Assert.Null(aboveCapacity.UsedPercent);
        Assert.Equal(129 * GpuTestSupport.Mebibyte, aboveCapacity.UsedBytes);
    }

    private static GpuMemoryEvaluation Evaluate(params GpuMemoryCounterItem[] items) =>
        GpuMemoryEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.Available(items));
}
