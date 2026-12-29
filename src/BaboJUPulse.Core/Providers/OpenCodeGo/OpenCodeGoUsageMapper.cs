using System.Globalization;
using System.Text.Json;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// Maps the documented OpenCode Go usage response into provider-defined quota windows.
/// The three meters are independent: a missing meter is unavailable, a present but
/// invalid meter fails the read, and an invalid optional reset time does not discard an
/// otherwise valid meter. Unknown fields and the meter status are ignored; the consumed
/// percentage is authoritative.
/// </summary>
internal static class OpenCodeGoUsageMapper
{
    internal static IReadOnlyList<QuotaWindow> Map(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The OpenCode Go usage response was not an object.");
        }

        if (!root.TryGetProperty("usage", out var usage) ||
            usage.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The OpenCode Go usage response had no usage object.");
        }

        var windows = new List<QuotaWindow>(3);
        MapMeter(usage, windows, "rolling", "5-hour", TimeSpan.FromHours(5));
        MapMeter(usage, windows, "weekly", "Weekly", TimeSpan.FromDays(7));
        MapMeter(usage, windows, "monthly", "Monthly", duration: null);

        if (windows.Count == 0)
        {
            throw Malformed("The OpenCode Go usage response had no usable meter.");
        }

        return windows;
    }

    private static void MapMeter(
        JsonElement usage,
        List<QuotaWindow> windows,
        string key,
        string label,
        TimeSpan? duration)
    {
        if (!usage.TryGetProperty(key, out var meter))
        {
            return;
        }

        if (meter.ValueKind != JsonValueKind.Object ||
            !meter.TryGetProperty("percent", out var percentElement) ||
            percentElement.ValueKind != JsonValueKind.Number ||
            !percentElement.TryGetDecimal(out var percent) ||
            percent < 0m ||
            percent > QuotaWindow.MaximumPercent ||
            decimal.Truncate(percent) != percent)
        {
            throw Malformed("An OpenCode Go usage meter had an invalid consumed percentage.");
        }

        DateTimeOffset? resetsAt = null;
        if (meter.TryGetProperty("resetsAt", out var resetsElement) &&
            resetsElement.ValueKind == JsonValueKind.String &&
            resetsElement.GetString() is { } resetText &&
            DateTimeOffset.TryParse(
                resetText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsedReset))
        {
            resetsAt = parsedReset;
        }

        try
        {
            windows.Add(new QuotaWindow(
                key,
                label,
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                percent,
                unit: null,
                resetsAt,
                duration));
        }
        catch (ArgumentException exception)
        {
            throw new OpenCodeGoProtocolException(
                QuotaFailureKind.Malformed,
                "An OpenCode Go usage meter could not be represented.",
                exception);
        }
    }

    private static OpenCodeGoProtocolException Malformed(string message) =>
        new(QuotaFailureKind.Malformed, message);
}
