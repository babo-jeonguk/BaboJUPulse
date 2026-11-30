using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayPopupViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Expiry = TimeSpan.FromSeconds(3);

    [Fact]
    public void FreshAvailableCpuAndRamAreShownAsCurrent()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);

        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        Assert.Equal("7.5%", viewModel.CpuValue);
        Assert.Equal("25.0%", viewModel.RamValue);
        Assert.Contains("CPU 7.5%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("RAM 25.0%", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingAtExpiryBecomesStaleWithoutNewAcquisition()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        time.Advance(Expiry - TimeSpan.FromTicks(1));
        viewModel.RefreshFreshness();
        Assert.Equal("7.5%", viewModel.CpuValue);
        Assert.Equal("25.0%", viewModel.RamValue);

        time.Advance(TimeSpan.FromTicks(1));
        viewModel.RefreshFreshness();

        Assert.Equal("Stale", viewModel.CpuValue);
        Assert.Equal("Stale", viewModel.RamValue);
        Assert.Equal("No current CPU reading.", viewModel.CpuStatus);
        Assert.Equal("No current RAM reading.", viewModel.RamStatus);
        Assert.Contains("CPU Stale", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("RAM Stale", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void StaleReadingKeepsOriginalObservationTimestamp()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        time.Advance(TimeSpan.FromMinutes(5));
        viewModel.RefreshFreshness();

        var localTime = Start.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Contains("Last sample 7.5%", viewModel.CpuRetained, StringComparison.Ordinal);
        Assert.Contains(localTime, viewModel.CpuRetained, StringComparison.Ordinal);
        Assert.Contains("Last sample 4.0 / 16.0 GiB", viewModel.RamRetained, StringComparison.Ordinal);
        Assert.Contains(localTime, viewModel.RamRetained, StringComparison.Ordinal);
    }

    [Fact]
    public void NewValidReadingRestoresFreshness()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        time.Advance(TimeSpan.FromSeconds(10));
        viewModel.RefreshFreshness();
        Assert.Equal("Stale", viewModel.CpuValue);

        viewModel.UpdateCpu(CpuAt(12.5, time.GetUtcNow()));
        viewModel.UpdateRam(Ram(5, 16, time.GetUtcNow()));

        Assert.Equal("12.5%", viewModel.CpuValue);
        Assert.Equal("31.3%", viewModel.RamValue);
        Assert.Empty(viewModel.CpuRetained);
        Assert.Empty(viewModel.RamRetained);
        Assert.Contains("CPU 12.5%", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void AvailableZeroIsFreshAndNotUnavailable()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);

        viewModel.UpdateCpu(Cpu(0));
        viewModel.UpdateRam(Ram(0, 16));

        Assert.Equal("0.0%", viewModel.CpuValue);
        Assert.Equal("0.0%", viewModel.RamValue);
        Assert.DoesNotContain("Unavailable", viewModel.CpuValue, StringComparison.Ordinal);
        Assert.DoesNotContain("CPU n/a", viewModel.TrayText, StringComparison.Ordinal);
        Assert.DoesNotContain("RAM n/a", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitFailureIsNotConflatedWithStaleData()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        var sample = Cpu(7.5).Current;
        Assert.NotNull(sample);

        viewModel.UpdateCpu(CpuUtilizationReading.Failed(sample));
        viewModel.UpdateRam(RamUsageReading.Failed(Ram(4, 16).Current));

        Assert.Equal("Unavailable", viewModel.CpuValue);
        Assert.Equal("CPU read failed.", viewModel.CpuStatus);
        Assert.Contains("(stale)", viewModel.CpuRetained, StringComparison.Ordinal);
        Assert.Equal("Unavailable", viewModel.RamValue);
        Assert.Equal("RAM read failed.", viewModel.RamStatus);
        Assert.Contains("CPU n/a", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void WarmUpAndUnsupportedRemainDistinctFromStaleAndFailure()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);

        viewModel.UpdateCpu(CpuUtilizationReading.WarmingUp(null));
        Assert.Equal("Warming up", viewModel.CpuValue);
        Assert.Equal("Waiting for the first CPU baseline.", viewModel.CpuStatus);

        viewModel.UpdateCpu(CpuUtilizationReading.Unsupported(null));
        Assert.Equal("Unavailable", viewModel.CpuValue);
        Assert.Equal("System-wide CPU coverage is unavailable.", viewModel.CpuStatus);
    }

    [Fact]
    public void DelayedDispatchCannotPresentAnOldSampleAsCurrent()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        time.Advance(TimeSpan.FromSeconds(30));

        viewModel.UpdateCpu(Cpu(7.5));

        Assert.Equal("Stale", viewModel.CpuValue);
        Assert.Contains("CPU Stale", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void RefreshingUnchangedContentDoesNotRaisePropertyChanges()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        var trayText = viewModel.TrayText;
        var changes = 0;
        viewModel.PropertyChanged += (_, _) => changes++;

        viewModel.RefreshFreshness();
        viewModel.RefreshFreshness();

        Assert.Equal(trayText, viewModel.TrayText);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void BackwardWallClockChangeDoesNotExpireTheLatestSample()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, Expiry);
        viewModel.UpdateCpu(Cpu(7.5));

        time.SetUtcNow(Start - TimeSpan.FromHours(1));
        viewModel.RefreshFreshness();

        Assert.Equal("7.5%", viewModel.CpuValue);
        Assert.DoesNotContain("Stale", viewModel.CpuValue, StringComparison.Ordinal);
    }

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
