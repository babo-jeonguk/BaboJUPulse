using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuTrayPopupViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan CpuRamExpiry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan GpuExpiry = TimeSpan.FromSeconds(6);

    [Fact]
    public void FreshGpuValuesAreShownWithLabelAndSeparateMemoryDetail()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            dedicatedUsed: 0,
            dedicatedCapacity: 128 * GpuTestSupport.Mebibyte,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        Assert.Equal("Intel UHD Graphics", viewModel.GpuLabel);
        Assert.Equal("38.2%", viewModel.GpuValue);
        Assert.Contains("Dedicated 0 B / 128.0 MiB (0.0%)", viewModel.GpuDetail, StringComparison.Ordinal);
        Assert.Contains("Shared 512.0 MiB", viewModel.GpuDetail, StringComparison.Ordinal);
        Assert.Contains("Utilization observed", viewModel.GpuStatus, StringComparison.Ordinal);
        Assert.Contains("GPU 38.2%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("GPU utilization 38.2%", viewModel.GpuAccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void SaturationIsVisibleInValueAndStatus()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(101.83));

        Assert.Equal("101.8% (sat.)", viewModel.GpuValue);
        Assert.Contains("saturated", viewModel.GpuStatus, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("saturated", viewModel.GpuAccessibleName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OneHundredPercentIsNotMarkedSaturated()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(100));

        Assert.Equal("100.0%", viewModel.GpuValue);
        Assert.DoesNotContain("(sat.)", viewModel.GpuValue, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuFreshnessIsIndependentFromCpuAndRam()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new TrayPopupViewModel(time, CpuRamExpiry, GpuExpiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(38.2));

        time.Advance(TimeSpan.FromSeconds(4));
        viewModel.RefreshFreshness();

        Assert.Equal("Stale", viewModel.CpuValue);
        Assert.Equal("Stale", viewModel.RamValue);
        Assert.Equal("38.2%", viewModel.GpuValue);

        time.Advance(TimeSpan.FromSeconds(2));
        viewModel.RefreshFreshness();

        Assert.Equal("38.2% (stale)", viewModel.GpuValue);
        Assert.Contains("GPU Stale", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void DedicatedFailureKeepsSharedMemoryAndUtilizationVisible()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        Assert.Equal("38.2%", viewModel.GpuValue);
        Assert.Contains("Dedicated unavailable", viewModel.GpuDetail, StringComparison.Ordinal);
        Assert.Contains("Shared 512.0 MiB", viewModel.GpuDetail, StringComparison.Ordinal);
        Assert.Contains("Dedicated unavailable", viewModel.GpuStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void MultipleHardwareAdaptersAreExplicitAndCpuRamStayUsable()
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        viewModel.UpdateGpu(GpuTestSupport.GpuUnsupported(GpuUnavailableReason.MultipleHardwareAdapters));

        Assert.Equal("Multiple GPUs", viewModel.GpuLabel);
        Assert.Equal("Unsupported", viewModel.GpuValue);
        Assert.Contains("Multiple hardware GPUs", viewModel.GpuStatus, StringComparison.Ordinal);
        Assert.Equal("7.5%", viewModel.CpuValue);
        Assert.Equal("25.0%", viewModel.RamValue);
        Assert.Contains("CPU 7.5%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("RAM 25.0%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("GPU n/a", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void NoHardwareAdapterIsExplicit()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuUnsupported(GpuUnavailableReason.NoHardwareAdapter));

        Assert.Equal("No GPU", viewModel.GpuLabel);
        Assert.Equal("Unsupported", viewModel.GpuValue);
        Assert.Contains("No hardware GPU adapter", viewModel.GpuStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void RetainedGpuValuesAreShownAfterFailureWithOriginalTime()
    {
        var tracker = new GpuMetricsTracker();
        tracker.Observe(GpuTestSupport.Success(
            engine: [GpuTestSupport.Engine(1, 0, 0, "3D", 42)],
            dedicated: [GpuTestSupport.Memory(10)],
            shared: [GpuTestSupport.Memory(20)]));
        var failed = GpuTestSupport.FailQuery(tracker, Start.AddSeconds(2));
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(failed);

        Assert.Equal("Unavailable", viewModel.GpuValue);
        Assert.Contains("Last utilization 42.0%", viewModel.GpuRetained, StringComparison.Ordinal);
        Assert.Contains("Dedicated 10 B / 128.0 MiB (0.0%) (stale)", viewModel.GpuDetail, StringComparison.Ordinal);
        Assert.Contains("Shared 20 B (stale)", viewModel.GpuDetail, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownCapacityKeepsZeroDedicatedBytesWithoutPercentage()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            0,
            dedicatedUsed: 0,
            dedicatedCapacity: 0,
            sharedUsed: 0));

        Assert.Contains("Dedicated 0 B (capacity unknown)", viewModel.GpuDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("Dedicated 0 B (capacity unknown) (", viewModel.GpuDetail, StringComparison.Ordinal);
    }

    private static TrayPopupViewModel CreateViewModel() =>
        new(new ManualTimeProvider(Start), CpuRamExpiry, GpuExpiry);

    private static CpuUtilizationReading Cpu(double percent) =>
        CpuUtilizationReading.Available(new CpuUtilizationSample(percent, Start));

    private static RamUsageReading Ram(ulong usedGib, ulong totalGib) =>
        RamUsageReading.Available(new RamUsageSample(
            usedGib * 1024UL * 1024 * 1024,
            totalGib * 1024UL * 1024 * 1024,
            Start));
}
