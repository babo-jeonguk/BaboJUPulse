using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed record AntigravityManualWindow(
    string BucketId,
    string? Label,
    decimal RemainingFraction,
    DateTimeOffset? ResetsAt,
    TimeSpan? Duration);

internal sealed record AntigravityManualUsageParseResult(
    IReadOnlyList<AntigravityManualWindow> Windows,
    QuotaFailureKind? Failure)
{
    internal bool IsSuccess => Failure is null;

    internal static AntigravityManualUsageParseResult Failed(QuotaFailureKind kind) =>
        new([], kind);
}

/// <summary>
/// Parses the bounded print-mode usage response. Only structured status and command data
/// are authoritative. Human-readable response text may classify a provider error but is
/// never retained, logged, or used as quota data.
/// </summary>
internal static partial class AntigravityManualUsageParser
{
    internal const int MaximumBytes = 1024 * 1024;
    internal const int MaximumGroups = 16;
    internal const int MaximumBuckets = 64;
    internal const int MaximumDepth = 32;
    internal const int MaximumGroupNameLength = 120;
    internal const int MaximumBucketNameLength = 120;
    internal const int MaximumWindowLength = 64;
    internal static readonly int MaximumBucketIdLength =
        QuotaWindow.MaximumKeyLength - AntigravityManualObservationFactory.KeyPrefix.Length;

    internal static AntigravityManualUsageParseResult Parse(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty ||
            utf8.Length > MaximumBytes ||
            HasByteOrderMark(utf8) ||
            !StrictJson.HasNoDuplicateProperties(utf8))
        {
            return AntigravityManualUsageParseResult.Failed(QuotaFailureKind.Malformed);
        }

