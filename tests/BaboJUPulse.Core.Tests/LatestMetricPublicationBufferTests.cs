using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class LatestMetricPublicationBufferTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DelayedDrainArmsOnceAndDeliversLatestValueForEachMetric()
    {
        var buffer = new LatestMetricPublicationBuffer();

        Assert.True(buffer.PublishCpu(Cpu(10)));
        Assert.False(buffer.PublishCpu(Cpu(20)));
        Assert.False(buffer.PublishRam(Ram(4)));
        Assert.False(buffer.PublishCpu(Cpu(30)));

        var batch = buffer.Drain();

        Assert.Equal(30, Percent(batch));
        Assert.Equal(4UL, UsedGib(batch));
        Assert.True(buffer.PublishRam(Ram(5)));
        Assert.False(buffer.PublishCpu(Cpu(40)));
        Assert.False(buffer.PublishCpu(Cpu(50)));

        var next = buffer.Drain();
        Assert.Equal(50, Percent(next));
        Assert.Equal(5UL, UsedGib(next));
    }

    [Fact]
    public void DrainRearmsExactlyOneNewDrain()
    {
        var buffer = new LatestMetricPublicationBuffer();
        Assert.True(buffer.PublishCpu(Cpu(10)));
        _ = buffer.Drain();

        Assert.True(buffer.PublishCpu(Cpu(20)));
        Assert.False(buffer.PublishRam(Ram(4)));
        Assert.False(buffer.PublishCpu(Cpu(30)));

        var batch = buffer.Drain();
        Assert.Equal(30, Percent(batch));
        Assert.Equal(4UL, UsedGib(batch));
    }

    [Fact]
    public void EmptyDrainDoesNotRequireOrLoseAnotherPublication()
    {
        var buffer = new LatestMetricPublicationBuffer();
        Assert.True(buffer.Drain().IsEmpty);
        Assert.True(buffer.PublishRam(Ram(4)));

        var batch = buffer.Drain();
        Assert.Null(batch.Cpu);
        Assert.Equal(4UL, UsedGib(batch));
    }

    [Fact]
    public void StopSuppressesQueuedAndLaterPublications()
    {
        var buffer = new LatestMetricPublicationBuffer();
        Assert.True(buffer.PublishCpu(Cpu(10)));
        Assert.False(buffer.PublishRam(Ram(4)));

        buffer.Stop();

        Assert.False(buffer.PublishCpu(Cpu(20)));
        Assert.False(buffer.PublishRam(Ram(5)));
        Assert.True(buffer.Drain().IsEmpty);
    }

    private static CpuUtilizationReading Cpu(double percent) =>
        CpuUtilizationReading.Available(new CpuUtilizationSample(percent, Start));

    private static RamUsageReading Ram(ulong usedGib) =>
        RamUsageReading.Available(new RamUsageSample(
            usedGib * 1024UL * 1024 * 1024,
            16UL * 1024 * 1024 * 1024,
            Start));

    private static double? Percent(LatestMetricPublications publications) =>
        publications.Cpu?.Current?.Percent;

    private static ulong? UsedGib(LatestMetricPublications publications) =>
        publications.Ram?.Current?.UsedBytes / (1024UL * 1024 * 1024);
}
