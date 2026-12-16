using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class MetricRowCompactPresentationTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(54.9d, PresentationTone.Normal)]
    [InlineData(55.0d, PresentationTone.Caution)]
    [InlineData(84.9d, PresentationTone.Caution)]
    [InlineData(85.0d, PresentationTone.Critical)]
    public void CurrentRowsUseThe55And85ToneBoundaries(double percent, PresentationTone expected)
    {
        var row = RowWith(DisplayMetricId.CpuUtilization, percent, MetricVisualState.Current);

        Assert.Equal(expected, row.Tone);
    }

    [Fact]
    public void SaturatedRowsUseCriticalToneAndCompactFullPercentage()
    {
        var row = RowWith(DisplayMetricId.GpuUtilization, 100d, MetricVisualState.Saturated);

        Assert.Equal(PresentationTone.Critical, row.Tone);
        Assert.Equal("100%", row.CompactValue);
    }

    [Theory]
    [InlineData(DisplayMetricId.CpuUtilization, "CPU")]
    [InlineData(DisplayMetricId.RamUsage, "RAM")]
    [InlineData(DisplayMetricId.GpuUtilization, "GPU")]
    [InlineData(DisplayMetricId.GpuDedicatedMemory, "GPU DED")]
    public void ShortLabelsUseCompactGlossaryNames(DisplayMetricId id, string expected)
    {
        var row = new MetricRowViewModel(id);

        Assert.Equal(expected, row.ShortLabel);
        Assert.DoesNotContain("VRAM", row.ShortLabel, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CompactValueRoundsCurrentPercentageAndKeepsExplicitStatuses()
    {
        var current = RowWith(DisplayMetricId.RamUsage, 7.5d, MetricVisualState.Current);
        Assert.Equal("8%", current.CompactValue);

        var stale = RowWith(DisplayMetricId.RamUsage, null, MetricVisualState.Stale);
        Assert.Equal("Stale", stale.CompactValue);
        Assert.Equal(PresentationTone.Stale, stale.Tone);

        var warming = RowWith(DisplayMetricId.CpuUtilization, null, MetricVisualState.WarmingUp);
        Assert.Equal("Warming", warming.CompactValue);

        var unavailable = RowWith(DisplayMetricId.CpuUtilization, null, MetricVisualState.Unavailable);
        Assert.Equal("N/A", unavailable.CompactValue);
        Assert.Equal(PresentationTone.Caution, unavailable.Tone);
        Assert.False(unavailable.HasMeter);

        var unsupported = RowWith(DisplayMetricId.GpuUtilization, null, MetricVisualState.Unsupported);
        Assert.Equal("N/A", unsupported.CompactValue);
        Assert.Equal(PresentationTone.Caution, unsupported.Tone);
        Assert.False(unsupported.HasMeter);
    }

    [Fact]
    public void TooltipTextCombinesLabelValueDetailStatusAndRetainedInfo()
    {
        var row = new MetricRowViewModel(DisplayMetricId.GpuDedicatedMemory);
        row.Update(new MetricRowState(
            "Dedicated GPU memory",
            "53%",
            "Intel UHD Graphics\nDedicated 4.2 GiB / 8.0 GiB (52.5%)",
            "Dedicated observed 12:00:00",
            "Last sample 4.2 GiB at 11:59:00 (stale)",
            "Accessible")
        {
            MeterPercent = 52.5d,
            VisualState = MetricVisualState.Stale,
            ObservedAt = Start,
            IsRetained = true,
        });

        var tooltip = row.TooltipText;

        Assert.Contains("Dedicated GPU memory: 53%", tooltip, StringComparison.Ordinal);
        Assert.Contains("Intel UHD Graphics", tooltip, StringComparison.Ordinal);
        Assert.Contains("Dedicated 4.2 GiB / 8.0 GiB (52.5%)", tooltip, StringComparison.Ordinal);
        Assert.Contains("Dedicated observed 12:00:00", tooltip, StringComparison.Ordinal);
        Assert.Contains("Last sample 4.2 GiB at 11:59:00 (stale)", tooltip, StringComparison.Ordinal);
    }

    private static MetricRowViewModel RowWith(
        DisplayMetricId id,
        double? meterPercent,
        MetricVisualState visualState)
    {
        var row = new MetricRowViewModel(id);
        row.Update(new MetricRowState(
            DisplayMetricIds.FormatLabel(id),
            meterPercent is null ? "Value" : "7.5%",
            string.Empty,
            "Status",
            string.Empty,
            "Accessible")
        {
            MeterPercent = meterPercent,
            VisualState = visualState,
            ObservedAt = Start,
            IsRetained = visualState == MetricVisualState.Stale,
        });
        return row;
    }
}
