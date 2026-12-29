namespace BaboJUPulse.Core.Presentation.SharedUi.SharedVisuals;

/// <summary>
/// Maps a consumed metric percentage to the shared presentation tone scale used by
/// compact system metric gauges and quota rows.
/// </summary>
public static class UsageColorScale
{
    public const double CautionThresholdPercent = 55.0;
    public const double CriticalThresholdPercent = 85.0;

    public static PresentationTone GetTone(double percent)
    {
        if (percent >= CriticalThresholdPercent)
        {
            return PresentationTone.Critical;
        }

        return percent >= CautionThresholdPercent
            ? PresentationTone.Caution
            : PresentationTone.Normal;
    }
}
