namespace BaboJUPulse.Core.Presentation.Popup.Metrics;

internal static class MetricPercentage
{
    internal static double? Normalize(double? value) =>
        value is double percent && double.IsFinite(percent)
            ? Math.Clamp(percent, 0d, 100d)
            : null;
}
