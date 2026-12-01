using System.Globalization;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Presentation fields for one provider-defined quota window. The key is retained for
/// identity, while the label is only a display choice. A consumed percentage may show
/// an explicitly derived remaining complement; an amount never becomes a percentage.
/// </summary>
public sealed record QuotaWindowView
{
    private QuotaWindowView(QuotaWindow window)
    {
        Key = window.Key;
        Label = window.Label ?? window.Key;
        Direction = window.Direction;
        ValueKind = window.ValueKind;
        ValueText = FormatValue(window);
        RemainingText = window.TryGetDerivedRemainingPercent(out var remaining)
            ? string.Create(CultureInfo.CurrentCulture, $"{remaining:0.#}% remaining")
            : string.Empty;
        ResetText = window.ResetsAt is { } resetsAt
            ? string.Create(CultureInfo.CurrentCulture, $"Resets {resetsAt.ToLocalTime():g}")
            : "Reset time unavailable";
        DurationText = window.Duration is { } duration
            ? string.Create(CultureInfo.CurrentCulture, $"{FormatDuration(duration)} window")
            : string.Empty;
        AccessibleName = BuildAccessibleName(window);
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

    public static QuotaWindowView From(QuotaWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return new QuotaWindowView(window);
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

    private static string BuildAccessibleName(QuotaWindow window)
    {
        var parts = new List<string>(4)
        {
            window.Label ?? window.Key,
            FormatValue(window),
        };

        if (window.TryGetDerivedRemainingPercent(out var remaining))
        {
            parts.Add(string.Create(CultureInfo.CurrentCulture, $"{remaining:0.#}% remaining"));
        }

        if (window.ResetsAt is { } resetsAt)
        {
            parts.Add(string.Create(CultureInfo.CurrentCulture, $"resets {resetsAt.ToLocalTime():g}"));
        }

        if (window.Duration is { } duration)
        {
            parts.Add(string.Create(CultureInfo.CurrentCulture, $"{FormatDuration(duration)} window"));
        }

        return string.Join(". ", parts);
    }
}
