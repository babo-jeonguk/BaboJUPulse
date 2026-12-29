using BaboJUPulse.Core.Presentation.SharedUi.SharedVisuals;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

/// <summary>
/// The compact monthly quota line, measured as percentage used like the shorter windows.
/// A missing percentage leaves the line visible with its display text and detail, while
/// zero used is a valid meter value.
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
