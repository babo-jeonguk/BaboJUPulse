namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

/// <summary>
/// Normalizes sampled hardware percentages for display meters. Non-finite values are
/// unavailable rather than clamped into a plausible-looking number.
/// </summary>
internal static class MetricPercentage
{
    internal static double? Normalize(double? value) =>
        value is double percent && double.IsFinite(percent)
            ? Math.Clamp(percent, 0d, 100d)
            : null;
}
