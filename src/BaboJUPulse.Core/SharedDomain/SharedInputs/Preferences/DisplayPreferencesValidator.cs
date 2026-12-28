using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

internal enum DisplayPreferencesParseStatus
{
    Valid,
    Invalid,
    UnsupportedVersion,
}

internal sealed record DisplayPreferencesParseResult(
    DisplayPreferencesParseStatus Status,
    DisplayPreferences Preferences)
{
    internal static DisplayPreferencesParseResult Invalid { get; } = new(
        DisplayPreferencesParseStatus.Invalid,
        DisplayPreferences.Default);
}

/// <summary>
/// Strict parser for the versioned display preference document. It rejects duplicate
/// properties, unknown shape, duplicate or unknown metric identifiers, duplicate account
/// identifiers, and oversized account order arrays without rewriting the input.
/// </summary>
internal static class DisplayPreferencesValidator
{
    internal const int CurrentVersion = 1;
    internal const int MaximumAccountOrderEntries = 32;

    private static readonly HashSet<string> RootPropertyNames = new(StringComparer.Ordinal)
    {
        "version",
        "metrics",
        "accountOrder",
    };

    private static readonly HashSet<string> MetricPropertyNames = new(StringComparer.Ordinal)
    {
        "id",
        "visible",
    };

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    internal static DisplayPreferencesParseResult Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using var document = JsonDocument.Parse(
                json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                });
            return ParseRoot(document.RootElement);
        }
        catch (JsonException)
        {
            return DisplayPreferencesParseResult.Invalid;
        }
    }

    private static DisplayPreferencesParseResult ParseRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !TryReadProperties(root, RootPropertyNames, out var properties) ||
            properties.Count != RootPropertyNames.Count)
        {
            return DisplayPreferencesParseResult.Invalid;
        }

        if (properties["version"].ValueKind != JsonValueKind.Number ||
            !properties["version"].TryGetInt32(out var version))
        {
            return DisplayPreferencesParseResult.Invalid;
        }

        if (version != CurrentVersion)
        {
            return new DisplayPreferencesParseResult(
                DisplayPreferencesParseStatus.UnsupportedVersion,
                DisplayPreferences.Default);
        }

        if (!TryParseMetrics(properties["metrics"], out var metrics) ||
            !TryParseAccountOrder(properties["accountOrder"], out var accountOrder))
        {
            return DisplayPreferencesParseResult.Invalid;
        }

        return new DisplayPreferencesParseResult(
            DisplayPreferencesParseStatus.Valid,
            new DisplayPreferences
            {
                Metrics = metrics,
                AccountOrder = accountOrder,
            });
    }

    private static bool TryReadProperties(
        JsonElement element,
        HashSet<string> allowedNames,
        out Dictionary<string, JsonElement> properties)
    {
        properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowedNames.Contains(property.Name) ||
                !properties.TryAdd(property.Name, property.Value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseMetrics(JsonElement element, out IReadOnlyList<DisplayMetricPreference> metrics)
    {
        metrics = [];
        if (element.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var count = element.GetArrayLength();
        var currentCount = DisplayMetricIds.DefaultOrder.Count;
        var isLegacy = count == currentCount + 1;
        if (count != currentCount && !isLegacy)
        {
            return false;
        }

        var parsed = new List<DisplayMetricPreference>(currentCount);
        var seen = new HashSet<DisplayMetricId>();
        foreach (var item in element.EnumerateArray())
        {
            if (!TryParseMetricPreference(item, seen, out var preference))
            {
                return false;
            }

            if (preference.Id != DisplayMetricId.GpuSharedMemory)
            {
                parsed.Add(preference);
            }
        }

        if (isLegacy != seen.Contains(DisplayMetricId.GpuSharedMemory) ||
            parsed.Count != currentCount ||
            !DisplayMetricIds.DefaultOrder.All(seen.Contains))
        {
            return false;
        }

        metrics = parsed;
        return true;
    }

    private static bool TryParseMetricPreference(
        JsonElement item,
        HashSet<DisplayMetricId> seen,
        [NotNullWhen(true)] out DisplayMetricPreference? preference)
    {
        preference = null;
        if (item.ValueKind != JsonValueKind.Object ||
            !TryReadProperties(item, MetricPropertyNames, out var properties) ||
            properties.Count != MetricPropertyNames.Count)
        {
            return false;
        }

        if (properties["id"].ValueKind != JsonValueKind.String ||
            !DisplayMetricIds.TryParse(properties["id"].GetString(), out var metric) ||
            !seen.Add(metric) ||
            properties["visible"].ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        preference = new DisplayMetricPreference(metric, properties["visible"].GetBoolean());
        return true;
    }

    private static bool TryParseAccountOrder(JsonElement element, out IReadOnlyList<Guid> accountOrder)
    {
        accountOrder = [];
        if (element.ValueKind != JsonValueKind.Array ||
            element.GetArrayLength() > MaximumAccountOrderEntries)
        {
            return false;
        }

        var parsed = new List<Guid>(element.GetArrayLength());
        var seen = new HashSet<Guid>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String ||
                !Guid.TryParseExact(item.GetString(), "D", out var accountId) ||
                accountId == Guid.Empty ||
                !seen.Add(accountId))
            {
                return false;
            }

            parsed.Add(accountId);
        }

        accountOrder = parsed;
        return true;
    }

    internal static string Serialize(DisplayPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var file = new SerializedDisplayPreferences
        {
            Version = CurrentVersion,
            Metrics = preferences.Metrics
                .Select(metric => new SerializedDisplayMetricPreference
                {
                    Id = DisplayMetricIds.ToStableId(metric.Id),
                    Visible = metric.Visible,
                })
                .ToArray(),
            AccountOrder = preferences.AccountOrder
                .Select(accountId => accountId.ToString("D", CultureInfo.InvariantCulture))
                .ToArray(),
        };

        return JsonSerializer.Serialize(file, SerializerOptions);
    }

    private sealed record SerializedDisplayPreferences
    {
        public int Version { get; init; }

        public IReadOnlyList<SerializedDisplayMetricPreference> Metrics { get; init; } = [];

        public IReadOnlyList<string> AccountOrder { get; init; } = [];
    }

    private sealed record SerializedDisplayMetricPreference
    {
        public string Id { get; init; } = string.Empty;

        public bool Visible { get; init; }
    }
}
