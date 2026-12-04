using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class DisplayPreferencesPresentationTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Expiry = TimeSpan.FromSeconds(3);

    [Fact]
    public void DefaultMetricsAreAllVisibleInTheSupportedOrderAndTooltipKeepsLegacyOrder()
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
        Assert.False(viewModel.Metrics.VisibleMetrics[0].ShowTopSeparator);
        Assert.All(viewModel.Metrics.VisibleMetrics.Skip(1), metric => Assert.True(metric.ShowTopSeparator));
        Assert.Equal("BaboJUPulse  CPU 7.5%  RAM 25.0%  GPU 38.2%", viewModel.TrayText);

        var dedicated = viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == DisplayMetricId.GpuDedicatedMemory);
        var shared = viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == DisplayMetricId.GpuSharedMemory);
        Assert.Contains("128.0 MiB", dedicated.Value, StringComparison.Ordinal);
        Assert.Contains("1.0 GiB", dedicated.Value, StringComparison.Ordinal);
        Assert.Equal("Intel UHD Graphics", dedicated.Detail);
        Assert.Contains("512.0 MiB", shared.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void CommittedPreferencesReorderRowsAndRespectTooltipVisibility()
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(38.2));
        var preferences = Preferences(
            (DisplayMetricId.GpuUtilization, true),
            (DisplayMetricId.RamUsage, true),
            (DisplayMetricId.CpuUtilization, false),
            (DisplayMetricId.GpuSharedMemory, true),
            (DisplayMetricId.GpuDedicatedMemory, false));

        viewModel.ApplyDisplayPreferences(preferences, useLegacyTooltipOrder: false);

        Assert.Equal(
            [
                DisplayMetricId.GpuUtilization,
                DisplayMetricId.RamUsage,
                DisplayMetricId.GpuSharedMemory,
            ],
            viewModel.Metrics.VisibleMetrics.Select(metric => metric.Id));
        Assert.False(viewModel.Metrics.VisibleMetrics[0].ShowTopSeparator);
        Assert.True(viewModel.Metrics.VisibleMetrics[1].ShowTopSeparator);
        Assert.True(viewModel.Metrics.VisibleMetrics[2].ShowTopSeparator);
        Assert.Equal("BaboJUPulse  GPU 38.2%  RAM 25.0%", viewModel.TrayText);
        Assert.DoesNotContain("CPU", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void HiddenMetricKeepsSamplingAndAgingNormally()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        viewModel.ApplyDisplayPreferences(
            Preferences(
                (DisplayMetricId.CpuUtilization, false),
                (DisplayMetricId.GpuUtilization, true),
                (DisplayMetricId.GpuDedicatedMemory, true),
                (DisplayMetricId.GpuSharedMemory, true),
                (DisplayMetricId.RamUsage, true)),
            useLegacyTooltipOrder: false);

        viewModel.UpdateCpu(Cpu(7.5));
        time.Advance(Expiry);
        viewModel.RefreshFreshness();
        viewModel.ApplyDisplayPreferences(
            Preferences(
                (DisplayMetricId.CpuUtilization, true),
                (DisplayMetricId.GpuUtilization, true),
                (DisplayMetricId.GpuDedicatedMemory, true),
                (DisplayMetricId.GpuSharedMemory, true),
                (DisplayMetricId.RamUsage, true)),
            useLegacyTooltipOrder: false);

        var cpu = viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == DisplayMetricId.CpuUtilization);
        Assert.Equal("Stale", cpu.Value);
        Assert.Contains("Last sample 7.5%", cpu.Retained, StringComparison.Ordinal);
        Assert.Equal("BaboJUPulse  CPU Stale  GPU n/a  RAM n/a", viewModel.TrayText);
    }

    [Fact]
    public void AllMetricsHiddenShowsAClearEmptyStateAndAValidApplicationLabel()
    {
        var viewModel = CreateViewModel();
        viewModel.ApplyDisplayPreferences(
            Preferences(
                (DisplayMetricId.CpuUtilization, false),
                (DisplayMetricId.GpuUtilization, false),
                (DisplayMetricId.GpuDedicatedMemory, false),
                (DisplayMetricId.GpuSharedMemory, false),
                (DisplayMetricId.RamUsage, false)),
            useLegacyTooltipOrder: false);

        Assert.False(viewModel.Metrics.HasVisibleMetrics);
        Assert.Empty(viewModel.Metrics.VisibleMetrics);
        Assert.Contains("All metrics are hidden", viewModel.Metrics.EmptyMetricsMessage, StringComparison.Ordinal);
        Assert.Equal("BaboJUPulse", viewModel.TrayText);
    }

    [Fact]
    public void AccountOrderMovesExistingRowsAndPreservesSelection()
    {
        var viewModel = CreateViewModel();
        var first = QuotaAccountId.New();
        var second = QuotaAccountId.New();
        viewModel.UpdateQuota(first, State(first, "first", "codex"), isEnabled: true);
        viewModel.UpdateQuota(second, State(second, "second", "opencode-go"), isEnabled: true);
        viewModel.AccountList.SelectedAccount =
            viewModel.AccountList.Items.Single(item => item.AccountId.Value == first.Value);

        viewModel.AccountList.ApplyAccountOrder([second.Value, first.Value]);

        Assert.Equal([second.Value, first.Value], viewModel.AccountList.Items.Select(item => item.AccountId.Value));
        Assert.Equal(first.Value, viewModel.AccountList.SelectedAccountId);
        Assert.Equal("first", viewModel.Quota.Alias);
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
    public void AccountOrderOnlyPreferencesKeepTheLegacyTooltipOrder()
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(38.2));
        var preferences = DisplayPreferences.Default with { AccountOrder = [Guid.NewGuid()] };

        viewModel.ApplyDisplayPreferences(
            preferences,
            useLegacyTooltipOrder: preferences.HasDefaultMetricPresentation);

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
        new(new ManualTimeProvider(Start), Expiry);

    private static DisplayPreferences Preferences(
        params (DisplayMetricId Id, bool Visible)[] metrics) =>
        new()
        {
            Metrics = metrics.Select(metric => new DisplayMetricPreference(metric.Id, metric.Visible)).ToArray(),
            AccountOrder = [],
        };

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
