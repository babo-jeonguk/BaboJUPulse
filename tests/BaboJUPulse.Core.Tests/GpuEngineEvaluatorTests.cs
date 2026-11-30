using BaboJUPulse.Core.Metrics;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuEngineEvaluatorTests
{
    [Fact]
    public void SameEngineProcessesAreSummedWithoutUsingMaximumProcess()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 40),
            GpuTestSupport.Engine(2, 0, 0, "3D", 35),
            GpuTestSupport.Engine(3, 0, 0, "3D", 10));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(85.0, evaluation.Aggregation.Percent, 10);
        Assert.False(evaluation.Aggregation.IsSaturated);
    }

    [Fact]
    public void DistinctEnginesUseBusiestEngineInsteadOfSummingThem()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 80),
            GpuTestSupport.Engine(1, 0, 1, "Copy", 100),
            GpuTestSupport.Engine(1, 0, 2, "VideoDecode", 30));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(100.0, evaluation.Aggregation.Percent, 10);
        Assert.Equal(1U, evaluation.Aggregation.EngineIndex);
    }

    [Fact]
    public void SameEngineTypeOnDifferentEnginesIsNotSummed()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 60),
            GpuTestSupport.Engine(2, 0, 1, "3D", 70));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(70.0, evaluation.Aggregation.Percent, 10);
    }

    [Fact]
    public void RecognizedSoftwareAdapterRowsAreIgnored()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 25, luid: GpuTestSupport.HardwareLuid),
            GpuTestSupport.Engine(2, 0, 0, "3D", 90, luid: GpuTestSupport.SoftwareLuid));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(25.0, evaluation.Aggregation.Percent, 10);
        Assert.Equal([0U], evaluation.PhysicalNodes);
    }

    [Fact]
    public void UnknownAdapterRowsFailClosedInsteadOfBeingIgnored()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 25),
            GpuTestSupport.Engine(2, 0, 0, "3D", 30, luid: GpuTestSupport.OtherHardwareLuid));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.UnknownAdapter, evaluation.Reason);
    }

    [Fact]
    public void InvalidPerItemStatusMakesUtilizationUnavailable()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 25, GpuCounterItemStatus.InvalidData));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.InvalidStatus, evaluation.Reason);
    }

    [Fact]
    public void MissingPerItemStatusMakesUtilizationUnavailable()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 25, GpuCounterItemStatus.NoInstance));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.InvalidStatus, evaluation.Reason);
    }

    [Fact]
    public void NoEngineInstancesIsUnavailableRatherThanZero()
    {
        var evaluation = Evaluate();

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.NoEngineInstances, evaluation.Reason);
        Assert.Empty(evaluation.PhysicalNodes);
    }

    [Fact]
    public void MalformedInstanceNameMakesUtilizationUnavailable()
    {
        var evaluation = Evaluate(
            GpuTestSupport.NamedEngine("not-a-gpu-engine", 50),
            GpuTestSupport.Engine(1, 0, 0, "3D", 25));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.MalformedInstance, evaluation.Reason);
    }

    [Fact]
    public void DuplicateInstanceNameMakesUtilizationUnavailable()
    {
        var item = GpuTestSupport.Engine(1, 0, 0, "3D", 25);
        var evaluation = Evaluate(item, item);

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.DuplicateInstance, evaluation.Reason);
    }

    [Fact]
    public void DuplicateSemanticIdentityWithDifferentNameMakesUtilizationUnavailable()
    {
        var first = GpuTestSupport.Engine(1, 0, 0, "3D", 25);
        var secondName = first.InstanceName.Replace("engtype_3D", "engtype_3D2", StringComparison.Ordinal);
        var second = GpuTestSupport.NamedEngine(secondName, 25);

        var evaluation = Evaluate(first, second);

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.DuplicateInstance, evaluation.Reason);
    }

    [Fact]
    public void ConflictingEngineTypesForOnePhysicalEngineAreRejected()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 25),
            GpuTestSupport.Engine(2, 0, 0, "Copy", 25));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.ConflictingEngineType, evaluation.Reason);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(102.1)]
    public void InvalidItemValuesAreRejected(double value)
    {
        var evaluation = Evaluate(GpuTestSupport.Engine(1, 0, 0, "3D", value));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.InvalidValue, evaluation.Reason);
    }

    [Fact]
    public void ImplausibleEngineSumIsRejected()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 70),
            GpuTestSupport.Engine(2, 0, 0, "3D", 60));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.EngineOutOfRange, evaluation.Reason);
    }

    [Theory]
    [InlineData(100.0, false)]
    [InlineData(101.83, true)]
    [InlineData(102.0, true)]
    public void AcceptedSaturationBoundariesAreRetained(double percent, bool saturated)
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", percent / 2),
            GpuTestSupport.Engine(2, 0, 0, "3D", percent / 2));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(percent, evaluation.Aggregation.Percent, 10);
        Assert.Equal(saturated, evaluation.Aggregation.IsSaturated);
    }

    [Fact]
    public void ValidZeroIsAnAvailableZero()
    {
        var evaluation = Evaluate(GpuTestSupport.Engine(1, 0, 0, "3D", 0));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(0.0, evaluation.Aggregation.Percent, 10);
        Assert.False(evaluation.Aggregation.IsSaturated);
    }

    [Fact]
    public void FirstRateCollectionIsABaselineNotZero()
    {
        var evaluation = GpuEngineEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.Baseline<GpuEngineCounterItem>());

        Assert.Null(evaluation.Aggregation);
        Assert.True(evaluation.IsBaseline);
        Assert.Null(evaluation.Reason);
    }

    [Fact]
    public void MultiplePhysicalNodesAreRejected()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 0, "3D", 30),
            GpuTestSupport.Engine(2, 1, 0, "3D", 30));

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(GpuUnavailableReason.MappingUnavailable, evaluation.Reason);
        Assert.Equal([0U, 1U], evaluation.PhysicalNodes);
    }

    [Fact]
    public void CounterUnavailableAndCollectionFailedStayDistinct()
    {
        var unavailable = GpuEngineEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.CounterUnavailable<GpuEngineCounterItem>());
        var failed = GpuEngineEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.CollectionFailed<GpuEngineCounterItem>());

        Assert.Equal(GpuUnavailableReason.CounterUnavailable, unavailable.Reason);
        Assert.Equal(GpuUnavailableReason.QueryFailed, failed.Reason);
    }

    [Fact]
    public void UnsupportedAdapterSelectionIsExplicit()
    {
        var noAdapter = GpuEngineEvaluator.Evaluate(
            GpuAdapterSelector.Select([]),
            [],
            GpuCounterRead.Available(Array.Empty<GpuEngineCounterItem>()));
        var multipleAdapters = GpuEngineEvaluator.Evaluate(
            GpuAdapterSelector.Select([GpuTestSupport.Hardware, GpuTestSupport.OtherHardware]),
            [GpuTestSupport.Hardware, GpuTestSupport.OtherHardware],
            GpuCounterRead.Available(Array.Empty<GpuEngineCounterItem>()));

        Assert.Equal(GpuUnavailableReason.NoHardwareAdapter, noAdapter.Reason);
        Assert.Equal(GpuUnavailableReason.MultipleHardwareAdapters, multipleAdapters.Reason);
    }

    private static GpuEngineEvaluation Evaluate(params GpuEngineCounterItem[] items) =>
        GpuEngineEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.Available(items));
}
