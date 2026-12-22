namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// The compact monthly quota line. A missing percentage leaves the line visible
/// with its display text and detail, while zero remaining is a valid meter value.
/// </summary>
public sealed record MonthlyQuotaMeter(
    string Label,
    double? RemainingPercent,
    string PercentText,
    PresentationTone Tone,
    string DetailText)
{
    public bool HasMeter => RemainingPercent.HasValue;
}
