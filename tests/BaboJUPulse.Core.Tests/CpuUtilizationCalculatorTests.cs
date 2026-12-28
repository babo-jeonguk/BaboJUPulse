using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

namespace BaboJUPulse.Core.Tests;

public sealed class CpuUtilizationCalculatorTests
{
    private static readonly DateTimeOffset Time = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CalculatesBusyTimeFromKernelAndUserDeltas()
    {
        var previous = new CpuTimes(1_000, 2_000, 1_000, Time);
        var current = new CpuTimes(1_500, 2_400, 1_600, Time.AddSeconds(1));

        var valid = CpuUtilizationCalculator.TryCalculate(previous, current, out var percent);

        Assert.True(valid);
        Assert.Equal(50.0, percent, 10);
    }

    [Fact]
    public void RejectsNegativeDeltas()
    {
        var previous = new CpuTimes(1_000, 2_000, 1_000, Time);
        var current = new CpuTimes(1_000, 1_900, 1_000, Time.AddSeconds(1));

        Assert.False(CpuUtilizationCalculator.TryCalculate(previous, current, out var percent));
        Assert.Equal(0.0, percent);
    }

    [Fact]
    public void RejectsNonpositiveTotal()
    {
        var previous = new CpuTimes(1_000, 2_000, 1_000, Time);
        var current = new CpuTimes(1_000, 2_000, 1_000, Time.AddSeconds(1));

        Assert.False(CpuUtilizationCalculator.TryCalculate(previous, current, out _));
    }

    [Fact]
    public void RejectsIdleGreaterThanTotal()
    {
        var previous = new CpuTimes(0, 0, 0, Time);
        var current = new CpuTimes(101, 100, 0, Time.AddSeconds(1));

        Assert.False(CpuUtilizationCalculator.TryCalculate(previous, current, out _));
    }

    [Fact]
    public void RejectsOverflowingDelta()
    {
        var previous = new CpuTimes(0, 0, 0, Time);
        var current = new CpuTimes(0, ulong.MaxValue, 1, Time.AddSeconds(1));

        Assert.False(CpuUtilizationCalculator.TryCalculate(previous, current, out _));
    }
}
