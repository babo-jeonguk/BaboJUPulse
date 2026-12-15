using System.Globalization;
using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class MetricVisualStateTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Expiry = TimeSpan.FromSeconds(3);
    private static readonly DisplayMetricId[] CustomOrder =
    [
        DisplayMetricId.GpuSharedMemory,
        DisplayMetricId.CpuUtilization,
        DisplayMetricId.RamUsage,
        DisplayMetricId.GpuUtilization,
        DisplayMetricId.GpuDedicatedMemory,
    ];

    [Fact]
    public void FreshZeroAndFractionalReadingsExposeMeters()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        viewModel.UpdateCpu(Cpu(0));
        viewModel.UpdateRam(Ram(1, 8));

        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);
        AssertMeter(cpu, 0d);
        Assert.Equal(MetricVisualState.Current, cpu.VisualState);
        Assert.Equal(PresentationTone.Normal, cpu.Tone);
        Assert.False(cpu.ShowInlineStatus);
        Assert.Equal(Start, cpu.ObservedAt);
        Assert.False(cpu.IsRetained);

        var ram = Row(viewModel, DisplayMetricId.RamUsage);
        AssertMeter(ram, 12.5d);
        Assert.Equal(MetricVisualState.Current, ram.VisualState);
        Assert.Equal(PresentationTone.Normal, ram.Tone);
        Assert.False(ram.ShowInlineStatus);
        Assert.Equal(Start, ram.ObservedAt);
        Assert.False(ram.IsRetained);
    }

    [Fact]
    public void InitialUnavailableReadingsHaveNoMeter()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);

        Assert.Equal(MetricVisualState.Starting, cpu.VisualState);
        Assert.Equal(PresentationTone.Normal, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.Null(cpu.MeterPercent);
        Assert.False(cpu.IsRetained);
        Assert.Null(cpu.ObservedAt);
        Assert.False(cpu.ShowInlineStatus);

        viewModel.UpdateCpu(CpuUtilizationReading.WarmingUp(null));
        Assert.Contains("Warming up", cpu.Value, StringComparison.Ordinal);
        Assert.Equal(MetricVisualState.WarmingUp, cpu.VisualState);
        Assert.False(cpu.HasMeter);
        Assert.Null(cpu.MeterPercent);
    }

    [Fact]
    public void ExactFreshnessBoundaryClearsMeterAndMarksRetainedStale()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);
        var ram = Row(viewModel, DisplayMetricId.RamUsage);

        time.Advance(Expiry - TimeSpan.FromTicks(1));
        viewModel.RefreshFreshness();
        AssertMeter(cpu, 7.5d);
        Assert.Equal(MetricVisualState.Current, cpu.VisualState);
        Assert.False(cpu.ShowInlineStatus);
        Assert.False(cpu.IsRetained);
        AssertMeter(ram, 25d);
        Assert.Equal(MetricVisualState.Current, ram.VisualState);

        time.Advance(TimeSpan.FromTicks(1));
        viewModel.RefreshFreshness();
        Assert.False(cpu.HasMeter);
        Assert.Null(cpu.MeterPercent);
        Assert.Equal(MetricVisualState.Stale, cpu.VisualState);
        Assert.Equal(PresentationTone.Stale, cpu.Tone);
        Assert.True(cpu.ShowInlineStatus);
        Assert.True(cpu.IsRetained);
        Assert.Equal(Start, cpu.ObservedAt);
        Assert.Equal("Stale", cpu.Value);

        Assert.False(ram.HasMeter);
        Assert.Null(ram.MeterPercent);
        Assert.Equal(MetricVisualState.Stale, ram.VisualState);
        Assert.Equal(PresentationTone.Stale, ram.Tone);
        Assert.True(ram.ShowInlineStatus);
        Assert.True(ram.IsRetained);
        Assert.Equal(Start, ram.ObservedAt);
    }

    [Fact]
    public void CpuWarmUpIsExplicitWithAndWithoutRetainedSample()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var retained = new CpuUtilizationSample(7.5, Start.AddSeconds(-10));
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);

        viewModel.UpdateCpu(CpuUtilizationReading.WarmingUp(null));
        Assert.Equal(MetricVisualState.WarmingUp, cpu.VisualState);
        Assert.Equal(PresentationTone.Normal, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.False(cpu.IsRetained);
        Assert.Null(cpu.ObservedAt);
        Assert.True(cpu.ShowInlineStatus);

        viewModel.UpdateCpu(CpuUtilizationReading.WarmingUp(retained));
        Assert.Equal(MetricVisualState.WarmingUp, cpu.VisualState);
        Assert.False(cpu.HasMeter);
        Assert.True(cpu.IsRetained);
        Assert.Equal(retained.ObservedAt, cpu.ObservedAt);
    }

    [Fact]
    public void CpuUnsupportedAndFailureStatesAreExplicitWithAndWithoutRetainedSample()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var retained = new CpuUtilizationSample(9.5, Start.AddSeconds(-10));
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);

        viewModel.UpdateCpu(CpuUtilizationReading.Unsupported(null));
        Assert.Equal(MetricVisualState.Unsupported, cpu.VisualState);
        Assert.Equal(PresentationTone.Caution, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.False(cpu.IsRetained);
        Assert.Null(cpu.ObservedAt);
        Assert.True(cpu.ShowInlineStatus);

        viewModel.UpdateCpu(CpuUtilizationReading.Unsupported(retained));
        Assert.Equal(MetricVisualState.Unsupported, cpu.VisualState);
        Assert.Equal(PresentationTone.Caution, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.True(cpu.IsRetained);
        Assert.Equal(retained.ObservedAt, cpu.ObservedAt);

        viewModel.UpdateCpu(CpuUtilizationReading.Failed(null));
        Assert.Equal(MetricVisualState.Unavailable, cpu.VisualState);
        Assert.Equal(PresentationTone.Caution, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.False(cpu.IsRetained);
        Assert.Null(cpu.ObservedAt);

        viewModel.UpdateCpu(CpuUtilizationReading.Failed(retained));
        Assert.Equal(MetricVisualState.Unavailable, cpu.VisualState);
        Assert.Equal(PresentationTone.Caution, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.True(cpu.IsRetained);
        Assert.Equal(retained.ObservedAt, cpu.ObservedAt);
    }

    [Fact]
    public void RamFailureIsExplicitWithAndWithoutRetainedSample()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        var retained = new RamUsageSample(
            1UL * 1024 * 1024 * 1024,
            8UL * 1024 * 1024 * 1024,
            Start.AddSeconds(-10));
        var ram = Row(viewModel, DisplayMetricId.RamUsage);

        viewModel.UpdateRam(RamUsageReading.Failed(null));
        Assert.Equal(MetricVisualState.Unavailable, ram.VisualState);
        Assert.Equal(PresentationTone.Caution, ram.Tone);
        Assert.False(ram.HasMeter);
        Assert.False(ram.IsRetained);
        Assert.Null(ram.ObservedAt);
        Assert.True(ram.ShowInlineStatus);

        viewModel.UpdateRam(RamUsageReading.Failed(retained));
        Assert.Equal(MetricVisualState.Unavailable, ram.VisualState);
        Assert.Equal(PresentationTone.Caution, ram.Tone);
        Assert.False(ram.HasMeter);
        Assert.True(ram.IsRetained);
        Assert.Equal(retained.ObservedAt, ram.ObservedAt);
    }

    [Fact]
    public void HiddenMetricAgesWhileHiddenAndKeepsOrderWhenShown()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        HideCpu(viewModel);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));
        Assert.DoesNotContain(
            viewModel.Metrics.VisibleMetrics,
            metric => metric.Id == DisplayMetricId.CpuUtilization);

        time.Advance(Expiry);
        viewModel.RefreshFreshness();
        ShowInCustomOrder(viewModel);

        Assert.Equal(
            CustomOrder,
            viewModel.Metrics.VisibleMetrics.Select(metric => metric.Id));
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);
        Assert.Equal("Stale", cpu.Value);
        Assert.Equal(MetricVisualState.Stale, cpu.VisualState);
        Assert.Equal(PresentationTone.Stale, cpu.Tone);
        Assert.False(cpu.HasMeter);
        Assert.True(cpu.IsRetained);
        Assert.Equal(Start, cpu.ObservedAt);
    }

    [Fact]
    public void UpdateRaisesNotificationsForTypedVisualProperties()
    {
        var row = new MetricRowViewModel(DisplayMetricId.CpuUtilization);
        var changes = new List<string?>();
        row.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        row.Update(new MetricRowState(
            "CPU",
            "7.5%",
            string.Empty,
            "Observed 12:00:00",
            string.Empty,
            "CPU utilization 7.5 percent")
        {
            MeterPercent = 7.5,
            VisualState = MetricVisualState.Current,
            ObservedAt = Start,
            IsRetained = false,
        });
        row.Update(new MetricRowState(
            "CPU",
            "Stale",
            string.Empty,
            "No current CPU reading.",
            "Last sample 7.5% (stale)",
            "CPU utilization stale")
        {
            MeterPercent = null,
            VisualState = MetricVisualState.Stale,
            ObservedAt = Start,
            IsRetained = true,
        });

        Assert.Contains(nameof(MetricRowViewModel.MeterPercent), changes);
        Assert.Contains(nameof(MetricRowViewModel.HasMeter), changes);
        Assert.Contains(nameof(MetricRowViewModel.VisualState), changes);
        Assert.Contains(nameof(MetricRowViewModel.Tone), changes);
        Assert.Contains(nameof(MetricRowViewModel.ShowInlineStatus), changes);
        Assert.Contains(nameof(MetricRowViewModel.ObservedAt), changes);
        Assert.Contains(nameof(MetricRowViewModel.IsRetained), changes);
    }

    [Fact]
    public void MeterNormalizationClampsFiniteValuesAndRejectsNonFiniteValues()
    {
        var row = new MetricRowViewModel(DisplayMetricId.CpuUtilization);

        row.Update(StateWithMeter(double.NaN));
        Assert.False(row.HasMeter);
        Assert.Null(row.MeterPercent);

        row.Update(StateWithMeter(double.PositiveInfinity));
        Assert.False(row.HasMeter);
        Assert.Null(row.MeterPercent);

        row.Update(StateWithMeter(-5));
        AssertMeter(row, 0d);

        row.Update(StateWithMeter(150));
        AssertMeter(row, 100d);

        row.Update(StateWithMeter(null));
        Assert.False(row.HasMeter);
        Assert.Null(row.MeterPercent);
    }

    [Fact]
    public void MetricRowStateKeepsSixArgumentConstructorAndDeconstruction()
    {
        var state = new MetricRowState(
            "CPU",
            "7.5%",
            "detail",
            "status",
            "retained",
            "accessible");

        var (label, value, detail, status, retained, accessible) = state;
        Assert.Equal("CPU", label);
        Assert.Equal("7.5%", value);
        Assert.Equal("detail", detail);
        Assert.Equal("status", status);
        Assert.Equal("retained", retained);
        Assert.Equal("accessible", accessible);
        Assert.Null(state.MeterPercent);
        Assert.Equal(MetricVisualState.Starting, state.VisualState);
        Assert.Null(state.ObservedAt);
        Assert.False(state.IsRetained);

        var typed = state with
        {
            MeterPercent = 42.5,
            VisualState = MetricVisualState.Current,
            ObservedAt = Start,
            IsRetained = true,
        };
        Assert.Equal(42.5, typed.MeterPercent);
        Assert.Equal(MetricVisualState.Current, typed.VisualState);
        Assert.Equal(Start, typed.ObservedAt);
        Assert.True(typed.IsRetained);
        Assert.NotEqual(state, typed);
    }

    [Fact]
    public void LegacyCpuAndRamStringsRemainUnchanged()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = CreateViewModel(time);
        viewModel.UpdateCpu(Cpu(7.5));
        viewModel.UpdateRam(Ram(4, 16));

        var clock = Start.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        var cpu = Row(viewModel, DisplayMetricId.CpuUtilization);
        Assert.Equal("CPU", cpu.Label);
        Assert.Equal("7.5%", cpu.Value);
        Assert.Empty(cpu.Detail);
        Assert.Equal($"Observed {clock}", cpu.Status);
        Assert.Empty(cpu.Retained);
        Assert.Equal(
            string.Create(CultureInfo.CurrentCulture, $"CPU utilization 7.5 percent, observed {clock}"),
            cpu.AccessibleName);

        var ram = Row(viewModel, DisplayMetricId.RamUsage);
        Assert.Equal("RAM", ram.Label);
        Assert.Equal("25.0%", ram.Value);
        Assert.Equal("4.0 / 16.0 GiB used", ram.Detail);
        Assert.Equal($"Observed {clock}", ram.Status);
        Assert.Empty(ram.Retained);
        Assert.Equal(
            string.Create(
                CultureInfo.CurrentCulture,
                $"RAM usage 25.0 percent, 4.0 of 16.0 GiB used, observed {clock}"),
            ram.AccessibleName);
        Assert.Equal("BaboJUPulse  CPU 7.5%  RAM 25.0%  GPU n/a", viewModel.TrayText);
    }

    private static TrayPopupViewModel CreateViewModel(ManualTimeProvider time) =>
        new(time, Expiry);

    private static MetricRowViewModel Row(TrayPopupViewModel viewModel, DisplayMetricId id) =>
        viewModel.Metrics.VisibleMetrics.Single(metric => metric.Id == id);

    private static void AssertMeter(MetricRowViewModel row, double expected)
    {
        Assert.True(row.HasMeter);
        Assert.True(row.MeterPercent.HasValue);
        Assert.Equal(expected, row.MeterPercent.Value);
    }

    private static MetricRowState StateWithMeter(double? meterPercent) =>
        new("CPU", "7.5%", string.Empty, "Observed 12:00:00", string.Empty, "CPU utilization")
        {
            MeterPercent = meterPercent,
            VisualState = MetricVisualState.Current,
            ObservedAt = Start,
            IsRetained = false,
        };

    private static void HideCpu(TrayPopupViewModel viewModel) =>
        viewModel.ApplyDisplayPreferences(
            Preferences(
                (DisplayMetricId.CpuUtilization, false),
                (DisplayMetricId.GpuUtilization, true),
                (DisplayMetricId.GpuDedicatedMemory, true),
                (DisplayMetricId.GpuSharedMemory, true),
                (DisplayMetricId.RamUsage, true)),
            useLegacyTooltipOrder: false);

    private static void ShowInCustomOrder(TrayPopupViewModel viewModel) =>
        viewModel.ApplyDisplayPreferences(
            Preferences(
                (DisplayMetricId.GpuSharedMemory, true),
                (DisplayMetricId.CpuUtilization, true),
                (DisplayMetricId.RamUsage, true),
                (DisplayMetricId.GpuUtilization, true),
                (DisplayMetricId.GpuDedicatedMemory, true)),
            useLegacyTooltipOrder: false);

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
}
