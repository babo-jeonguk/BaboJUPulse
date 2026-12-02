using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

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
    public void QuotaPublicationsCoalescePerAccountAndCarryExplicitRemoval()
    {
        var buffer = new LatestMetricPublicationBuffer();
        var first = QuotaState();
        var second = QuotaState();

        Assert.True(buffer.PublishQuota(first.Account.AccountId, first, isEnabled: true));
        Assert.False(buffer.PublishQuota(first.Account.AccountId, first, isEnabled: true));
        Assert.False(buffer.PublishQuota(second.Account.AccountId, second, isEnabled: true));
        var batch = buffer.Drain();
        Assert.True(batch.HasQuotaUpdate);
        Assert.Equal(2, batch.QuotaPublications.Count);
        Assert.Contains(
            batch.QuotaPublications,
            publication => publication.AccountId == first.Account.AccountId &&
                ReferenceEquals(publication.State, first) &&
                publication.Enabled);

        Assert.True(buffer.PublishQuota(first.Account.AccountId, null, isEnabled: false));
        var cleared = buffer.Drain();
        Assert.True(cleared.HasQuotaUpdate);
        Assert.Single(cleared.QuotaPublications);
        Assert.Equal(first.Account.AccountId, cleared.QuotaPublications[0].AccountId);
        Assert.Null(cleared.QuotaPublications[0].State);
        Assert.False(cleared.QuotaPublications[0].Enabled);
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

    private static QuotaAccountState QuotaState() =>
        new()
        {
            Account = new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Fake",
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Status = QuotaRefreshStatus.Ready,
        };

    private static double? Percent(LatestMetricPublications publications) =>
        publications.Cpu?.Current?.Percent;

    private static ulong? UsedGib(LatestMetricPublications publications) =>
        publications.Ram?.Current?.UsedBytes / (1024UL * 1024 * 1024);

    private static double? GpuPercent(LatestMetricPublications publications) =>
        publications.Gpu?.Utilization.Current?.Percent;
}
