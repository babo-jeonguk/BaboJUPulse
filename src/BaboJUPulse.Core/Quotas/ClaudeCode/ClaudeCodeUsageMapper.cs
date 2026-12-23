using System.Globalization;
using System.Text;
using System.Text.Json;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Maps Claude Code's `get_usage` answer to quota windows. Ported from `mapClaudeUsage`
/// in TasteCode (Apache-2.0), packages/adapter-claude-code/src/limits.ts at 4d0479b; see
/// THIRD_PARTY_NOTICES.md. Every known field is checked before any value is used, so a
/// changed shape is a failed read and never a guessed value.
/// </summary>
internal static class ClaudeCodeUsageMapper
{
    private static readonly TimeSpan Session = TimeSpan.FromHours(5);
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    internal static List<QuotaWindow> Map(JsonElement usage)
    {
        if (usage.ValueKind != JsonValueKind.Object ||
            !usage.TryGetProperty("rate_limits_available", out var available) ||
            available.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !usage.TryGetProperty("rate_limits", out var limits) ||
            limits.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null))
        {
            throw Invalid();
        }

        var parsed = limits.ValueKind == JsonValueKind.Null ? null : ReadLimits(limits);

        // Only `false` means plan limits do not apply (no sign-in, API key, Bedrock,
        // Vertex). Available limits that came back null are a read that failed.
        if (available.ValueKind == JsonValueKind.False)
        {
            throw new ClaudeCodeUsageException(
                QuotaFailureKind.NoSubscriptionQuota,
                "Claude Code reports no plan limits for this sign-in.");
        }

        return parsed ?? throw new ClaudeCodeUsageException(
            QuotaFailureKind.Transient,
            "Claude Code did not report plan limits this time.");
    }

    private static List<QuotaWindow> ReadLimits(JsonElement limits)
    {
        var windows = new List<QuotaWindow>();
        var labels = new HashSet<string>(StringComparer.Ordinal);
        AddFixed("five_hour", "Session", Session);
        AddFixed("seven_day", "Weekly", Week);
        AddFixed("seven_day_sonnet", "Sonnet weekly", Week);
        AddFixed("seven_day_opus", "Opus weekly", Week);
        AddFixed("seven_day_oauth_apps", "OAuth apps weekly", Week);
        AddModels(limits, windows, labels);
        AddExtraUsage(limits, windows);
        return windows;

        void AddFixed(string id, string label, TimeSpan duration)
        {
            if (TryGetObject(limits, id, out var window) &&
                CreateWindow(id, label, window, duration) is { } row)
            {
                windows.Add(row);
                labels.Add(label);
            }
        }
    }

    private static void AddModels(
        JsonElement limits,
        List<QuotaWindow> windows,
        HashSet<string> labels)
    {
        if (!limits.TryGetProperty("model_scoped", out var models))
        {
            return;
        }

        if (models.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        foreach (var model in models.EnumerateArray())
        {
            if (model.ValueKind != JsonValueKind.Object ||
                !model.TryGetProperty("display_name", out var displayName) ||
                displayName.ValueKind != JsonValueKind.String ||
                displayName.GetString() is not { } rawName)
            {
                throw Invalid();
            }

            var name = rawName.Trim();
            var label = name.Length == 0
                ? string.Empty
                : $"{name[..1].ToUpperInvariant()}{name[1..]} weekly";
            var slug = CreateSlug(name);
            var row = CreateWindow($"model:{slug}", label, model, Week);
            if (row is not null && slug.Length > 0 && labels.Add(label))
            {
                windows.Add(row);
            }
        }
    }

    private static void AddExtraUsage(JsonElement limits, List<QuotaWindow> windows)
    {
        if (!TryGetObject(limits, "extra_usage", out var extra))
        {
            return;
        }

        if (!extra.TryGetProperty("is_enabled", out var enabled) ||
            enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw Invalid();
        }

        var used = ReadPercent(extra);
        if (enabled.ValueKind == JsonValueKind.True && used is { } percent)
        {
            windows.Add(CreatePercentWindow("extra_usage", "Extra usage", percent, null, null));
        }
    }

    private static QuotaWindow? CreateWindow(
        string id,
        string label,
        JsonElement window,
        TimeSpan duration)
    {
        var used = ReadPercent(window);
        var resetsAt = ReadReset(window);
        return used is { } percent && label.Length > 0
            ? CreatePercentWindow(id, label, percent, resetsAt, duration)
            : null;
    }

    private static QuotaWindow CreatePercentWindow(
        string id,
        string label,
        decimal percent,
        DateTimeOffset? resetsAt,
        TimeSpan? duration)
    {
        try
        {
            return new QuotaWindow(
                $"claude-code:{id}",
                label,
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                percent,
                unit: null,
                resetsAt,
                duration);
        }
        catch (ArgumentException exception)
        {
            // Only a model name longer than the shared window bound gets here.
            throw new ClaudeCodeUsageException(
                QuotaFailureKind.Malformed,
                "The Claude Code usage response was invalid.",
                exception);
        }
    }

    /// <summary>The used percentage from 0 to 100, or null when Claude reports none.</summary>
    private static decimal? ReadPercent(JsonElement window)
    {
        if (!window.TryGetProperty("utilization", out var utilization))
        {
            throw Invalid();
        }

        if (utilization.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (utilization.ValueKind != JsonValueKind.Number ||
            !utilization.TryGetDouble(out var value) ||
            !double.IsFinite(value))
        {
            throw Invalid();
        }

        return (decimal)Math.Clamp(value, 0d, 100d);
    }

    private static DateTimeOffset? ReadReset(JsonElement window)
    {
        if (!window.TryGetProperty("resets_at", out var reset))
        {
            throw Invalid();
        }

        if (reset.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return reset.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(
                reset.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var value)
            ? value
            : throw Invalid();
    }

    /// <summary>An absent or null optional object is skipped; any other shape is invalid.</summary>
    private static bool TryGetObject(JsonElement parent, string name, out JsonElement value)
    {
        if (!parent.TryGetProperty(name, out value) || value.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        return value.ValueKind == JsonValueKind.Object ? true : throw Invalid();
    }

    private static string CreateSlug(string name)
    {
        var slug = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                slug.Append(char.ToLowerInvariant(character));
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        return slug.ToString().Trim('-');
    }

    private static ClaudeCodeUsageException Invalid() =>
        new(QuotaFailureKind.Malformed, "The Claude Code usage response was invalid.");
}
