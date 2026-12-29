using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Popup.Metrics;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayPopupViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Expiry = TimeSpan.FromSeconds(3);

    [Fact]
    public void StaleReadingKeepsOriginalObservationTimestamp()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        time.Advance(TimeSpan.FromMinutes(5));
        viewModel.RefreshMetricFreshness();

        var localTime = Start.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Contains("Last sample 7.5%", Row(viewModel, DisplayMetricId.CpuUtilization).Retained, StringComparison.Ordinal);
        Assert.Contains(localTime, Row(viewModel, DisplayMetricId.CpuUtilization).Retained, StringComparison.Ordinal);
        Assert.Contains("Last sample 4.0 / 16.0 GiB", Row(viewModel, DisplayMetricId.RamUsage).Retained, StringComparison.Ordinal);
        Assert.Contains(localTime, Row(viewModel, DisplayMetricId.RamUsage).Retained, StringComparison.Ordinal);
    }

    [Fact]
    public void AReadingUpdatesOnlyItsOwnMetricUntilTheFreshnessTick()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));

        time.Advance(TimeSpan.FromSeconds(10));
        viewModel.UpdateRam(Ram(4, 16, time.GetUtcNow()));
        Assert.Equal("7.5%", Row(viewModel, DisplayMetricId.CpuUtilization).Value);

        viewModel.RefreshMetricFreshness();
        Assert.Equal("Stale", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
    }

    [Fact]
    public void NewValidReadingRestoresFreshness()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        time.Advance(TimeSpan.FromSeconds(10));
        viewModel.RefreshMetricFreshness();
        Assert.Equal("Stale", Row(viewModel, DisplayMetricId.CpuUtilization).Value);

        viewModel.UpdateCpu(CpuAt(12.5, time.GetUtcNow()));
        viewModel.UpdateRam(Ram(5, 16, time.GetUtcNow()));

        Assert.Equal("12.5%", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("31.3%", Row(viewModel, DisplayMetricId.RamUsage).Value);
        Assert.Empty(Row(viewModel, DisplayMetricId.CpuUtilization).Retained);
        Assert.Empty(Row(viewModel, DisplayMetricId.RamUsage).Retained);
        Assert.Contains("CPU 12.5%", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void AvailableZeroIsFreshAndNotUnavailable()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);

        viewModel.UpdateCpu(Cpu(0));
        viewModel.UpdateRam(Ram(0, 16));

        Assert.Equal("0.0%", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("0.0%", Row(viewModel, DisplayMetricId.RamUsage).Value);
        Assert.Equal("BaboJUPulse  CPU 0.0%  RAM 0.0%  GPU n/a", viewModel.TrayText);
    }

    [Fact]
    public void ExplicitFailureIsNotConflatedWithStaleData()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        var sample = Cpu(7.5).Current;
        Assert.NotNull(sample);

        viewModel.UpdateCpu(CpuUtilizationReading.Failed(sample));
        viewModel.UpdateRam(RamUsageReading.Failed(Ram(4, 16).Current));

        Assert.Equal("Unavailable", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("CPU read failed.", Row(viewModel, DisplayMetricId.CpuUtilization).Status);
        Assert.Contains("(stale)", Row(viewModel, DisplayMetricId.CpuUtilization).Retained, StringComparison.Ordinal);
        Assert.Equal("Unavailable", Row(viewModel, DisplayMetricId.RamUsage).Value);
        Assert.Equal("RAM read failed.", Row(viewModel, DisplayMetricId.RamUsage).Status);
        Assert.Contains("Last sample 4.0 / 16.0 GiB", Row(viewModel, DisplayMetricId.RamUsage).Retained, StringComparison.Ordinal);
        Assert.Equal("BaboJUPulse  CPU n/a  RAM n/a  GPU n/a", viewModel.TrayText);
    }

    [Fact]
    public void WarmUpAndUnsupportedRemainDistinctFromStaleAndFailure()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);

        viewModel.UpdateCpu(CpuUtilizationReading.WarmingUp(null));
        Assert.Equal("Warming up", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("Waiting for the first CPU baseline.", Row(viewModel, DisplayMetricId.CpuUtilization).Status);

        viewModel.UpdateCpu(CpuUtilizationReading.Unsupported(null));
        Assert.Equal("Unavailable", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("System-wide CPU coverage is unavailable.", Row(viewModel, DisplayMetricId.CpuUtilization).Status);
    }

    [Fact]
    public void DelayedDispatchCannotPresentAnOldSampleAsCurrent()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        time.Advance(TimeSpan.FromSeconds(30));

        viewModel.UpdateCpu(Cpu(7.5));

        Assert.Equal("Stale", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Contains("CPU Stale", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void RefreshingUnchangedContentDoesNotRaisePropertyChanges()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        var trayText = viewModel.TrayText;
        var changes = 0;
        viewModel.PropertyChanged += (_, _) => changes++;
        foreach (var row in viewModel.Metrics.VisibleMetrics)
        {
            row.PropertyChanged += (_, _) => changes++;
        }

        viewModel.RefreshMetricFreshness();
        viewModel.RefreshMetricFreshness();

        Assert.Equal(trayText, viewModel.TrayText);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void BackwardWallClockChangeDoesNotExpireTheLatestSample()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));

        time.SetUtcNow(Start - TimeSpan.FromHours(1));
        viewModel.RefreshMetricFreshness();

        Assert.Equal("7.5%", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Contains("CPU 7.5%", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUpdateDoesNotAgeTheOtherMetricsUntilTheNextTick()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = TestProviders.Popup(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        time.Advance(Expiry);

        viewModel.UpdateRam(Ram(4, 16, time.GetUtcNow()));

        Assert.Equal("7.5%", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("BaboJUPulse  CPU 7.5%  RAM 25.0%  GPU n/a", viewModel.TrayText);

        viewModel.RefreshMetricFreshness();

        Assert.Equal("Stale", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("BaboJUPulse  CPU Stale  RAM 25.0%  GPU n/a", viewModel.TrayText);
    }

    [Fact]
    public void TheTooltipChangesOnceAfterTheRows()
    {
        var viewModel = TestProviders.Popup(new ManualTimeProvider(Start), Expiry);
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);
        var valuesAtTooltipChange = new List<string>();
        viewModel.PropertyChanged += (_, e) =>
        {
            Assert.Equal(nameof(TrayPopupViewModel.TrayText), e.PropertyName);
            valuesAtTooltipChange.Add(cpu.Value);
        };

        viewModel.UpdateCpu(Cpu(7.5));

        Assert.Equal(["7.5%"], valuesAtTooltipChange);
    }

    private static MetricRowViewModel Row(TrayPopupViewModel viewModel, DisplayMetricId id) =>
        viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == id);

    private static CpuUtilizationReading Cpu(double percent) => CpuAt(percent, Start);

    private static CpuUtilizationReading CpuAt(double percent, DateTimeOffset observedAt) =>
        CpuUtilizationReading.Available(new CpuUtilizationSample(percent, observedAt));

    private static RamUsageReading Ram(ulong usedGib, ulong totalGib) => Ram(usedGib, totalGib, Start);

    private static RamUsageReading Ram(ulong usedGib, ulong totalGib, DateTimeOffset observedAt) =>
        RamUsageReading.Available(new RamUsageSample(
            usedGib * 1024UL * 1024 * 1024,
            totalGib * 1024UL * 1024 * 1024,
            observedAt));
}
