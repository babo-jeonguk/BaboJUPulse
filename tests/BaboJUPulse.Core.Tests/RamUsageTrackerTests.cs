using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;

namespace BaboJUPulse.Core.Tests;

public sealed class RamUsageTrackerTests
{
    private const ulong Gibibyte = 1024UL * 1024 * 1024;
    private static readonly DateTimeOffset Time = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StoresExactUsedAndTotalBytesWithPercentage()
    {
        var tracker = new RamUsageTracker();

        var reading = tracker.Observe(Success(16 * Gibibyte, 4 * Gibibyte));

        Assert.Equal(RamUsageAvailability.Available, reading.Availability);
        Assert.NotNull(reading.Current);
        Assert.Equal(12 * Gibibyte, reading.Current.UsedBytes);
        Assert.Equal(16 * Gibibyte, reading.Current.TotalBytes);
        Assert.Equal(75.0, reading.Current.UsedPercent, 10);
        Assert.Equal(Time, reading.Current.ObservedAt);
    }

    [Fact]
    public void FullyAvailableMemoryIsAnAvailableZero()
    {
        var tracker = new RamUsageTracker();

        var reading = tracker.Observe(Success(8 * Gibibyte, 8 * Gibibyte));

        Assert.Equal(RamUsageAvailability.Available, reading.Availability);
        Assert.NotNull(reading.Current);
        Assert.Equal(0UL, reading.Current.UsedBytes);
        Assert.Equal(0.0, reading.Current.UsedPercent, 10);
    }

    [Fact]
    public void ZeroTotalIsRejected()
    {
        var tracker = new RamUsageTracker();

        var reading = tracker.Observe(Success(0, 0));

        Assert.Equal(RamUsageAvailability.Failed, reading.Availability);
        Assert.Null(reading.Current);
        Assert.Null(reading.Retained);
    }

    [Fact]
    public void AvailableGreaterThanTotalIsRejected()
    {
        var tracker = new RamUsageTracker();

        var reading = tracker.Observe(Success(4 * Gibibyte, 5 * Gibibyte));

        Assert.Equal(RamUsageAvailability.Failed, reading.Availability);
        Assert.Null(reading.Current);
    }

    [Fact]
    public void FailedReadRetainsLastSampleWithOriginalObservationTime()
    {
        var tracker = new RamUsageTracker();
        var available = tracker.Observe(Success(16 * Gibibyte, 4 * Gibibyte));

        var failed = tracker.Observe(MemoryStatusReadResult.Failed());

        Assert.Equal(RamUsageAvailability.Available, available.Availability);
        Assert.NotNull(available.Current);
        Assert.Equal(RamUsageAvailability.Failed, failed.Availability);
        Assert.Null(failed.Current);
        Assert.Same(available.Current, failed.Retained);
        Assert.True(failed.IsStale);
        Assert.Equal(Time, failed.Retained?.ObservedAt);
    }

    [Fact]
    public void InvalidDataAfterSuccessDoesNotReplaceTheRetainedSample()
    {
        var tracker = new RamUsageTracker();
        var available = tracker.Observe(Success(16 * Gibibyte, 4 * Gibibyte));

        var invalid = tracker.Observe(Success(0, 0));

        Assert.NotNull(available.Current);
        Assert.Equal(RamUsageAvailability.Failed, invalid.Availability);
        Assert.Same(available.Current, invalid.Retained);
        Assert.Equal(Time, invalid.Retained?.ObservedAt);
    }

    private static MemoryStatusReadResult Success(ulong totalBytes, ulong availableBytes) =>
        MemoryStatusReadResult.Success(new MemoryStatus(totalBytes, availableBytes, Time));
}
