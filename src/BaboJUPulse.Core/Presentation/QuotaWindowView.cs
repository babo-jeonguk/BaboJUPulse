using System.Globalization;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Presentation fields for one provider-defined quota window. The key is retained for
/// identity, while the label is only a display choice. A consumed percentage may show
/// an explicitly derived remaining complement; an amount never becomes a percentage.
/// A window whose reset time has passed is shown as expired rather than current.
/// </summary>
public sealed record QuotaWindowView
{
    private QuotaWindowView(QuotaWindow window, DateTimeOffset now, bool allowCurrentMeter)
    {
        Key = window.Key;
        Label = window.Label ?? window.Key;
        Direction = window.Direction;
        ValueKind = window.ValueKind;
        IsExpired = window.ResetsAt is { } reset && reset <= now;
        ValueText = IsExpired ? "Expired" : FormatValue(window);
        RemainingText = !IsExpired && window.TryGetDerivedRemainingPercent(out var remaining)
            ? string.Create(CultureInfo.CurrentCulture, $"{remaining:0.#}% remaining")
            : string.Empty;
        ResetText = window.ResetsAt is { } resetsAt
            ? IsExpired
                ? string.Create(CultureInfo.CurrentCulture, $"Reset time passed ({resetsAt.ToLocalTime():g})")
                : string.Create(CultureInfo.CurrentCulture, $"Resets {resetsAt.ToLocalTime():g}")
            : "Reset time unavailable";
        DurationText = window.Duration is { } duration
            ? string.Create(CultureInfo.CurrentCulture, $"{FormatDuration(duration)} window")
            : string.Empty;
        AccessibleName = BuildAccessibleName(window, IsExpired);
        IsHistorical = !allowCurrentMeter;
        MeterPercent = ComputeMeterPercent(window, allowCurrentMeter, IsExpired);
        Tone = ComputeTone(IsExpired, IsHistorical, MeterPercent);
        MeterStatusText = ComputeMeterStatusText(IsExpired, IsHistorical, MeterPercent);
        MeterAccessibleName = MeterPercent is double meterRemaining
            ? string.Create(CultureInfo.CurrentCulture, $"{Label}, {meterRemaining:0.#}% remaining")
            : string.Empty;
    }

    public string Key { get; }

    public string Label { get; }

    public QuotaWindowDirection Direction { get; }

    public QuotaWindowValueKind ValueKind { get; }

    public string ValueText { get; }

    public string RemainingText { get; }

    public string ResetText { get; }

    public string DurationText { get; }

    public string AccessibleName { get; }

    public bool IsExpired { get; }

    public double? MeterPercent { get; }

    public bool HasMeter => MeterPercent.HasValue;

    public bool IsHistorical { get; }

    public PresentationTone Tone { get; }

    public string MeterStatusText { get; }

    public bool HasMeterStatus => !string.IsNullOrEmpty(MeterStatusText);

    public string MeterAccessibleName { get; }

    public static QuotaWindowView From(QuotaWindow window, DateTimeOffset now) =>
        From(window, now, allowCurrentMeter: true);

    internal static QuotaWindowView From(QuotaWindow window, DateTimeOffset now, bool allowCurrentMeter)
    {
        ArgumentNullException.ThrowIfNull(window);
        return new QuotaWindowView(window, now, allowCurrentMeter);
    }

    private static double? ComputeMeterPercent(QuotaWindow window, bool allowCurrentMeter, bool isExpired)
    {
        if (!allowCurrentMeter || isExpired || window.ValueKind != QuotaWindowValueKind.Percent)
        {
            return null;
        }

        return window.Direction switch
        {
            QuotaWindowDirection.Consumed when window.TryGetDerivedRemainingPercent(out var derived) =>
                MetricPercentage.Normalize((double)derived),
            QuotaWindowDirection.Remaining =>
                MetricPercentage.Normalize((double)window.Value),
            _ => null,
        };
    }

    private static PresentationTone ComputeTone(bool isExpired, bool isHistorical, double? meterPercent)
    {
        if (isExpired || isHistorical)
        {
            return PresentationTone.Stale;
        }

        if (meterPercent is double remaining)
        {
            if (remaining <= 0d)
            {
                return PresentationTone.Critical;
            }

            if (remaining <= 10d)
            {
                return PresentationTone.Caution;
            }

            return PresentationTone.Healthy;
        }

        return PresentationTone.Normal;
    }

    private static string ComputeMeterStatusText(bool isExpired, bool isHistorical, double? meterPercent)
    {
        if (isExpired)
        {
            return "Expired";
        }

        if (isHistorical)
        {
            return "Historical";
        }

        if (meterPercent is double remaining)
        {
            if (remaining <= 0d)
            {
                return "Exhausted";
            }

            if (remaining <= 10d)
            {
                return "Low remaining";
            }
        }

        return string.Empty;
    }

    private static string FormatValue(QuotaWindow window)
    {
        var direction = window.Direction == QuotaWindowDirection.Consumed ? "used" : "remaining";
        return window.ValueKind == QuotaWindowValueKind.Percent
            ? string.Create(CultureInfo.CurrentCulture, $"{window.Value:0.#}% {direction}")
            : string.Create(CultureInfo.CurrentCulture, $"{window.Value:0.##} {window.Unit} {direction}");
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalDays >= 1d && duration.TotalDays == Math.Floor(duration.TotalDays))
        {
            return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalDays:0} d");
        }

        if (duration.TotalHours >= 1d && duration.TotalMinutes % 60d == 0d)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalHours:0} h");
        }

        return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalMinutes:0} min");
    }

    private static string BuildAccessibleName(QuotaWindow window, bool isExpired)
    {
        var parts = new List<string>(4)
        {
            window.Label ?? window.Key,
        };

        if (isExpired)
        {
            parts.Add("expired; its reset time has passed");
        }
        else
        {
            parts.Add(FormatValue(window));
            if (window.TryGetDerivedRemainingPercent(out var remaining))
            {
                parts.Add(string.Create(CultureInfo.CurrentCulture, $"{remaining:0.#}% remaining"));
            }
        }

        if (window.ResetsAt is { } resetsAt)
        {
            parts.Add(isExpired
                ? string.Create(CultureInfo.CurrentCulture, $"reset time passed {resetsAt.ToLocalTime():g}")
                : string.Create(CultureInfo.CurrentCulture, $"resets {resetsAt.ToLocalTime():g}"));
        }

        if (window.Duration is { } duration)
        {
            parts.Add(string.Create(CultureInfo.CurrentCulture, $"{FormatDuration(duration)} window"));
        }

        return string.Join(". ", parts);
    }
}
