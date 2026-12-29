using BaboJUPulse.Core.Presentation.SharedUi.SharedVisuals;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

/// <summary>A missing percentage keeps the line visible with its text. Zero used is a valid value.</summary>
public sealed record MonthlyQuotaMeter(
    string Label,
    double? UsedPercent,
    string PercentText,
    PresentationTone Tone,
    string DetailText)
{
    public bool HasMeter => UsedPercent.HasValue;
}
