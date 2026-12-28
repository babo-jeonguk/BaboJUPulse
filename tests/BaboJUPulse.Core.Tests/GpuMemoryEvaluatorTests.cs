using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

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
    public void UnusableRowsAreRejectedAndKeepTheNodesTheyWereSeenWith()
    {
        var malformed = GpuTestSupport.NamedMemory("not-a-memory-instance", 100);
        var unknown = GpuTestSupport.Memory(100, physicalNode: 4, luid: GpuTestSupport.OtherHardwareLuid);
        var invalidStatus = GpuTestSupport.Memory(-1, physicalNode: 7, GpuCounterItemStatus.InvalidData);
        var otherNode = GpuTestSupport.Memory(100, physicalNode: 2);

        AssertUnavailable(
            GpuUnavailableReason.MalformedInstance, [2U, 7U], [malformed, unknown, invalidStatus, otherNode]);
        AssertUnavailable(GpuUnavailableReason.UnknownAdapter, [], [unknown]);
        AssertUnavailable(GpuUnavailableReason.MappingUnavailable, [2U, 7U], [invalidStatus, otherNode]);
        AssertUnavailable(GpuUnavailableReason.DuplicateInstance, [7U], [invalidStatus, invalidStatus]);
        AssertUnavailable(GpuUnavailableReason.InvalidStatus, [7U], [invalidStatus]);
    }

    [Theory]
    [InlineData(GpuCounterReadStatus.Baseline, GpuUnavailableReason.CounterUnavailable)]
    [InlineData(GpuCounterReadStatus.CounterUnavailable, GpuUnavailableReason.CounterUnavailable)]
    [InlineData(GpuCounterReadStatus.CollectionFailed, GpuUnavailableReason.QueryFailed)]
    public void ReadsWithoutRowsAreUnavailableWithTheirOwnReason(
        GpuCounterReadStatus status,
        GpuUnavailableReason reason)
    {
        var evaluation = GpuMemoryEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuTestSupport.Read<GpuMemoryCounterItem>(status, []));

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(reason, evaluation.Reason);
        Assert.Empty(evaluation.PhysicalNodes);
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

    private static void AssertUnavailable(
        GpuUnavailableReason reason,
        uint[] physicalNodes,
        GpuMemoryCounterItem[] items)
    {
        var evaluation = Evaluate(items);

        Assert.Null(evaluation.UsedBytes);
        Assert.Equal(reason, evaluation.Reason);
        Assert.Equal(physicalNodes, evaluation.PhysicalNodes);
    }

    private static GpuMemoryEvaluation Evaluate(params GpuMemoryCounterItem[] items) =>
        GpuMemoryEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.Available(items));
}
