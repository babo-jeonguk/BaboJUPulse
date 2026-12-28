using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

namespace BaboJUPulse.Core.Tests;

public sealed class CpuUtilizationTrackerTests
{
    private static readonly DateTimeOffset BaselineTime = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FirstSuccessfulReadingEstablishesBaselineWithoutProducingZero()
    {
        var tracker = new CpuUtilizationTracker();

        var reading = tracker.Observe(Success(Times(100, 200, 100)));

        Assert.Equal(CpuUtilizationAvailability.WarmingUp, reading.Availability);
        Assert.Null(reading.Current);
        Assert.Null(reading.Retained);
        Assert.False(reading.IsStale);
    }

    [Fact]
    public void NormalDeltaUsesKernelPlusUserDenominator()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));

        var reading = tracker.Observe(Success(Times(150, 250, 150, 1)));

        Assert.Equal(CpuUtilizationAvailability.Available, reading.Availability);
        Assert.NotNull(reading.Current);
        Assert.Equal(50.0, reading.Current.Percent, 10);
        Assert.Equal(BaselineTime.AddSeconds(1), reading.Current.ObservedAt);
        Assert.Null(reading.Retained);
        Assert.False(reading.IsStale);
    }

    [Fact]
    public void FullyIdleIntervalIsAnAvailableZero()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));

        var reading = tracker.Observe(Success(Times(200, 250, 150, 1)));

        Assert.Equal(CpuUtilizationAvailability.Available, reading.Availability);
        Assert.NotNull(reading.Current);
        Assert.Equal(0.0, reading.Current.Percent, 10);
    }

    [Fact]
    public void FullyBusyIntervalIsAnAvailableHundred()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));

        var reading = tracker.Observe(Success(Times(100, 250, 150, 1)));

        Assert.Equal(CpuUtilizationAvailability.Available, reading.Availability);
        Assert.NotNull(reading.Current);
        Assert.Equal(100.0, reading.Current.Percent, 10);
    }

    [Fact]
    public void NegativeComponentDeltaInvalidatesBaselineAndRecovers()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));

        var invalid = tracker.Observe(Success(Times(90, 250, 150, 1)));
        var recoveredBaseline = tracker.Observe(Success(Times(120, 260, 160, 2)));
        var recovered = tracker.Observe(Success(Times(170, 310, 210, 3)));

        Assert.Equal(CpuUtilizationAvailability.Failed, invalid.Availability);
        Assert.Null(invalid.Current);
        Assert.Equal(CpuUtilizationAvailability.WarmingUp, recoveredBaseline.Availability);
        Assert.Equal(CpuUtilizationAvailability.Available, recovered.Availability);
        Assert.NotNull(recovered.Current);
        Assert.Equal(50.0, recovered.Current.Percent, 10);
    }

    [Fact]
    public void NonpositiveTotalDeltaIsRejectedAndRecovers()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));

        var invalid = tracker.Observe(Success(Times(100, 200, 100, 1)));
        var recoveredBaseline = tracker.Observe(Success(Times(110, 210, 110, 2)));
        var recovered = tracker.Observe(Success(Times(160, 260, 160, 3)));

        Assert.Equal(CpuUtilizationAvailability.Failed, invalid.Availability);
        Assert.Equal(CpuUtilizationAvailability.WarmingUp, recoveredBaseline.Availability);
        Assert.Equal(CpuUtilizationAvailability.Available, recovered.Availability);
    }

    [Fact]
    public void IdleGreaterThanTotalIsRejected()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(0, 0, 0)));

        var reading = tracker.Observe(Success(Times(101, 50, 50, 1)));

        Assert.Equal(CpuUtilizationAvailability.Failed, reading.Availability);
        Assert.Null(reading.Current);
    }

    [Fact]
    public void OverflowingKernelAndUserDeltaIsRejected()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(0, 0, 0)));

        var reading = tracker.Observe(Success(Times(0, ulong.MaxValue, 1, 1)));

        Assert.Equal(CpuUtilizationAvailability.Failed, reading.Availability);
        Assert.Null(reading.Current);
    }

    [Fact]
    public void TemporaryFailureKeepsBaselineAndRetainsStaleSampleWithOriginalTime()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));
        var available = tracker.Observe(Success(Times(150, 250, 150, 1)));

        var failed = tracker.Observe(CpuTimesReadResult.Failed());
        var recovered = tracker.Observe(Success(Times(200, 300, 200, 3)));

        Assert.Equal(CpuUtilizationAvailability.Available, available.Availability);
        Assert.NotNull(available.Current);
        Assert.Equal(CpuUtilizationAvailability.Failed, failed.Availability);
        Assert.Null(failed.Current);
        Assert.Same(available.Current, failed.Retained);
        Assert.True(failed.IsStale);
        Assert.Equal(BaselineTime.AddSeconds(1), failed.Retained?.ObservedAt);
        Assert.Equal(CpuUtilizationAvailability.Available, recovered.Availability);
        Assert.NotNull(recovered.Current);
        Assert.Equal(50.0, recovered.Current.Percent, 10);
    }

    [Fact]
    public void UnsupportedCoverageIsExplicitAndRetainsLastSample()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));
        var available = tracker.Observe(Success(Times(150, 250, 150, 1)));

        var unsupported = tracker.Observe(CpuTimesReadResult.Unsupported());

        Assert.Equal(CpuUtilizationAvailability.UnsupportedAggregateCoverage, unsupported.Availability);
        Assert.Null(unsupported.Current);
        Assert.Same(available.Current, unsupported.Retained);
        Assert.True(unsupported.IsStale);
    }

    [Fact]
    public void FailureBeforeAnySuccessfulReadingDoesNotCreateBaseline()
    {
        var tracker = new CpuUtilizationTracker();

        var failed = tracker.Observe(CpuTimesReadResult.Failed());
        var baseline = tracker.Observe(Success(Times(100, 200, 100, 1)));
        var available = tracker.Observe(Success(Times(150, 250, 150, 2)));

        Assert.Equal(CpuUtilizationAvailability.Failed, failed.Availability);
        Assert.Null(failed.Retained);
        Assert.Equal(CpuUtilizationAvailability.WarmingUp, baseline.Availability);
        Assert.Equal(CpuUtilizationAvailability.Available, available.Availability);
    }

    [Fact]
    public void ResetWarmUpRetainsThePreviousSampleAsStale()
    {
        var tracker = new CpuUtilizationTracker();
        tracker.Observe(Success(Times(100, 200, 100)));
        var available = tracker.Observe(Success(Times(150, 250, 150, 1)));

        var invalid = tracker.Observe(Success(Times(0, 0, 0, 2)));
        var warmUp = tracker.Observe(Success(Times(10, 20, 10, 3)));

        Assert.Equal(CpuUtilizationAvailability.Failed, invalid.Availability);
        Assert.NotNull(available.Current);
        Assert.Same(available.Current, invalid.Retained);
        Assert.Equal(CpuUtilizationAvailability.WarmingUp, warmUp.Availability);
        Assert.Same(available.Current, warmUp.Retained);
        Assert.True(warmUp.IsStale);
        Assert.Equal(BaselineTime.AddSeconds(1), warmUp.Retained?.ObservedAt);
    }

    private static CpuTimesReadResult Success(CpuTimes times) => CpuTimesReadResult.Success(times);

    private static CpuTimes Times(ulong idle, ulong kernel, ulong user, int seconds = 0) =>
        new(idle, kernel, user, BaselineTime.AddSeconds(seconds));
}
