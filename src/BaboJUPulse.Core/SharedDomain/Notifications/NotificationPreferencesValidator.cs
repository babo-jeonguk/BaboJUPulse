using System.Text.Json;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

internal enum NotificationPreferencesParseStatus
{
    Valid,
    Invalid,
    UnsupportedVersion,
}

internal sealed record NotificationPreferencesParseResult(
    NotificationPreferencesParseStatus Status,
    NotificationPreferences Preferences)
{
    internal static NotificationPreferencesParseResult Invalid { get; } = new(
        NotificationPreferencesParseStatus.Invalid,
        NotificationPreferences.Default);
}

/// <summary>
/// Strict parser and serializer for the versioned notification preference document. It
/// rejects duplicate properties, unknown shape, out-of-range thresholds, and unsupported
/// versions without rewriting the original input.
/// </summary>
internal static class NotificationPreferencesValidator
{
    internal const int CurrentVersion = 1;

    private static readonly HashSet<string> RootPropertyNames = new(StringComparer.Ordinal)
    {
        "version",
        "enabled",
        "resourceAlertsEnabled",
        "quotaAlertsEnabled",
        "resourceHighPercent",
        "resourceClearPercent",
        "quotaLowRemainingPercent",
        "quotaClearRemainingPercent",
    };

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    internal static NotificationPreferencesParseResult Parse(string json)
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
            return NotificationPreferencesParseResult.Invalid;
        }
    }

    private static NotificationPreferencesParseResult ParseRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !TryReadProperties(root, out var properties) ||
            properties.Count != RootPropertyNames.Count)
        {
            return NotificationPreferencesParseResult.Invalid;
        }

        if (properties["version"].ValueKind != JsonValueKind.Number ||
            !properties["version"].TryGetInt32(out var version))
        {
            return NotificationPreferencesParseResult.Invalid;
        }

        if (version != CurrentVersion)
        {
            return new NotificationPreferencesParseResult(
                NotificationPreferencesParseStatus.UnsupportedVersion,
                NotificationPreferences.Default);
        }

        if (!TryReadBoolean(properties["enabled"], out var isEnabled) ||
            !TryReadBoolean(properties["resourceAlertsEnabled"], out var resourceAlertsEnabled) ||
            !TryReadBoolean(properties["quotaAlertsEnabled"], out var quotaAlertsEnabled) ||
            !TryReadInteger(properties["resourceHighPercent"], out var resourceHighPercent) ||
            !TryReadInteger(properties["resourceClearPercent"], out var resourceClearPercent) ||
            !TryReadInteger(properties["quotaLowRemainingPercent"], out var quotaLowRemainingPercent) ||
            !TryReadInteger(properties["quotaClearRemainingPercent"], out var quotaClearRemainingPercent))
        {
            return NotificationPreferencesParseResult.Invalid;
        }

        var validation = NotificationPreferences.TryCreate(
            isEnabled,
            resourceAlertsEnabled,
            quotaAlertsEnabled,
            resourceHighPercent,
            resourceClearPercent,
            quotaLowRemainingPercent,
            quotaClearRemainingPercent);
        if (validation.Preferences is not { } preferences)
        {
            return NotificationPreferencesParseResult.Invalid;
        }

        return new NotificationPreferencesParseResult(
            NotificationPreferencesParseStatus.Valid,
            preferences);
    }

    private static bool TryReadInteger(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    private static bool TryReadBoolean(JsonElement element, out bool value)
    {
        value = false;
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    private static bool TryReadProperties(
        JsonElement element,
        out Dictionary<string, JsonElement> properties)
    {
        properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!RootPropertyNames.Contains(property.Name) ||
                !properties.TryAdd(property.Name, property.Value))
            {
                return false;
            }
        }

        return true;
    }

    internal static string Serialize(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var file = new SerializedNotificationPreferences
        {
            Version = CurrentVersion,
            Enabled = preferences.IsEnabled,
            ResourceAlertsEnabled = preferences.ResourceAlertsEnabled,
            QuotaAlertsEnabled = preferences.QuotaAlertsEnabled,
            ResourceHighPercent = preferences.ResourceHighPercent,
            ResourceClearPercent = preferences.ResourceClearPercent,
            QuotaLowRemainingPercent = preferences.QuotaLowRemainingPercent,
            QuotaClearRemainingPercent = preferences.QuotaClearRemainingPercent,
        };

        return JsonSerializer.Serialize(file, SerializerOptions);
    }

    private sealed record SerializedNotificationPreferences
    {
        public int Version { get; init; }

        public bool Enabled { get; init; }

        public bool ResourceAlertsEnabled { get; init; }

        public bool QuotaAlertsEnabled { get; init; }

        public int ResourceHighPercent { get; init; }

        public int ResourceClearPercent { get; init; }

        public int QuotaLowRemainingPercent { get; init; }

        public int QuotaClearRemainingPercent { get; init; }
    }
}
