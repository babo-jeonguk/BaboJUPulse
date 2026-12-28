using BaboJUPulse.Core.Presentation.Settings;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsSliderPointerMapTests
{
    [Fact]
    public void PointerMappingUsesFixedTrackScaleThenClampsToLegalBounds()
    {
        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 55d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 50d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var middle));
        Assert.Equal(50d, middle);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 75d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 50d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var fixedPosition));
        Assert.Equal(70d, fixedPosition);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: -100d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 50d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var clampedLow));
        Assert.Equal(50d, clampedLow);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 1000d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 50d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var clampedHigh));
        Assert.Equal(100d, clampedHigh);
    }

    [Fact]
    public void PointerMappingRoundsHalfwayTicksAndSupportsReversedTrack()
    {
        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 55.5d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 0d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var halfUp));
        Assert.Equal(51d, halfUp);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 55.49d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 0d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var belowHalf));
        Assert.Equal(50d, belowHalf);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 5d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: true,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 0d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var reversedLeft));
        Assert.Equal(100d, reversedLeft);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 105d,
            trackWidth: 110d,
            thumbWidth: 10d,
            isDirectionReversed: true,
            trackMinimum: 0d,
            trackMaximum: 100d,
            legalMinimum: 0d,
            legalMaximum: 100d,
            tickFrequency: 1d,
            snapToTick: true,
            out var reversedRight));
        Assert.Equal(0d, reversedRight);
    }

    [Fact]
    public void PointerMappingSupportsLegalSingletonAndFixedQuotaTrack()
    {
        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 80d,
            trackWidth: 120d,
            thumbWidth: 14d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 99d,
            legalMinimum: 0d,
            legalMaximum: 0d,
            tickFrequency: 1d,
            snapToTick: true,
            out var singleton));
        Assert.Equal(0d, singleton);

        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            pointerX: 60d,
            trackWidth: 120d,
            thumbWidth: 14d,
            isDirectionReversed: false,
            trackMinimum: 0d,
            trackMaximum: 99d,
            legalMinimum: 0d,
            legalMaximum: 99d,
            tickFrequency: 1d,
            snapToTick: true,
            out var fixedQuotaTrack));
        Assert.Equal(50d, fixedQuotaTrack);
    }

    [Fact]
    public void PointerMappingFailsClosedOnInvalidGeometry()
    {
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            double.NaN, 110d, 10d, false, 0d, 100d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, double.PositiveInfinity, 10d, false, 0d, 100d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 0d, 10d, false, 0d, 100d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 0d, false, 0d, 100d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 10d, 10d, false, 0d, 100d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 8d, 10d, false, 0d, 100d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 5d, 5d, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 0d, double.NaN, 0d, 100d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 0d, 100d, 60d, 50d, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 0d, 100d, 0d, double.NaN, 1d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 0d, 100d, 0d, 100d, 0d, true, out _));
        Assert.False(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 0d, 100d, 0d, 100d, double.NaN, true, out _));
        Assert.True(SettingsSliderPointerMap.TryMapToValue(
            55d, 110d, 10d, false, 0d, 100d, 0d, 100d, double.NaN, false, out var unsnapped));
        Assert.Equal(50d, unsnapped);
    }
}
