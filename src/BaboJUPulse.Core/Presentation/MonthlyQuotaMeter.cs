namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// The compact monthly quota line, measured as percentage used like the shorter windows.
/// A missing percentage leaves the line visible with its display text and detail, while
/// zero used is a valid meter value. The remaining percentage appears only in the detail.
/// </summary>
public sealed record MonthlyQuotaMeter(
    string Label,
    double? UsedPercent,
    string PercentText,
    PresentationTone Tone,
    string DetailText)
{
    public bool HasMeter => UsedPercent.HasValue;
}
