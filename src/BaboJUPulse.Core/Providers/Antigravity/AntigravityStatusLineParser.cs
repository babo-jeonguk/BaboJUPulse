using System.Globalization;
using System.IO;
using System.Text.Json;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed record AntigravityQuotaBucket(
    string Id,
    decimal RemainingFraction,
    DateTimeOffset? ResetsAt);

internal sealed record AntigravityStatusLinePayload(
    string Email,
    string? PlanTier,
    string? CliVersion,
    string? ConversationId,
    IReadOnlyList<AntigravityQuotaBucket> Buckets);

internal enum AntigravityParseOutcome
{
    Success,
    IdentityUnavailable,
    Malformed,
}

internal sealed record AntigravityParseResult(
    AntigravityParseOutcome Outcome,
    AntigravityStatusLinePayload? Payload)
{
    internal static AntigravityParseResult Success(AntigravityStatusLinePayload payload) =>
        new(AntigravityParseOutcome.Success, payload);

    internal static AntigravityParseResult IdentityUnavailable() =>
        new(AntigravityParseOutcome.IdentityUnavailable, null);

    internal static AntigravityParseResult Malformed() =>
        new(AntigravityParseOutcome.Malformed, null);
}

/// <summary>
/// Reads the documented Antigravity status-line JSON into a small allowlisted payload.
/// Only the account email (transient), opaque quota buckets, an optional plan label, a
/// sanitized CLI version, an optional conversation identifier, and valid absolute reset
/// times survive. Amount-only buckets and disabled buckets are unavailable, not zero.
/// </summary>
internal static class AntigravityStatusLineParser
{
    internal const int MaximumBuckets = 64;
    internal const int MaximumBucketIdLength = 100;
    private const int ReadBufferBytes = 8192;
    private const int MaximumVersionLength = 64;

    internal static async Task<AntigravityParseResult> ReadAsync(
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

            if (buffer.Length + read > PassiveCapturePaths.MaximumFileBytes)
            {
                return AntigravityParseResult.Malformed();
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return TryParse(buffer.ToArray(), out var result)
            ? result
            : AntigravityParseResult.Malformed();
    }

    internal static bool TryParse(ReadOnlySpan<byte> utf8, out AntigravityParseResult result)
    {
        result = AntigravityParseResult.Malformed();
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

            if (!TryReadEmail(root, out var email, out var identityUnavailable))
            {
                if (identityUnavailable)
                {
                    result = AntigravityParseResult.IdentityUnavailable();
                    return true;
                }

                return false;
            }

            if (!TryReadBuckets(root, out var buckets))
            {
                return false;
            }

            result = AntigravityParseResult.Success(new AntigravityStatusLinePayload(
                email,
                ReadPlanTier(root),
                ReadVersion(root),
                ReadConversationId(root),
                buckets));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryReadEmail(
        JsonElement root,
        out string email,
        out bool identityUnavailable)
    {
        email = string.Empty;
        identityUnavailable = false;
        if (!root.TryGetProperty("email", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            identityUnavailable = true;
            return false;
        }

        if (element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text)
        {
            return false;
        }

        if (!AntigravityIdentityMarker.TryNormalizeEmail(text, out email))
        {
            identityUnavailable = string.IsNullOrWhiteSpace(text);
            return false;
        }

        return true;
    }

    private static bool TryReadBuckets(
        JsonElement root,
        out IReadOnlyList<AntigravityQuotaBucket> buckets)
    {
        var collected = new List<AntigravityQuotaBucket>(4);
        buckets = collected;
        if (!root.TryGetProperty("quota", out var quota) ||
            quota.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (quota.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var count = 0;
        foreach (var property in quota.EnumerateObject())
        {
            count++;
            if (count > MaximumBuckets || !IsValidBucketId(property.Name))
            {
                return false;
            }

            if (!TryReadBucket(property, out var bucket, out var include))
            {
                return false;
            }

            if (include && bucket is not null)
            {
                collected.Add(bucket);
            }
        }

        collected.Sort(static (left, right) => string.CompareOrdinal(left.Id, right.Id));
        return true;
    }

    private static bool TryReadBucket(
        JsonProperty property,
        out AntigravityQuotaBucket? bucket,
        out bool include)
    {
        bucket = null;
        include = false;
        if (property.Value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (property.Value.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var element = property.Value;
        if (element.TryGetProperty("disabled", out var disabled))
        {
            if (disabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return false;
            }

            if (disabled.GetBoolean())
            {
                return true;
            }
        }

        var hasFraction = element.TryGetProperty("remaining_fraction", out var fractionElement);
        var hasAmount = element.TryGetProperty("remaining_amount", out var amountElement);
        if (hasFraction && hasAmount)
        {
            return false;
        }

        if (hasFraction)
        {
            if (fractionElement.ValueKind != JsonValueKind.Number ||
                !fractionElement.TryGetDecimal(out var fraction) ||
                fraction < 0m ||
                fraction > 1m)
            {
                return false;
            }

            bucket = new AntigravityQuotaBucket(
                property.Name,
                fraction,
                ReadResetTime(element));
            include = true;
            return true;
        }

        if (hasAmount)
        {
            return amountElement.ValueKind == JsonValueKind.Number &&
                amountElement.TryGetDecimal(out var amount) &&
                amount >= 0m;
        }

        return true;
    }

    private static DateTimeOffset? ReadResetTime(JsonElement bucket)
    {
        if (!bucket.TryGetProperty("reset_time", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text ||
            !HasExplicitOffset(text))
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var value)
            ? value.ToUniversalTime()
            : null;
    }

    private static bool HasExplicitOffset(string text)
    {
        var timeStart = text.IndexOf('T');
        if (timeStart < 0)
        {
            return false;
        }

        var timeAndOffset = text.AsSpan(timeStart + 1);
        return timeAndOffset.EndsWith("Z", StringComparison.Ordinal) ||
            timeAndOffset.EndsWith("z", StringComparison.Ordinal) ||
            timeAndOffset.Contains('+') ||
            timeAndOffset.Contains('-');
    }

    private static string? ReadPlanTier(JsonElement root)
    {
        if (!root.TryGetProperty("plan_tier", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } value)
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length is 0 or > QuotaObservation.MaximumPlanLabelLength)
        {
            return null;
        }

        foreach (var character in trimmed)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }

        return trimmed;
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

    private static string? ReadConversationId(JsonElement root) =>
        ReadIdentifier(root, "conversation_id") ?? ReadIdentifier(root, "session_id");

    private static string? ReadIdentifier(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } value ||
            value.Length is 0 or > AntigravityProducerMarker.MaximumConversationIdLength)
        {
            return null;
        }

        foreach (var character in value)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }

        return value;
    }

    private static bool IsValidBucketId(string value) =>
        value.Length is > 0 and <= MaximumBucketIdLength &&
        !string.IsNullOrWhiteSpace(value) &&
        !value.Any(char.IsControl);
}
