namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// One supported metric in the user's display order with its independent visibility.
/// A hidden metric remains sampled; this value never controls collection.
/// </summary>
public sealed record DisplayMetricPreference(DisplayMetricId Id, bool Visible);

/// <summary>
/// The validated, non-secret display preferences. Account order contains only local
/// <see cref="Quotas.QuotaAccountId"/> values and never a provider, alias, index, or
/// authentication context.
/// </summary>
public sealed record DisplayPreferences
{
    private static readonly DisplayPreferences DefaultValue = new()
    {
        Metrics = DisplayMetricIds.DefaultOrder
            .Select(metric => new DisplayMetricPreference(metric, Visible: true))
            .ToArray(),
        AccountOrder = [],
    };

    public required IReadOnlyList<DisplayMetricPreference> Metrics { get; init; }

    public required IReadOnlyList<Guid> AccountOrder { get; init; }

    public static DisplayPreferences Default => DefaultValue;

    public bool IsVisible(DisplayMetricId metric) =>
        Metrics.FirstOrDefault(preference => preference.Id == metric)?.Visible ?? false;

    /// <summary>
    /// True when the metric layout is exactly the built-in default. Saving only an
    /// account order therefore keeps the original tooltip headline order.
    /// </summary>
    public bool HasDefaultMetricPresentation =>
        Metrics.Count == DisplayMetricIds.DefaultOrder.Count &&
        Metrics
            .Select((metric, index) => metric.Id == DisplayMetricIds.DefaultOrder[index] && metric.Visible)
            .All(isDefault => isDefault);

    public IReadOnlyList<DisplayMetricId> VisibleMetricOrder =>
        Metrics.Where(preference => preference.Visible).Select(preference => preference.Id).ToArray();
}

public enum DisplayPreferencesLoadStatus
{
    Missing,
    Valid,
    Invalid,
    UnsupportedVersion,
}

/// <summary>
/// A preference load result. Missing or invalid state falls back to safe display defaults;
/// invalid or unsupported content is never rewritten by the load itself.
/// </summary>
public sealed record DisplayPreferencesLoadResult(
    DisplayPreferences Preferences,
    DisplayPreferencesLoadStatus Status)
{
    public bool RequiresRecovery =>
        Status is DisplayPreferencesLoadStatus.Invalid or DisplayPreferencesLoadStatus.UnsupportedVersion;

    public bool IsCustomized => Status == DisplayPreferencesLoadStatus.Valid;

    public string? RecoveryMessage => Status switch
    {
        DisplayPreferencesLoadStatus.Invalid =>
            "Saved display preferences could not be read. Defaults are in use and the original file was preserved. Open Settings to reset the preferences.",
        DisplayPreferencesLoadStatus.UnsupportedVersion =>
            "Saved display preferences use an unsupported version. Defaults are in use and the original file was preserved. Open Settings to reset the preferences.",
        _ => null,
    };
}
