using System.Globalization;
using System.Text.Json;

namespace BaboJUPulse.Core.Quotas.Codex;

internal sealed record CodexSessionInfo(string UserAgent, string PlatformOs);

internal sealed record CodexAccountInfo(
    bool HasAccount,
    bool RequiresOpenAiAuth,
    string? AccountType,
    string? UserId,
    string? PlanType,
    string? WorkspaceName);

internal sealed record CodexMappedLimits(
    string? AccountId,
    IReadOnlyList<QuotaWindow> Windows,
    BankedResets? BankedResets,
    string? PlanLabel);

/// <summary>
/// Maps the small allowlisted Codex response shapes into the shared quota model.
/// Unknown fields are ignored, invalid optional fields are omitted, and missing or
/// contradictory required fields fail closed as malformed or mismatched.
/// </summary>
internal static class CodexResponseMapper
{
    private const int MaximumWindows = 64;

    internal static CodexSessionInfo ReadInitialization(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The Codex initialization response was not an object.");
        }

        var userAgent = ReadRequiredString(result, "userAgent");
        var platformOs = ReadRequiredString(result, "platformOs");
        _ = ReadRequiredString(result, "codexHome");
        _ = ReadRequiredString(result, "platformFamily");
        return new CodexSessionInfo(userAgent, platformOs);
    }

    internal static CodexAccountInfo ReadAccount(JsonElement result)
    {
        if (result.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The Codex account response was not an object.");
        }

        var requiresOpenAiAuth = ReadRequiredBoolean(result, "requiresOpenaiAuth");
        var userId = ReadOptionalString(result, "userId");
        if (!result.TryGetProperty("account", out var account) || account.ValueKind == JsonValueKind.Null)
        {
            return new CodexAccountInfo(false, requiresOpenAiAuth, null, userId, null, null);
        }

        if (account.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The Codex account field was not an object.");
        }

        var accountType = ReadRequiredString(account, "type");
        if (!string.Equals(accountType, "chatgpt", StringComparison.Ordinal))
        {
            return new CodexAccountInfo(true, requiresOpenAiAuth, accountType, userId, null, null);
        }

        return new CodexAccountInfo(
            HasAccount: true,
            RequiresOpenAiAuth: requiresOpenAiAuth,
            AccountType: accountType,
            UserId: userId,
            PlanType: ReadOptionalString(account, "planType"),
            WorkspaceName: ReadOptionalString(account, "workspaceName"));
    }

    internal static CodexMappedLimits ReadRateLimits(JsonElement result, string? accountPlan)
    {
        if (result.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The Codex rate-limit response was not an object.");
        }

        var accountId = ReadOptionalString(result, "accountId");
        var windows = new List<QuotaWindow>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        string? plan = accountPlan;

        var keyedPresent = result.TryGetProperty("rateLimitsByLimitId", out var keyed) &&
            keyed.ValueKind != JsonValueKind.Null;
        if (keyedPresent)
        {
            if (keyed.ValueKind != JsonValueKind.Object)
            {
                throw Malformed("The Codex keyed rate-limit view was not an object.");
            }

            var bucketKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var bucket in keyed.EnumerateObject())
            {
                if (!bucketKeys.Add(bucket.Name))
                {
                    throw Malformed("The Codex keyed rate-limit view contained a duplicate bucket.");
                }

                plan ??= ReadSnapshotPlan(bucket.Value);
                MapSnapshot(bucket.Name, bucket.Value, windows, keys);
            }
        }
        else
        {
            if (!result.TryGetProperty("rateLimits", out var legacy) || legacy.ValueKind == JsonValueKind.Null)
            {
                throw Malformed("The Codex rate-limit response had no usable rate-limit view.");
            }

            if (legacy.ValueKind != JsonValueKind.Object)
            {
                throw Malformed("The Codex legacy rate-limit view was not an object.");
            }

            var bucketKey = ReadOptionalString(legacy, "limitId") ?? "default";
            plan ??= ReadSnapshotPlan(legacy);
            MapSnapshot(bucketKey, legacy, windows, keys);
        }

        if (windows.Count > MaximumWindows)
        {
            throw Malformed("The Codex rate-limit response contained too many windows.");
        }

        return new CodexMappedLimits(
            accountId,
            windows,
            ReadBankedResets(result),
            FormatPlanLabel(plan));
    }

    private static void MapSnapshot(
        string bucketKey,
        JsonElement snapshot,
        List<QuotaWindow> windows,
        HashSet<string> keys)
    {
        if (snapshot.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("A Codex rate-limit bucket was not an object.");
        }

        var label = ReadOptionalString(snapshot, "limitName") ??
            ReadOptionalString(snapshot, "limitId") ??
            bucketKey;

        MapWindow(bucketKey, label, "primary", snapshot, windows, keys);
        MapWindow(bucketKey, label, "secondary", snapshot, windows, keys);
    }

    private static void MapWindow(
        string bucketKey,
        string label,
        string ordinal,
        JsonElement snapshot,
        List<QuotaWindow> windows,
        HashSet<string> keys)
    {
        if (!snapshot.TryGetProperty(ordinal, out var window) || window.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        if (window.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("A Codex rate-limit window was not an object.");
        }

        if (!window.TryGetProperty("usedPercent", out var usedPercentElement) ||
            usedPercentElement.ValueKind != JsonValueKind.Number ||
            !usedPercentElement.TryGetInt32(out var usedPercent) ||
            usedPercent < 0 ||
            usedPercent > 100)
        {
            throw Malformed("A Codex rate-limit window had an invalid used percentage.");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"{bucketKey}:{ordinal}");
        if (!keys.Add(key))
        {
            throw Malformed("The Codex rate-limit response contained a duplicate window.");
        }

        DateTimeOffset? resetsAt = null;
        if (window.TryGetProperty("resetsAt", out var resetsElement) &&
            resetsElement.ValueKind == JsonValueKind.Number &&
            resetsElement.TryGetInt64(out var resetSeconds))
        {
            try
            {
                resetsAt = DateTimeOffset.FromUnixTimeSeconds(resetSeconds);
            }
            catch (ArgumentOutOfRangeException)
            {
                resetsAt = null;
            }
        }

        TimeSpan? duration = null;
        if (window.TryGetProperty("windowDurationMins", out var durationElement) &&
            durationElement.ValueKind == JsonValueKind.Number &&
            durationElement.TryGetInt64(out var durationMinutes) &&
            durationMinutes > 0 &&
            durationMinutes <= (long)QuotaWindow.MaximumDuration.TotalMinutes)
        {
            duration = TimeSpan.FromMinutes(durationMinutes);
        }

        try
        {
            windows.Add(new QuotaWindow(
                key,
                AppendOrdinal(label, ordinal),
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                usedPercent,
                unit: null,
                resetsAt,
                duration));
        }
        catch (ArgumentException exception)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Malformed,
                "A Codex rate-limit window could not be represented.",
                exception);
        }
    }

    private static BankedResets? ReadBankedResets(JsonElement result)
    {
        if (!result.TryGetProperty("rateLimitResetCredits", out var summary) ||
            summary.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (summary.ValueKind != JsonValueKind.Object)
        {
            throw Malformed("The Codex banked-reset summary was not an object.");
        }

        if (!summary.TryGetProperty("availableCount", out var countElement) ||
            countElement.ValueKind != JsonValueKind.Number ||
            !countElement.TryGetInt32(out var count) ||
            count < 0)
        {
            throw Malformed("The Codex banked-reset count was invalid.");
        }

        DateTimeOffset? earliestExpiry = null;
        if (summary.TryGetProperty("credits", out var credits) && credits.ValueKind == JsonValueKind.Array)
        {
            foreach (var credit in credits.EnumerateArray())
            {
                if (credit.ValueKind != JsonValueKind.Object ||
                    !credit.TryGetProperty("expiresAt", out var expiryElement) ||
                    expiryElement.ValueKind != JsonValueKind.Number ||
                    !expiryElement.TryGetInt64(out var expirySeconds))
                {
                    continue;
                }

                try
                {
                    var expiry = DateTimeOffset.FromUnixTimeSeconds(expirySeconds);
                    if (earliestExpiry is null || expiry < earliestExpiry)
                    {
                        earliestExpiry = expiry;
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                }
            }
        }

        try
        {
            return new BankedResets(count, earliestExpiry);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new CodexProtocolException(
                QuotaFailureKind.Malformed,
                "A Codex banked-reset count could not be represented.",
                exception);
        }
    }

    private static string? ReadSnapshotPlan(JsonElement snapshot) =>
        snapshot.ValueKind == JsonValueKind.Object
            ? ReadOptionalString(snapshot, "planType")
            : null;

    private static string AppendOrdinal(string label, string ordinal)
    {
        var value = string.Create(CultureInfo.InvariantCulture, $"{label} {ordinal}");
        return value.Length > QuotaWindow.MaximumLabelLength
            ? value[..QuotaWindow.MaximumLabelLength]
            : value;
    }

    internal static string? FormatPlanLabel(string? planType)
    {
        if (string.IsNullOrWhiteSpace(planType))
        {
            return null;
        }

        var normalized = planType.Trim();
        return normalized switch
        {
            "free" => "Free",
            "go" => "Go",
            "plus" => "Plus",
            "pro" => "Pro",
            "prolite" => "Pro Lite",
            "promax" => "Pro Max",
            "team" => "Team",
            "business" => "Business",
            "enterprise" => "Enterprise",
            "edu" => "Edu",
            "edu_plus" => "Edu Plus",
            "edu_pro" => "Edu Pro",
            "sci" => "Sci",
            "sci_plus" => "Sci Plus",
            "unknown" => "Unknown",
            _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(
                normalized.Replace('_', ' ').ToLowerInvariant()),
        };
    }

    private static string ReadRequiredString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw Malformed("A required Codex response string was missing.");
        }

        return value.GetString() ?? throw Malformed("A required Codex response string was missing.");
    }

    private static string? ReadOptionalString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static bool ReadRequiredBoolean(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) ||
            (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
        {
            throw Malformed("A required Codex response boolean was missing.");
        }

        return value.GetBoolean();
    }

    private static CodexProtocolException Malformed(string message) =>
        new(QuotaFailureKind.Malformed, message);
}
