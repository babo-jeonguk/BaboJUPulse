using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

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
    public void UnattributableRowsFailClosedAndKeepTheNodesTheyWereSeenWith()
    {
        var malformed = GpuTestSupport.NamedEngine("not-a-gpu-engine", 50);
        var unknown = GpuTestSupport.Engine(9, 4, 0, "3D", 30, luid: GpuTestSupport.OtherHardwareLuid);
        var software = GpuTestSupport.Engine(9, 5, 0, "3D", 30, luid: GpuTestSupport.SoftwareLuid);
        GpuEngineCounterItem[] twoNodes =
        [
            GpuTestSupport.Engine(1, 7, 0, "3D", 25),
            GpuTestSupport.Engine(2, 2, 0, "3D", 25, GpuCounterItemStatus.InvalidData),
            GpuTestSupport.Engine(1, 7, 0, "3D", 25),
        ];

        AssertUnavailable(
            GpuUnavailableReason.MalformedInstance, [2U, 7U], [malformed, unknown, software, .. twoNodes]);
        AssertUnavailable(GpuUnavailableReason.UnknownAdapter, [2U, 7U], [unknown, software, .. twoNodes]);
        AssertUnavailable(GpuUnavailableReason.MappingUnavailable, [2U, 7U], [software, .. twoNodes]);
        AssertUnavailable(GpuUnavailableReason.NoEngineInstances, [], [software]);
        AssertUnavailable(GpuUnavailableReason.UnknownAdapter, [], [unknown]);
        AssertUnavailable(GpuUnavailableReason.MalformedInstance, [], [malformed]);
    }

    [Fact]
    public void RowValidationFailuresKeepTheirOrderAndTheSelectedNode()
    {
        var invalidStatus = GpuTestSupport.Engine(1, 3, 0, "3D", 25, GpuCounterItemStatus.InvalidData);
        var invalidValue = GpuTestSupport.Engine(2, 3, 1, "Copy", -1);
        GpuEngineCounterItem[] conflictingType =
        [
            GpuTestSupport.Engine(3, 3, 0, "3D", 25),
            GpuTestSupport.Engine(4, 3, 0, "Copy", 25),
        ];

        AssertUnavailable(GpuUnavailableReason.DuplicateInstance, [3U], [invalidStatus, invalidStatus]);
        AssertUnavailable(GpuUnavailableReason.InvalidStatus, [3U], [invalidValue, invalidStatus]);
        AssertUnavailable(GpuUnavailableReason.InvalidValue, [3U], [invalidValue, .. conflictingType]);
        AssertUnavailable(GpuUnavailableReason.ConflictingEngineType, [3U], [.. conflictingType, invalidValue]);
    }

    [Fact]
    public void EquallyBusyEnginesReportTheLowestEngineIndex()
    {
        var evaluation = Evaluate(
            GpuTestSupport.Engine(1, 0, 4, "Copy", 60),
            GpuTestSupport.Engine(1, 0, 2, "3D", 60));

        Assert.NotNull(evaluation.Aggregation);
        Assert.Equal(2U, evaluation.Aggregation.EngineIndex);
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

    private static void AssertUnavailable(
        GpuUnavailableReason reason,
        uint[] physicalNodes,
        GpuEngineCounterItem[] items)
    {
        var evaluation = Evaluate(items);

        Assert.Null(evaluation.Aggregation);
        Assert.Equal(reason, evaluation.Reason);
        Assert.Equal(physicalNodes, evaluation.PhysicalNodes);
    }

    private static GpuEngineEvaluation Evaluate(params GpuEngineCounterItem[] items) =>
        GpuEngineEvaluator.Evaluate(
            GpuTestSupport.Selection(),
            [GpuTestSupport.Hardware, GpuTestSupport.Software],
            GpuCounterRead.Available(items));
}
