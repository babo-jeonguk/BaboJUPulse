using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesPresentationTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Expiry = TimeSpan.FromSeconds(3);

    [Fact]
    public void FixedMetricsArePresentInTheSupportedOrderAndTooltipUsesHeadlineOrder()
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            dedicatedUsed: 128 * GpuTestSupport.Mebibyte,
            dedicatedCapacity: 1024 * GpuTestSupport.Mebibyte,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        Assert.Equal(
            DisplayMetricIds.DefaultOrder,
            viewModel.Metrics.VisibleMetrics.Select(metric => metric.Id));
        Assert.Equal(
            [
                DisplayMetricId.CpuUtilization,
                DisplayMetricId.RamUsage,
                DisplayMetricId.GpuUtilization,
                DisplayMetricId.GpuDedicatedMemory,
            ],
            viewModel.Metrics.VisibleMetrics.Select(metric => metric.Id));
        Assert.False(viewModel.Metrics.VisibleMetrics[0].ShowTopSeparator);
        Assert.All(viewModel.Metrics.VisibleMetrics.Skip(1), metric => Assert.True(metric.ShowTopSeparator));
        Assert.True(viewModel.Metrics.HasVisibleMetrics);
        Assert.Empty(viewModel.Metrics.EmptyMetricsMessage);
        Assert.Equal("BaboJUPulse  CPU 7.5%  RAM 25.0%  GPU 38.2%", viewModel.TrayText);

        var dedicated = viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == DisplayMetricId.GpuDedicatedMemory);
        Assert.Equal("12.5%", dedicated.Value);
        Assert.Contains("Intel UHD Graphics", dedicated.Detail, StringComparison.Ordinal);
        Assert.Contains("Dedicated 128.0 MiB / 1.0 GiB (12.5%)", dedicated.Detail, StringComparison.Ordinal);
        Assert.Equal(4, viewModel.Metrics.VisibleMetrics.Count);
    }

    [Fact]
    public void HistoricalHiddenAndReorderedPreferencesRemainParseableForCompatibility()
    {
        const string json = """
            {"version":1,"metrics":[{"id":"ramUsage","visible":true},{"id":"cpuUtilization","visible":false},{"id":"gpuSharedMemory","visible":true},{"id":"gpuUtilization","visible":true},{"id":"gpuDedicatedMemory","visible":false}],"accountOrder":["00000000-0000-0000-0000-000000000002","00000000-0000-0000-0000-000000000001"]}
            """;

        var parsed = DisplayPreferencesValidator.Parse(json);

        Assert.Equal(DisplayPreferencesParseStatus.Valid, parsed.Status);
        Assert.Equal(DisplayMetricId.RamUsage, parsed.Preferences.Metrics[0].Id);
        Assert.False(parsed.Preferences.Metrics.Single(metric => metric.Id == DisplayMetricId.CpuUtilization).Visible);
        Assert.Equal(
            [
                Guid.Parse("00000000-0000-0000-0000-000000000002"),
                Guid.Parse("00000000-0000-0000-0000-000000000001"),
            ],
            parsed.Preferences.AccountOrder);
    }

    [Fact]
    public void FixedMetricsAgeNormallyWithoutVisibilityOrReorderState()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);

        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        time.Advance(Expiry);
        viewModel.RefreshMetricFreshness();

        var cpu = viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == DisplayMetricId.CpuUtilization);
        Assert.Equal("Stale", cpu.Value);
        Assert.Contains("Last sample 7.5%", cpu.Retained, StringComparison.Ordinal);
        Assert.Equal(4, viewModel.Metrics.VisibleMetrics.Count);
        Assert.Equal("BaboJUPulse  CPU Stale  RAM Stale  GPU n/a", viewModel.TrayText);
    }

    [Fact]
    public void UnavailableReadingsKeepAllFourFixedRows()
    {
        var viewModel = CreateViewModel();
        Assert.Equal("BaboJUPulse", viewModel.TrayText);

        viewModel.RefreshMetricFreshness();

        Assert.Equal(4, viewModel.Metrics.VisibleMetrics.Count);
        Assert.True(viewModel.Metrics.HasVisibleMetrics);
        Assert.Empty(viewModel.Metrics.EmptyMetricsMessage);
        Assert.Equal("BaboJUPulse  CPU n/a  RAM n/a  GPU n/a", viewModel.TrayText);
    }

    [Fact]
    public void AccountOrderMovesExistingRowsAndPreservesSelection()
    {
        var viewModel = CreateViewModel();
        var first = QuotaAccountId.New();
        var second = QuotaAccountId.New();
        viewModel.UpdateQuota(first, State(first, "first", "codex"), isEnabled: true);
        viewModel.UpdateQuota(second, State(second, "second", "opencode-go"), isEnabled: true);
        var firstRow = viewModel.AccountList.Items.Single(item => item.AccountId.Value == first.Value);
        var secondRow = viewModel.AccountList.Items.Single(item => item.AccountId.Value == second.Value);
        viewModel.AccountList.ApplyAccountOrder([first.Value, second.Value]);
        viewModel.AccountList.SelectedAccount = firstRow;

        viewModel.AccountList.ApplyAccountOrder([second.Value, first.Value]);

        Assert.Same(secondRow, viewModel.AccountList.Items[0]);
        Assert.Same(firstRow, viewModel.AccountList.Items[1]);
        Assert.Equal([second.Value, first.Value], viewModel.AccountList.Items.Select(item => item.AccountId.Value));
        Assert.Equal(first.Value, viewModel.AccountList.SelectedAccountId);
        Assert.Equal("first", viewModel.AccountList.SelectedAccount?.DisplayAlias);
    }

    [Fact]
    public void ApplyingASubsetOrderToAPopulatedListAppendsUnlistedAccounts()
    {
        var viewModel = CreateViewModel();
        var first = QuotaAccountId.New();
        var second = QuotaAccountId.New();
        viewModel.UpdateQuota(first, State(first, "first", "codex"), isEnabled: true);
        viewModel.UpdateQuota(second, State(second, "second", "codex"), isEnabled: true);

        viewModel.AccountList.ApplyAccountOrder([first.Value]);

        Assert.Equal(
            [first.Value, second.Value],
            viewModel.AccountList.Items.Select(item => item.AccountId.Value));
    }

    [Fact]
    public void AccountOrderOnlyPreferencesKeepTheFixedTooltipOrder()
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(38.2));

        var first = QuotaAccountId.New();
        var second = QuotaAccountId.New();
        viewModel.UpdateQuota(first, State(first, "first", "codex"), isEnabled: true);
        viewModel.UpdateQuota(second, State(second, "second", "codex"), isEnabled: true);

        viewModel.AccountList.ApplyAccountOrder([second.Value, first.Value]);
        viewModel.RefreshMetricFreshness();

        Assert.Equal("BaboJUPulse  CPU 7.5%  RAM 25.0%  GPU 38.2%", viewModel.TrayText);
    }

    [Fact]
    public void UnlistedAccountAppendsDeterministicallyAndAliasChangeDoesNotMoveIt()
    {
        var viewModel = CreateViewModel();
        var first = QuotaAccountId.New();
        var second = QuotaAccountId.New();
        var third = QuotaAccountId.New();
        viewModel.AccountList.ApplyAccountOrder([second.Value, first.Value]);

        viewModel.UpdateQuota(third, State(third, "third", "codex"), isEnabled: true);
        viewModel.UpdateQuota(first, State(first, "first", "codex"), isEnabled: true);
        viewModel.UpdateQuota(second, State(second, "second", "codex"), isEnabled: true);

        Assert.Equal(
            [second.Value, first.Value, third.Value],
            viewModel.AccountList.Items.Select(item => item.AccountId.Value));

        viewModel.UpdateQuota(first, State(first, "renamed", "codex"), isEnabled: true);

        Assert.Equal(
            [second.Value, first.Value, third.Value],
            viewModel.AccountList.Items.Select(item => item.AccountId.Value));
        Assert.Equal("renamed", viewModel.AccountList.Items[1].Alias);
    }

    private static TrayPopupViewModel CreateViewModel() =>
        TestProviders.Popup(new ManualTimeProvider(Start), Expiry);

    private static CpuUtilizationReading Cpu(double percent) =>
        CpuUtilizationReading.Available(new CpuUtilizationSample(percent, Start));

    private static RamUsageReading Ram(ulong usedGib, ulong totalGib) =>
        RamUsageReading.Available(new RamUsageSample(
            usedGib * 1024UL * 1024 * 1024,
            totalGib * 1024UL * 1024 * 1024,
            Start));

    private static QuotaAccountState State(
        QuotaAccountId accountId,
        string alias,
        string providerId) =>
        new()
        {
            Account = new QuotaAccount(
                accountId,
                new ProviderId(providerId),
                alias,
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Status = QuotaRefreshStatus.Ready,
            CanRequestManualRefresh = true,
        };
}
