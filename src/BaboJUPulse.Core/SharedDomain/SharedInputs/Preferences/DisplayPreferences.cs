namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

public sealed record DisplayMetricPreference(DisplayMetricId Id, bool Visible);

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
}

public enum DisplayPreferencesLoadStatus
{
    Missing,
    Valid,
    Invalid,
    UnsupportedVersion,
}

public sealed record DisplayPreferencesLoadResult(
    DisplayPreferences Preferences,
    DisplayPreferencesLoadStatus Status)
{
    public bool RequiresRecovery =>
        Status is DisplayPreferencesLoadStatus.Invalid or DisplayPreferencesLoadStatus.UnsupportedVersion;

    public string? RecoveryMessage => Status switch
    {
        DisplayPreferencesLoadStatus.Invalid =>
            "Saved account order preferences could not be read. Defaults are in use and the original file was preserved. Open Settings to reset the preferences.",
        DisplayPreferencesLoadStatus.UnsupportedVersion =>
            "Saved account order preferences use an unsupported version. Defaults are in use and the original file was preserved. Open Settings to reset the preferences.",
        _ => null,
    };
}
