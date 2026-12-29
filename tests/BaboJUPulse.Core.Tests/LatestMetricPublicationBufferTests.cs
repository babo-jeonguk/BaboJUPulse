using BaboJUPulse.Core.Presentation.Popup.Metrics;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
        Assert.False(buffer.PublishGpu(Gpu(30)));
        Assert.True(buffer.Drain().IsEmpty);
    }

    [Fact]
    public void GpuPublicationCoalescesWithCpuAndRamAndDeliversLatest()
    {
        var buffer = new LatestMetricPublicationBuffer();

        Assert.True(buffer.PublishGpu(Gpu(10)));
        Assert.False(buffer.PublishCpu(Cpu(20)));
        Assert.False(buffer.PublishGpu(Gpu(30)));
        Assert.False(buffer.PublishRam(Ram(4)));

        var batch = buffer.Drain();

        Assert.Equal(20, Percent(batch));
        Assert.Equal(4UL, UsedGib(batch));
        Assert.Equal(30, GpuPercent(batch));
        Assert.True(buffer.PublishGpu(Gpu(40)));
        Assert.False(buffer.PublishCpu(Cpu(50)));

        var next = buffer.Drain();
        Assert.Equal(50, Percent(next));
        Assert.Equal(40, GpuPercent(next));
    }

    [Fact]
    public void MultipleQuotaInvalidationsDrainOncePerIdAndResolveCurrentMembership()
    {
        var buffer = new LatestMetricPublicationBuffer();
        var first = QuotaAccountId.New();
        var second = QuotaAccountId.New();

        Assert.True(buffer.InvalidateQuota(first));
        Assert.False(buffer.InvalidateQuota(first));
        Assert.False(buffer.InvalidateQuota(second));
        Assert.Equal(2, buffer.DirtyQuotaAccounts.Count);
        Assert.Contains(first, buffer.DirtyQuotaAccounts);
        Assert.Contains(second, buffer.DirtyQuotaAccounts);
        var batch = buffer.Drain();
        Assert.True(batch.HasQuotaUpdate);
        Assert.Equal(2, batch.DirtyQuotaAccounts.Count);
        Assert.Contains(first, batch.DirtyQuotaAccounts);
        Assert.Contains(second, batch.DirtyQuotaAccounts);
        Assert.Empty(buffer.DirtyQuotaAccounts);

        Assert.True(buffer.InvalidateQuota(first));
        Assert.False(buffer.InvalidateQuota(first));
        var next = buffer.Drain();
        Assert.Equal(first, Assert.Single(next.DirtyQuotaAccounts));
        Assert.True(next.HasQuotaUpdate);

        Assert.True(buffer.InvalidateQuota(second));
        buffer.Stop();
        Assert.False(buffer.InvalidateQuota(first));
        Assert.Empty(buffer.DirtyQuotaAccounts);
        Assert.Empty(buffer.Drain().DirtyQuotaAccounts);
    }

    [Fact]
    public void GpuOnlyDrainDoesNotRequireOrLoseAnotherPublication()
    {
        var buffer = new LatestMetricPublicationBuffer();
        Assert.True(buffer.PublishGpu(Gpu(10)));

        var batch = buffer.Drain();
        Assert.Null(batch.Cpu);
        Assert.Null(batch.Ram);
        Assert.Equal(10, GpuPercent(batch));

        Assert.True(buffer.PublishGpu(Gpu(20)));
        Assert.Equal(20, GpuPercent(buffer.Drain()));
    }

    private static CpuUtilizationReading Cpu(double percent) =>
        CpuUtilizationReading.Available(new CpuUtilizationSample(percent, Start));

    private static RamUsageReading Ram(ulong usedGib) =>
        RamUsageReading.Available(new RamUsageSample(
            usedGib * 1024UL * 1024 * 1024,
            16UL * 1024 * 1024 * 1024,
            Start));

    private static GpuMetricsReading Gpu(double percent) => GpuTestSupport.GpuAvailable(percent);

    private static double? Percent(LatestMetricPublications publications) =>
        publications.Cpu?.Current?.Percent;

    private static ulong? UsedGib(LatestMetricPublications publications) =>
        publications.Ram?.Current?.UsedBytes / (1024UL * 1024 * 1024);

    private static double? GpuPercent(LatestMetricPublications publications) =>
        publications.Gpu?.Utilization.Current?.Percent;
}
