using System.Globalization;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class GpuMetricVisualStateTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan CpuRamExpiry = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan GpuExpiry = TimeSpan.FromSeconds(6);

    [Fact]
    public void FreshGpuReadingsExposeMetersAndExcludeSharedRow()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            dedicatedUsed: 128 * GpuTestSupport.Mebibyte,
            dedicatedCapacity: 1024 * GpuTestSupport.Mebibyte,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        var utilization = Row(viewModel, DisplayMetricId.GpuUtilization);
        AssertMeter(utilization, 38.2d);
        Assert.Equal(MetricVisualState.Current, utilization.VisualState);
        Assert.Equal(PresentationTone.Normal, utilization.Tone);
        Assert.False(utilization.ShowInlineStatus);
        Assert.Equal(Start, utilization.ObservedAt);
        Assert.False(utilization.IsRetained);

        var dedicated = Row(viewModel, DisplayMetricId.GpuDedicatedMemory);
        AssertMeter(dedicated, 12.5d);
        Assert.Equal(MetricVisualState.Current, dedicated.VisualState);
        Assert.Equal("12.5%", dedicated.Value);
        Assert.Contains("Dedicated 128.0 MiB / 1.0 GiB (12.5%)", dedicated.Detail, StringComparison.Ordinal);
        Assert.Equal(Start, dedicated.ObservedAt);
        Assert.False(dedicated.IsRetained);

        Assert.Equal(4, viewModel.Metrics.VisibleMetrics.Count);
        Assert.DoesNotContain(
            viewModel.Metrics.VisibleMetrics,
            metric => metric.Id == DisplayMetricId.GpuSharedMemory);
    }

    [Fact]
    public void GpuAvailabilityStatesStayPerRowWithOptionalRetainedSamples()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var retainedAt = Start.AddSeconds(-10);
        var retained = new GpuMetricsReading(
            "Intel UHD Graphics",
            GpuUtilizationReading.WarmingUp(new GpuUtilizationSample(42, retainedAt)),
            GpuDedicatedMemoryReading.Unsupported(
                GpuUnavailableReason.CounterUnavailable,
                new GpuDedicatedMemorySample(
                    128 * GpuTestSupport.Mebibyte,
                    1024 * GpuTestSupport.Mebibyte,
                    retainedAt)),
            GpuSharedMemoryReading.Unavailable(GpuUnavailableReason.CounterUnavailable, null));

        viewModel.UpdateGpu(retained);

        var utilization = Row(viewModel, DisplayMetricId.GpuUtilization);
        Assert.Equal(MetricVisualState.WarmingUp, utilization.VisualState);
        Assert.False(utilization.HasMeter);
        Assert.True(utilization.IsRetained);
        Assert.Equal(retainedAt, utilization.ObservedAt);

        var dedicated = Row(viewModel, DisplayMetricId.GpuDedicatedMemory);
        Assert.Equal(MetricVisualState.Unsupported, dedicated.VisualState);
        Assert.Equal(PresentationTone.Caution, dedicated.Tone);
        Assert.False(dedicated.HasMeter);
        Assert.True(dedicated.IsRetained);
        Assert.Equal(retainedAt, dedicated.ObservedAt);
        Assert.True(dedicated.ShowInlineStatus);
        Assert.Equal("Unsupported", dedicated.Value);

        viewModel.UpdateGpu(GpuTestSupport.GpuUnsupported(GpuUnavailableReason.NoHardwareAdapter));
        Assert.Equal(MetricVisualState.Unsupported, utilization.VisualState);
        Assert.False(utilization.IsRetained);
        Assert.Null(utilization.ObservedAt);
        Assert.Equal(MetricVisualState.Unsupported, dedicated.VisualState);
        Assert.False(dedicated.IsRetained);
        Assert.Equal("Unsupported", dedicated.Value);
    }

    [Fact]
    public void DedicatedGpuMemoryMeterRequiresPositiveCapacityAndPercentage()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var dedicated = Row(viewModel, DisplayMetricId.GpuDedicatedMemory);

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            10,
            dedicatedUsed: 128 * GpuTestSupport.Mebibyte,
            dedicatedCapacity: 1024 * GpuTestSupport.Mebibyte,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));
        AssertMeter(dedicated, 12.5d);
        Assert.Equal(MetricVisualState.Current, dedicated.VisualState);
        Assert.Equal("12.5%", dedicated.Value);
        Assert.False(dedicated.IsRetained);

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            10,
            dedicatedUsed: 0,
            dedicatedCapacity: 0,
            sharedUsed: 0));
        Assert.False(dedicated.HasMeter);
        Assert.Null(dedicated.MeterPercent);
        Assert.Equal(MetricVisualState.Current, dedicated.VisualState);
        Assert.Equal("Capacity unknown", dedicated.Value);
        Assert.Equal(Start, dedicated.ObservedAt);

        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            10,
            dedicatedUsed: 2 * GpuTestSupport.Gibibyte,
            dedicatedCapacity: 1 * GpuTestSupport.Gibibyte,
            sharedUsed: 0));
        Assert.False(dedicated.HasMeter);
        Assert.Null(dedicated.MeterPercent);
        Assert.Equal(MetricVisualState.Current, dedicated.VisualState);
        Assert.Equal("Unavailable", dedicated.Value);
    }

    [Fact]
    public void GpuRowsTrackFreshnessAndSaturationIndependently()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var staleAt = Start.AddSeconds(-10);
        var reading = new GpuMetricsReading(
            "Intel UHD Graphics",
            GpuUtilizationReading.Available(new GpuUtilizationSample(101.5, Start)),
            GpuDedicatedMemoryReading.Available(new GpuDedicatedMemorySample(
                512 * GpuTestSupport.Mebibyte,
                1024 * GpuTestSupport.Mebibyte,
                staleAt)),
            GpuSharedMemoryReading.Available(new GpuSharedMemorySample(
                256 * GpuTestSupport.Mebibyte,
                Start)));

        viewModel.UpdateGpu(reading);

        var utilization = Row(viewModel, DisplayMetricId.GpuUtilization);
        AssertMeter(utilization, 100d);
        Assert.Equal(MetricVisualState.Saturated, utilization.VisualState);
        Assert.Equal(PresentationTone.Critical, utilization.Tone);
        Assert.Equal("100%", utilization.CompactValue);
        Assert.True(utilization.ShowInlineStatus);
        Assert.Equal(Start, utilization.ObservedAt);
        Assert.False(utilization.IsRetained);
        Assert.Equal("101.5% (sat.)", utilization.Value);

        var dedicated = Row(viewModel, DisplayMetricId.GpuDedicatedMemory);
        Assert.False(dedicated.HasMeter);
        Assert.Null(dedicated.MeterPercent);
        Assert.Equal(MetricVisualState.Stale, dedicated.VisualState);
        Assert.Equal(PresentationTone.Stale, dedicated.Tone);
        Assert.Equal("Stale", dedicated.Value);
        Assert.Equal("Stale", dedicated.CompactValue);
        Assert.True(dedicated.ShowInlineStatus);
        Assert.Equal(staleAt, dedicated.ObservedAt);
        Assert.True(dedicated.IsRetained);
    }

    [Fact]
    public void LegacyGpuStringsRemainUnchanged()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        viewModel.UpdateGpu(GpuTestSupport.GpuAvailable(
            38.2,
            dedicatedUsed: 128 * GpuTestSupport.Mebibyte,
            dedicatedCapacity: 1024 * GpuTestSupport.Mebibyte,
            sharedUsed: 512 * GpuTestSupport.Mebibyte));

        var clock = Start.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        Assert.Equal("38.2%", viewModel.GpuValue);
        Assert.Equal(
            "Dedicated 128.0 MiB / 1.0 GiB (12.5%)\nShared 512.0 MiB",
            viewModel.GpuDetail);
        Assert.Equal(
            $"Utilization observed {clock} · Dedicated observed {clock} · Shared observed {clock}",
            viewModel.GpuStatus);
        Assert.Equal("BaboJUPulse  CPU n/a  RAM n/a  GPU 38.2%", viewModel.TrayText);

        var utilization = Row(viewModel, DisplayMetricId.GpuUtilization);
        Assert.Equal("GPU utilization", utilization.Label);
        Assert.Equal("38.2%", utilization.Value);
        Assert.Equal("Intel UHD Graphics", utilization.Detail);
        Assert.Equal($"Utilization observed {clock}", utilization.Status);
        Assert.Empty(utilization.Retained);
        Assert.Equal(
            $"Intel UHD Graphics. GPU utilization. 38.2%. Utilization observed {clock}",
            utilization.AccessibleName);

        var dedicated = Row(viewModel, DisplayMetricId.GpuDedicatedMemory);
        Assert.Equal("Dedicated GPU memory", dedicated.Label);
        Assert.Equal("12.5%", dedicated.Value);
        Assert.Equal(
            "Intel UHD Graphics\nDedicated 128.0 MiB / 1.0 GiB (12.5%)",
            dedicated.Detail);
        Assert.Equal($"Dedicated observed {clock}", dedicated.Status);
        Assert.Empty(dedicated.Retained);
        Assert.Equal(
            $"Intel UHD Graphics. Dedicated GPU memory. Dedicated 128.0 MiB / 1.0 GiB (12.5%). Dedicated observed {clock}",
            dedicated.AccessibleName);
        Assert.Contains("Shared 512.0 MiB", viewModel.GpuDetail, StringComparison.Ordinal);
    }

    private static TrayPopupViewModel CreateViewModel(ManualTimeProvider time) =>
        new(time, CpuRamExpiry, GpuExpiry);

    private static MetricRowViewModel Row(TrayPopupViewModel viewModel, DisplayMetricId id) =>
        viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == id);

    private static void AssertMeter(MetricRowViewModel row, double expected)
    {
        Assert.True(row.HasMeter);
        Assert.True(row.MeterPercent.HasValue);
        Assert.Equal(expected, row.MeterPercent.Value);
    }
}