        try
        {
            using var document = JsonDocument.Parse(
                utf8.ToArray(),
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = MaximumDepth,
                });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !TryReadString(root, "status", out var status))
            {
                return AntigravityManualUsageParseResult.Failed(QuotaFailureKind.Malformed);
            }

            if (!string.Equals(status, "SUCCESS", StringComparison.Ordinal))
            {
                return AntigravityManualUsageParseResult.Failed(ClassifyFailure(root));
            }

            return ParseSuccess(root);
        }
        catch (JsonException)
        {
            return AntigravityManualUsageParseResult.Failed(QuotaFailureKind.Malformed);
        }
    }

    private static AntigravityManualUsageParseResult ParseSuccess(JsonElement root)
    {
        if (!root.TryGetProperty("command", out var command) ||
            command.ValueKind != JsonValueKind.Object ||
            !TryReadString(command, "name", out var commandName) ||
            !string.Equals(commandName, "usage", StringComparison.Ordinal) ||
            !command.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("groups", out var groups) ||
            groups.ValueKind != JsonValueKind.Array)
        {
            return AntigravityManualUsageParseResult.Failed(QuotaFailureKind.Unsupported);
        }

        var windows = new List<AntigravityManualWindow>(8);
        var bucketIds = new HashSet<string>(StringComparer.Ordinal);
        var groupCount = 0;
        foreach (var group in groups.EnumerateArray())
        {
            groupCount++;
            if (groupCount > MaximumGroups ||
                group.ValueKind != JsonValueKind.Object ||
                !TryReadLabel(group, "name", MaximumGroupNameLength, out var groupName) ||
                !group.TryGetProperty("buckets", out var buckets) ||
                buckets.ValueKind != JsonValueKind.Array)
            {
                return AntigravityManualUsageParseResult.Failed(QuotaFailureKind.Malformed);
            }

            // As in Paseo, the shorter windows of a group come first.
            foreach (var bucket in buckets.EnumerateArray().OrderBy(WindowSortKey))
            {
                QuotaFailureKind? bucketFailure = null;
                if (bucketIds.Count >= MaximumBuckets ||
                    bucket.ValueKind != JsonValueKind.Object ||
                    !TryReadBucket(bucket, groupName, bucketIds, windows, out bucketFailure))
                {
                    return AntigravityManualUsageParseResult.Failed(
                        bucketFailure ?? QuotaFailureKind.Malformed);
                }
            }
        }

        return windows.Count == 0
            ? AntigravityManualUsageParseResult.Failed(QuotaFailureKind.NoSubscriptionQuota)
            : new AntigravityManualUsageParseResult(windows, null);
    }

    private static bool TryReadBucket(
        JsonElement bucket,
        string groupName,
        HashSet<string> bucketIds,
        List<AntigravityManualWindow> windows,
        out QuotaFailureKind? failure)
    {
        failure = null;
        var window = string.Empty;
        if (!TryReadBucketId(bucket, out var id) ||
            !TryReadLabel(bucket, "name", MaximumBucketNameLength, out var bucketName) ||
            (bucket.TryGetProperty("window", out _) &&
                !TryReadLabel(bucket, "window", MaximumWindowLength, out window)) ||
            !bucketIds.Add(id))
        {
            return false;
        }

        if (!TryReadFraction(bucket, out var fraction) ||
            !TryReadAmount(bucket, out var hasAmount) ||
            !TryReadDisabled(bucket, out var disabled))
        {
            return false;
        }

        if (fraction is not null && hasAmount)
        {
            return false;
        }

        if (disabled || fraction is null)
        {
            return true;
        }

        windows.Add(new AntigravityManualWindow(
            id,
            FormatLabel(groupName, bucketName, window),
            fraction.Value,
            ReadResetTime(bucket),
            WindowDuration(window)));
        return true;
    }

    private static bool TryReadBucketId(JsonElement bucket, out string id)
    {
        id = string.Empty;
        if (!TryReadString(bucket, "id", out var value) ||
            value.Length == 0 ||
            value.Length > MaximumBucketIdLength ||
            string.IsNullOrWhiteSpace(value) ||
            ContainsControl(value))
        {
            return false;
        }

        id = value;
        return true;
    }

    private static bool TryReadLabel(
        JsonElement element,
        string name,
        int maximumLength,
        out string value)
    {
        value = string.Empty;
        if (!TryReadString(element, name, out var text) ||
            text.Length > maximumLength ||
            ContainsControl(text))
        {
            return false;
        }

        value = text;
        return true;
    }

    private static bool TryReadFraction(JsonElement bucket, out decimal? fraction)
    {
        fraction = null;
        if (!bucket.TryGetProperty("remaining_fraction", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Number ||
            !element.TryGetDecimal(out var value) ||
            value < 0m ||
            value > 1m)
        {
            return false;
        }

        fraction = value;
        return true;
    }

    private static bool TryReadAmount(JsonElement bucket, out bool hasAmount)
    {
        hasAmount = false;
        if (!bucket.TryGetProperty("remaining_amount", out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Number ||
            !element.TryGetDecimal(out _))
        {
            return false;
        }

        hasAmount = true;
        return true;
    }

    private static bool TryReadDisabled(JsonElement bucket, out bool disabled)
    {
        disabled = false;
        if (!bucket.TryGetProperty("disabled", out var element))
        {
            return true;
        }

        if (element.ValueKind == JsonValueKind.True)
        {
            disabled = true;
            return true;
        }

        return element.ValueKind == JsonValueKind.False;
    }

    private static DateTimeOffset? ReadResetTime(JsonElement bucket)
    {
        if (!bucket.TryGetProperty("reset_time", out var element) ||
            element.ValueKind != JsonValueKind.String ||
            element.GetString() is not { } text ||
            text.Length > 64 ||
            !HasExplicitOffset(text) ||
            !DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            return null;
        }

        var utc = parsed.ToUniversalTime();
        return utc == DateTimeOffset.UnixEpoch || utc.UtcTicks <= 0
            ? null
            : utc;
    }

    private static bool HasExplicitOffset(string text)
    {
        if (text.EndsWith('Z') || text.EndsWith('z'))
        {
            return true;
        }

        var timeSeparator = text.IndexOf('T');
        if (timeSeparator < 0)
        {
            return false;
        }

        return text.LastIndexOf('+') > timeSeparator ||
            text.LastIndexOf('-') > timeSeparator;
    }

    [GeneratedRegex(@"(?:^|\s+)models$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GroupSuffix();

    [GeneratedRegex(@"(?:\s+Limit)?\s+Remaining$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WindowSuffix();

    private static TimeSpan WindowSortKey(JsonElement bucket)
    {
        if (bucket.ValueKind != JsonValueKind.Object ||
            !TryReadString(bucket, "window", out var window))
        {
            return TimeSpan.MaxValue;
        }

        return WindowDuration(window) ??
            (string.Equals(window.Trim(), "monthly", StringComparison.OrdinalIgnoreCase)
                ? TimeSpan.FromDays(30)
                : TimeSpan.MaxValue);
    }

    /// <summary>
    /// Ports Paseo's <c>windowDurationSeconds</c>: a month has no fixed length.
    /// </summary>
    private static TimeSpan? WindowDuration(string window) =>
        window.Trim().ToUpperInvariant() switch
        {
            "5H" => TimeSpan.FromHours(5),
            "WEEKLY" => TimeSpan.FromDays(7),
            _ => null,
        };

    /// <summary>
    /// Ports Paseo's Antigravity labels, such as <c>Gemini · 5h</c>.
    /// </summary>
    private static string? FormatLabel(string groupName, string bucketName, string window)
    {
        var groupLabel = GroupSuffix().Replace(groupName.Trim(), string.Empty).Trim();
        var windowLabel = string.Equals(window.Trim(), "5h", StringComparison.OrdinalIgnoreCase)
            ? "5h"
            : WindowSuffix().Replace(bucketName.Trim(), string.Empty);
        var label = string.Join(
            " · ",
            new[] { groupLabel, windowLabel }.Where(part => part.Length > 0));
        return label.Length > QuotaWindow.MaximumLabelLength
            ? label[..QuotaWindow.MaximumLabelLength]
            : label.Length == 0
                ? null
                : label;
    }

    private static QuotaFailureKind ClassifyFailure(JsonElement root)
    {
        var message = ReadClassificationText(root);
        if (LooksLikeApiKeySignIn(message))
        {
            return QuotaFailureKind.NoSubscriptionQuota;
        }

        if (LooksLikeAuthFailure(message))
        {
            return QuotaFailureKind.AuthRequired;
        }

        return QuotaFailureKind.ProviderError;
    }

    private static string ReadClassificationText(JsonElement root)
    {
        var parts = new List<string>(3);
        AddText(root, "error", parts);
        AddText(root, "response", parts);
        AddText(root, "description", parts);
        var text = string.Join(' ', parts);
        return text.Length > 4096 ? text[..4096] : text;
    }

    private static void AddText(JsonElement root, string name, List<string> parts)
    {
        if (root.TryGetProperty(name, out var element) &&
            element.ValueKind == JsonValueKind.String &&
            element.GetString() is { Length: > 0 } text)
        {
            parts.Add(text);
        }
    }

    private static bool LooksLikeApiKeySignIn(string text) =>
        text.Contains("GEMINI_API_KEY", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("API key", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("API-key", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("apikey", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeAuthFailure(string text) =>
        text.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("signin", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("log in", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("login", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("unauthorized", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("unauthenticated", StringComparison.OrdinalIgnoreCase);

    private static bool TryReadString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.String ||
            property.GetString() is not { } text)
        {
            return false;
        }

        value = text;
        return true;
    }

    private static bool ContainsControl(string value) => value.Any(char.IsControl);

    private static bool HasByteOrderMark(ReadOnlySpan<byte> utf8) =>
        utf8.Length >= 3 &&
        utf8[0] == 0xEF &&
        utf8[1] == 0xBB &&
        utf8[2] == 0xBF;
}
