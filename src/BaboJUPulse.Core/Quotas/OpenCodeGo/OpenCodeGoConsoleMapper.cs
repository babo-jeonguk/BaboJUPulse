using System.Globalization;
using System.Text.Json;

namespace BaboJUPulse.Core.Quotas.OpenCodeGo;

/// <summary>
/// Maps the OpenCode Console Go status into the same windows as the usage endpoint. This
/// ports Paseo's <c>readConsoleGo</c>: an ended subscription keeps its product and sends no
/// access, and a meter that cannot be read is left out.
/// </summary>
internal static class OpenCodeGoConsoleMapper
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
        MapMeter(meters, windows, "fiveHour", "rolling", "5-hour", TimeSpan.FromHours(5));
        MapMeter(meters, windows, "week", "weekly", "Weekly", TimeSpan.FromDays(7));
        MapMeter(meters, windows, "month", "monthly", "Monthly", duration: null);
        return windows.Count > 0
            ? windows
            : throw Malformed("The OpenCode Console status had no readable meter.");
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
            !DateTimeOffset.TryParseExact(
                resetsElement.GetString(),
                "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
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

    private static OpenCodeGoProtocolException Malformed(string message) =>
        new(QuotaFailureKind.Malformed, message);
}
