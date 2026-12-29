using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// Maps the OpenCode Console Go status into the same windows as the usage endpoint. This
/// ports Paseo's <c>readConsoleGo</c>: an ended subscription keeps its product and sends no
/// access, and a meter that cannot be read is left out.
/// </summary>
internal static partial class OpenCodeGoConsoleMapper
{
    internal static IReadOnlyList<QuotaWindow> Map(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("product", out var product) ||
            product.ValueKind != JsonValueKind.String ||
            product.GetString() is not ("go" or "go-plus" or "go-teams") ||
            !root.TryGetProperty("access", out var access) ||
            access.ValueKind != JsonValueKind.Object ||
            !access.TryGetProperty("meters", out var meters) ||
            meters.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The OpenCode Console status had no active Go subscription.");
        }

        var windows = new List<QuotaWindow>(3);
        TryMapMeter(meters, windows, "fiveHour", "rolling", "5-hour", TimeSpan.FromHours(5));
        TryMapMeter(meters, windows, "week", "weekly", "Weekly", TimeSpan.FromDays(7));
        TryMapMeter(meters, windows, "month", "monthly", "Monthly", duration: null);
        return windows.Count > 0
            ? windows
            : throw Malformed("The OpenCode Console status had no readable meter.");
    }

    private static void TryMapMeter(
        JsonElement meters,
        List<QuotaWindow> windows,
        string meterName,
        string key,
        string label,
        TimeSpan? duration)
    {
        try
        {
            MapMeter(meters, windows, meterName, key, label, duration);
        }
        catch (InvalidOperationException)
        {
            // JSON text that cannot be decoded makes only this meter unreadable.
        }
    }

    private static void MapMeter(
        JsonElement meters,
        List<QuotaWindow> windows,
        string meterName,
        string key,
        string label,
        TimeSpan? duration)
    {
        if (!meters.TryGetProperty(meterName, out var meter) ||
            meter.ValueKind != JsonValueKind.Object ||
            ReadAmount(meter, "limitMicroCents") is not { } limit ||
            ReadAmount(meter, "usedMicroCents") is not { } used ||
            limit <= 0m ||
            used < 0m ||
            !meter.TryGetProperty("resetsAt", out var resetsElement) ||
            resetsElement.ValueKind != JsonValueKind.String ||
            resetsElement.GetString() is not { } resetsText ||
            !IsoDateTime().IsMatch(resetsText) ||
            !DateTimeOffset.TryParse(
                resetsText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var resetsAt))
        {
            return;
        }

        windows.Add(new QuotaWindow(
            key,
            label,
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            used >= limit ? QuotaWindow.MaximumPercent : used / limit * 100m,
            unit: null,
            resetsAt,
            duration));
    }

    private static decimal? ReadAmount(JsonElement meter, string name)
    {
        if (!meter.TryGetProperty(name, out var element))
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number when element.TryGetDecimal(out var number) => number,
            JsonValueKind.String when decimal.TryParse(
                element.GetString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var number) => number,
            _ => null,
        };
    }

    /// <summary>The form of zod's <c>iso.datetime()</c>; the parser checks the calendar.</summary>
    [GeneratedRegex(
        @"^[0-9]{4}-[0-9]{2}-[0-9]{2}T(?:[01][0-9]|2[0-3]):[0-5][0-9]:[0-5][0-9](?:\.[0-9]+)?Z\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex IsoDateTime();

    private static OpenCodeGoProtocolException Malformed(string message) =>
        new(QuotaFailureKind.Malformed, message);
}
