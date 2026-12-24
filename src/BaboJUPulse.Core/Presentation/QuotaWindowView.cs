using System.Globalization;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Text of one provider-defined quota window for a row tooltip and its accessible help.
/// Every percentage is shown as used, whatever direction the provider reports; an amount
/// never becomes a percentage. A window whose reset time has passed is shown as expired
/// rather than current.
/// </summary>
internal sealed class QuotaWindowView
{
    private QuotaWindowView(QuotaWindow window, DateTimeOffset now)
    {
        var isExpired = IsResetPassed(window, now);
        var usedPercent = UsedPercent(window);
        Label = window.Label ?? window.Key;
        ValueText = isExpired ? "Expired" : FormatValue(window, usedPercent);
        ResetText = window.ResetsAt is { } resetsAt
            ? isExpired
                ? string.Create(CultureInfo.CurrentCulture, $"Reset time passed ({resetsAt.ToLocalTime():g})")
                : string.Create(CultureInfo.CurrentCulture, $"Resets {resetsAt.ToLocalTime():g}")
            : "Reset time unavailable";
        HasMeter = !isExpired && usedPercent.HasValue;
    }

    internal string Label { get; }

    internal string ValueText { get; }

    internal string ResetText { get; }

    /// <summary>
    /// Whether the window itself has a current used percentage. Whether its account may show
    /// a current meter is a separate question.
    /// </summary>
    internal bool HasMeter { get; }

    internal static bool IsResetPassed(QuotaWindow window, DateTimeOffset now) =>
        window.ResetsAt is { } reset && reset <= now;

    internal static QuotaWindowView From(QuotaWindow window, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(window);
        return new QuotaWindowView(window, now);
    }

    private static string FormatValue(QuotaWindow window, decimal? usedPercent)
    {
        if (usedPercent is decimal used)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{used:0.#}% used");
        }

        return window is { ValueKind: QuotaWindowValueKind.Amount, Direction: QuotaWindowDirection.Consumed }
            ? string.Create(CultureInfo.CurrentCulture, $"{window.Value:0.##} {window.Unit} used")
            : "Used amount unavailable";
    }

    private static decimal? UsedPercent(QuotaWindow window) => window switch
    {
        { ValueKind: not QuotaWindowValueKind.Percent } => null,
        { Direction: QuotaWindowDirection.Consumed } => window.Value,
        { Direction: QuotaWindowDirection.Remaining } => QuotaWindow.MaximumPercent - window.Value,
        _ => null,
    };
}
