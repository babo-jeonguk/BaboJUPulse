using System.Globalization;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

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
        var isExpired = window.IsExpiredAt(now);
        Label = window.Label ?? window.Key;
        ValueText = isExpired ? "Expired" : FormatValue(window);
        ResetText = window.ResetsAt is { } resetsAt
            ? isExpired
                ? string.Create(CultureInfo.CurrentCulture, $"Reset time passed ({resetsAt.ToLocalTime():g})")
                : string.Create(CultureInfo.CurrentCulture, $"Resets {resetsAt.ToLocalTime():g}")
            : "Reset time unavailable";
    }

    internal string Label { get; }

    internal string ValueText { get; }

    internal string ResetText { get; }

    internal static QuotaWindowView From(QuotaWindow window, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(window);
        return new QuotaWindowView(window, now);
    }

    private static string FormatValue(QuotaWindow window)
    {
        if (window.UsedPercent is decimal used)
        {
            return string.Create(CultureInfo.CurrentCulture, $"{used:0.#}% used");
        }

        return window is { ValueKind: QuotaWindowValueKind.Amount, Direction: QuotaWindowDirection.Consumed }
            ? string.Create(CultureInfo.CurrentCulture, $"{window.Value:0.##} {window.Unit} used")
            : "Used amount unavailable";
    }
}
