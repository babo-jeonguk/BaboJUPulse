namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Pure pointer-to-value mapping for a Settings threshold slider. The visual track
/// always spans the fixed track range; the mapped value is tick-rounded and clamped
/// to the slider's current legal range. Invalid geometry fails closed.
/// </summary>
public static class SettingsSliderPointerMap
{
    public static bool TryMapToValue(
        double pointerX,
        double trackWidth,
        double thumbWidth,
        bool isDirectionReversed,
        double trackMinimum,
        double trackMaximum,
        double legalMinimum,
        double legalMaximum,
        double tickFrequency,
        bool snapToTick,
        out double value)
    {
        value = 0d;
        if (!double.IsFinite(pointerX) ||
            !double.IsFinite(trackWidth) ||
            !double.IsFinite(thumbWidth) ||
            !double.IsFinite(trackMinimum) ||
            !double.IsFinite(trackMaximum) ||
            !double.IsFinite(legalMinimum) ||
            !double.IsFinite(legalMaximum))
        {
            return false;
        }

        if (trackWidth <= 0d ||
            thumbWidth <= 0d ||
            trackWidth <= thumbWidth ||
            trackMaximum <= trackMinimum ||
            legalMaximum < legalMinimum)
        {
            return false;
        }

        if (snapToTick &&
            (!double.IsFinite(tickFrequency) || tickFrequency <= 0d))
        {
            return false;
        }

        var usableWidth = trackWidth - thumbWidth;
        var normalized = Math.Clamp(
            (pointerX - (thumbWidth / 2d)) / usableWidth,
            0d,
            1d);
        if (isDirectionReversed)
        {
            normalized = 1d - normalized;
        }

        var mapped = trackMinimum + (normalized * (trackMaximum - trackMinimum));
        if (snapToTick)
        {
            mapped = legalMinimum + (Math.Round(
                (mapped - legalMinimum) / tickFrequency,
                MidpointRounding.AwayFromZero) * tickFrequency);
        }

        value = Math.Clamp(mapped, legalMinimum, legalMaximum);
        return double.IsFinite(value);
    }
}
