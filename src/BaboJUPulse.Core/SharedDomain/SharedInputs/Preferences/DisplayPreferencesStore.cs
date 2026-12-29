namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

public enum DisplayPreferencesStoreOutcome
{
    Success,
    StorageFailure,
}

public sealed record DisplayPreferencesStoreResult(DisplayPreferencesStoreOutcome Outcome)
{
    public bool IsSuccess => Outcome == DisplayPreferencesStoreOutcome.Success;

    public static DisplayPreferencesStoreResult Success { get; } = new(DisplayPreferencesStoreOutcome.Success);

    public static DisplayPreferencesStoreResult StorageFailure { get; } =
        new(DisplayPreferencesStoreOutcome.StorageFailure);
}

/// <summary>
/// Stores the small non-secret display preference document beside the **Account
/// Collection**, never inside it. A missing file uses defaults; invalid or unsupported
/// content falls back to defaults without rewriting the original bytes. A successful save
/// is a same-directory atomic replacement, and a failed save leaves the previous file
/// intact. The caller must already hold the application-lifetime collection owner.
/// </summary>
public sealed class DisplayPreferencesStore
{
    public const int MaximumFileBytes = VerifiedPreferenceFile.MaximumFileBytes;

    private const string PreferenceName = "display";

    private readonly VerifiedPreferenceFile _file;

    public DisplayPreferencesStore()
        : this(DefaultFilePath)
    {
    }

    public DisplayPreferencesStore(string filePath)
        : this(filePath, PhysicalPreferenceFileSystem.Instance)
    {
    }

    internal DisplayPreferencesStore(string filePath, IPreferenceFileSystem fileSystem)
    {
        _file = new VerifiedPreferenceFile(
            filePath,
            fileSystem,
            PreferenceName,
            static text => DisplayPreferencesValidator.Parse(text).Status == DisplayPreferencesParseStatus.Valid);
    }

    public string FilePath => _file.FilePath;

    public static string DefaultFilePath => VerifiedPreferenceFile.GetDefaultPath(PreferenceName);

    public async Task<DisplayPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var read = await _file.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (read.Status == PreferenceFileReadStatus.Missing)
        {
            return new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Missing);
        }

        if (read.Status != PreferenceFileReadStatus.Success)
        {
            return new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Invalid);
        }

        var parse = DisplayPreferencesValidator.Parse(read.Text);
        return parse.Status switch
        {
            DisplayPreferencesParseStatus.Valid => new DisplayPreferencesLoadResult(
                parse.Preferences,
                DisplayPreferencesLoadStatus.Valid),
            DisplayPreferencesParseStatus.UnsupportedVersion => new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.UnsupportedVersion),
            _ => new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Invalid),
        };
    }

    public async Task<DisplayPreferencesStoreResult> SaveAsync(
        DisplayPreferences preferences,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var replaced = await _file
            .TryReplaceAsync(() => DisplayPreferencesValidator.Serialize(preferences), cancellationToken)
            .ConfigureAwait(false);
        return replaced ? DisplayPreferencesStoreResult.Success : DisplayPreferencesStoreResult.StorageFailure;
    }

    /// <summary>
    /// Explicitly resets preferences to the missing-file default state. The prior bytes
    /// are removed only by this user-approved action.
    /// </summary>
    public Task<DisplayPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_file.TryReset(cancellationToken)
            ? DisplayPreferencesStoreResult.Success
            : DisplayPreferencesStoreResult.StorageFailure);
}
