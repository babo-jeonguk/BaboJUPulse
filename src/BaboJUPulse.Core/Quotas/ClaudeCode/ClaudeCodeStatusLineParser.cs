using System.IO;
using System.Text.Json;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

internal sealed record ClaudeCodeStatusLineWindow(decimal UsedPercentage, long? ResetsAtEpochSeconds);

internal sealed record ClaudeCodeStatusLinePayload(
    ClaudeCodeStatusLineWindow? FiveHour,
    ClaudeCodeStatusLineWindow? SevenDay,
    string? CliVersion,
    string SessionId);

/// <summary>
/// Reads the documented status-line JSON into the small allowlisted payload. Only the
/// two subscription windows and a sanitized CLI version survive; all session, path,
/// prompt, transcript, spend, plan, and cache fields are ignored.
/// </summary>
internal static class ClaudeCodeStatusLineParser
{
    private const int ReadBufferBytes = 8192;
    private const int MaximumVersionLength = 64;

    internal static async Task<ClaudeCodeStatusLinePayload?> ReadAsync(
        Stream input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        using var buffer = new MemoryStream();
        var chunk = new byte[ReadBufferBytes];
        while (true)
        {
            var read = await input.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > ClaudeCodeCapturePaths.MaximumFileBytes)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return TryParse(buffer.ToArray(), out var payload) ? payload : null;
    }

    internal static bool TryParse(ReadOnlySpan<byte> utf8, out ClaudeCodeStatusLinePayload? payload)
    {
        payload = null;
        if (utf8.IsEmpty || !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(utf8.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (ReadSessionId(root) is not { } sessionId)
            {
                return false;
            }

            ClaudeCodeStatusLineWindow? fiveHour = null;
            ClaudeCodeStatusLineWindow? sevenDay = null;
            if (root.TryGetProperty("rate_limits", out var rateLimits) &&
                rateLimits.ValueKind != JsonValueKind.Null)
            {
                if (rateLimits.ValueKind != JsonValueKind.Object)
                {
                    return false;
                }

                if (!TryReadWindow(rateLimits, "five_hour", out fiveHour) ||
                    !TryReadWindow(rateLimits, "seven_day", out sevenDay))
                {
                    return false;
                }
            }

            payload = new ClaudeCodeStatusLinePayload(
                fiveHour,
                sevenDay,
                ReadVersion(root),
                sessionId);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryReadWindow(
        JsonElement rateLimits,
        string name,
        out ClaudeCodeStatusLineWindow? window)
    {
        window = null;
        if (!rateLimits.TryGetProperty(name, out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("used_percentage", out var percentElement) ||
            percentElement.ValueKind != JsonValueKind.Number ||
            !percentElement.TryGetDecimal(out var percent) ||
            percent < 0m ||
            percent > QuotaWindow.MaximumPercent)
        {
            return false;
        }

        long? resetsAt = null;
        if (element.TryGetProperty("resets_at", out var resetsElement) &&
            resetsElement.ValueKind == JsonValueKind.Number &&
            resetsElement.TryGetInt64(out var resetSeconds))
        {
            resetsAt = resetSeconds;
        }

        window = new ClaudeCodeStatusLineWindow(percent, resetsAt);
        return true;
    }

    private static string? ReadSessionId(JsonElement root)
    {
        if (!root.TryGetProperty("session_id", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } sessionId ||
            sessionId.Length == 0 ||
            sessionId.Length > ClaudeCodeProducerMarker.MaximumSessionIdLength)
        {
            return null;
        }

        foreach (var character in sessionId)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }

        return sessionId;
    }

    private static string? ReadVersion(JsonElement root)
    {
        if (!root.TryGetProperty("version", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } value)
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaximumVersionLength)
        {
            return null;
        }

        foreach (var character in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(character) &&
                character is not ('.' or '+' or '-' or '_' or '(' or ')' or ' '))
            {
                return null;
            }
        }

        return trimmed;
    }
}
