using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Popup.Metrics;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuTrayPopupViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan CpuRamExpiry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan GpuExpiry = TimeSpan.FromSeconds(6);

    [Fact]
    public void FreshGpuValuesAreShownWithLabelAndDedicatedDetail()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            dedicatedUsed: 0,
            dedicatedCapacity: 128 * GpuTestSupport.Mebibyte,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        Assert.Equal("Intel UHD Graphics", Row(viewModel, DisplayMetricId.GpuUtilization).Detail);
        Assert.Equal("38.2%", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Contains("Dedicated 0 B / 128.0 MiB (0.0%)", Row(viewModel, DisplayMetricId.GpuDedicatedMemory).Detail, StringComparison.Ordinal);
        Assert.Contains("Utilization observed", Row(viewModel, DisplayMetricId.GpuUtilization).Status, StringComparison.Ordinal);
        Assert.Contains("GPU 38.2%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("GPU utilization. 38.2%", Row(viewModel, DisplayMetricId.GpuUtilization).AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void SaturationIsVisibleInValueAndStatus()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(101.83));

        Assert.Equal("101.8% (sat.)", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Contains("saturated", Row(viewModel, DisplayMetricId.GpuUtilization).Status, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("saturated", Row(viewModel, DisplayMetricId.GpuUtilization).AccessibleName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OneHundredPercentIsNotMarkedSaturated()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(100));

        Assert.Equal("100.0%", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.DoesNotContain("(sat.)", Row(viewModel, DisplayMetricId.GpuUtilization).Value, StringComparison.Ordinal);
    }

    [Fact]
    public void GpuFreshnessIsIndependentFromCpuAndRam()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = GpuTestSupport.Popup(time, CpuRamExpiry, GpuExpiry);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(38.2));

        time.Advance(TimeSpan.FromSeconds(4));
        viewModel.RefreshMetricFreshness();

        Assert.Equal("Stale", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("Stale", Row(viewModel, DisplayMetricId.RamUsage).Value);
        Assert.Equal("38.2%", Row(viewModel, DisplayMetricId.GpuUtilization).Value);

        time.Advance(TimeSpan.FromSeconds(2));
        viewModel.RefreshMetricFreshness();

        Assert.Equal("38.2% (stale)", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Empty(Row(viewModel, DisplayMetricId.GpuUtilization).Retained);
        Assert.Contains("GPU Stale", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void DedicatedFailureKeepsUtilizationCurrent()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        Assert.Equal("38.2%", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Contains("Dedicated unavailable", Row(viewModel, DisplayMetricId.GpuDedicatedMemory).Detail, StringComparison.Ordinal);
        Assert.Contains("Dedicated unavailable", Row(viewModel, DisplayMetricId.GpuDedicatedMemory).Status, StringComparison.Ordinal);
    }

    [Fact]
    public void MultipleHardwareAdaptersAreExplicitAndCpuRamStayUsable()
    {
        var viewModel = CreateViewModel();
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        viewModel.UpdateGpu(GpuTestSupport.GpuUnsupported(GpuUnavailableReason.MultipleHardwareAdapters));

        Assert.Equal("Multiple GPUs", Row(viewModel, DisplayMetricId.GpuUtilization).Detail);
        Assert.Equal("Unsupported", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Contains("Multiple hardware GPUs", Row(viewModel, DisplayMetricId.GpuUtilization).Status, StringComparison.Ordinal);
        Assert.Equal("7.5%", Row(viewModel, DisplayMetricId.CpuUtilization).Value);
        Assert.Equal("25.0%", Row(viewModel, DisplayMetricId.RamUsage).Value);
        Assert.Contains("CPU 7.5%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("RAM 25.0%", viewModel.TrayText, StringComparison.Ordinal);
        Assert.Contains("GPU n/a", viewModel.TrayText, StringComparison.Ordinal);
    }

    [Fact]
    public void NoHardwareAdapterIsExplicit()
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(GpuTestSupport.GpuUnsupported(GpuUnavailableReason.NoHardwareAdapter));

        Assert.Equal("No GPU", Row(viewModel, DisplayMetricId.GpuUtilization).Detail);
        Assert.Equal("Unsupported", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Contains("No hardware GPU adapter", Row(viewModel, DisplayMetricId.GpuUtilization).Status, StringComparison.Ordinal);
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

        Assert.Equal("Unavailable", Row(viewModel, DisplayMetricId.GpuUtilization).Value);
        Assert.Contains("Last sample 42.0%", Row(viewModel, DisplayMetricId.GpuUtilization).Retained, StringComparison.Ordinal);
        Assert.Contains("Dedicated 10 B / 128.0 MiB (0.0%) (stale)", Row(viewModel, DisplayMetricId.GpuDedicatedMemory).Detail, StringComparison.Ordinal);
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

        Assert.Contains("Dedicated 0 B (capacity unknown)", Row(viewModel, DisplayMetricId.GpuDedicatedMemory).Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("Dedicated 0 B (capacity unknown) (", Row(viewModel, DisplayMetricId.GpuDedicatedMemory).Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("current", "expired", "expired", "GPU 38.2%")]
    [InlineData("current", "retained", "retained", "GPU 38.2%")]
    [InlineData("retained", "clean", "clean", "GPU Stale")]
    [InlineData("clean", "expired", "clean", "GPU Stale")]
    [InlineData("clean", "retained", "clean", "GPU Stale")]
    [InlineData("clean", "clean", "expired", "GPU Stale")]
    [InlineData("clean", "clean", "retained", "GPU Stale")]
    [InlineData("clean", "current", "current", "GPU n/a")]
    [InlineData("clean", "clean", "clean", "GPU n/a")]
    public void MemoryAgeOnlyDecidesAHeadlineWithoutCurrentUtilization(
        string utilization,
        string dedicated,
        string shared,
        string expected)
    {
        var viewModel = CreateViewModel();

        viewModel.UpdateGpu(new GpuMetricsReading(
            "Intel UHD Graphics",
            Utilization(utilization),
            Dedicated(dedicated),
            Shared(shared)));

        Assert.EndsWith(expected, viewModel.TrayText, StringComparison.Ordinal);
    }

    private static GpuUtilizationReading Utilization(string state) => state switch
    {
        "current" => GpuUtilizationReading.Available(new GpuUtilizationSample(38.2, Start)),
        "retained" => GpuUtilizationReading.Unavailable(
            GpuUnavailableReason.QueryFailed,
            new GpuUtilizationSample(38.2, Start)),
        _ => GpuUtilizationReading.Unavailable(GpuUnavailableReason.QueryFailed, null),
    };

    private static GpuDedicatedMemoryReading Dedicated(string state)
    {
        var sample = new GpuDedicatedMemorySample(1, 2, state == "expired" ? Start - GpuExpiry : Start);
        return state switch
        {
            "current" or "expired" => GpuDedicatedMemoryReading.Available(sample),
            "retained" => GpuDedicatedMemoryReading.Unavailable(GpuUnavailableReason.QueryFailed, sample),
            _ => GpuDedicatedMemoryReading.Unavailable(GpuUnavailableReason.QueryFailed, null),
        };
    }

    private static GpuSharedMemoryReading Shared(string state)
    {
        var sample = new GpuSharedMemorySample(1, state == "expired" ? Start - GpuExpiry : Start);
        return state switch
        {
            "current" or "expired" => GpuSharedMemoryReading.Available(sample),
            "retained" => GpuSharedMemoryReading.Unavailable(GpuUnavailableReason.QueryFailed, sample),
            _ => GpuSharedMemoryReading.Unavailable(GpuUnavailableReason.QueryFailed, null),
        };
    }

    private static MetricRowViewModel Row(TrayPopupViewModel viewModel, DisplayMetricId id) =>
        viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == id);

    private static TrayPopupViewModel CreateViewModel() =>
        GpuTestSupport.Popup(new ManualTimeProvider(Start), CpuRamExpiry, GpuExpiry);

    private static CpuUtilizationReading Cpu(double percent) =>
        CpuUtilizationReading.Available(new CpuUtilizationSample(percent, Start));

    private static RamUsageReading Ram(ulong usedGib, ulong totalGib) =>
        RamUsageReading.Available(new RamUsageSample(
            usedGib * 1024UL * 1024 * 1024,
            totalGib * 1024UL * 1024 * 1024,
            Start));
}
