using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

public enum NotificationPreferencesLoadStatus
{
    Valid,
    Missing,
    Invalid,
    UnsupportedVersion,
}

/// <summary>
/// The applied notification preferences and whether the durable document was missing,
/// valid, invalid, or an unsupported version. Invalid content falls back to the
/// all-off defaults and the original bytes are preserved until an explicit reset or
/// successful apply replaces them.
/// </summary>
public sealed record NotificationPreferencesLoadResult(
    NotificationPreferences Preferences,
    NotificationPreferencesLoadStatus Status)
{
    public string? RecoveryMessage => Status switch
    {
        NotificationPreferencesLoadStatus.Invalid =>
            "Saved notification preferences could not be read. Notifications stay off and the original file is preserved until you apply settings or reset them.",
        NotificationPreferencesLoadStatus.UnsupportedVersion =>
            "Saved notification preferences use an unsupported version. Notifications stay off and the original file is preserved until you apply settings or reset them.",
        _ => null,
    };
}

public enum NotificationPreferencesStoreOutcome
{
    Success,
    StorageFailure,
}

public sealed record NotificationPreferencesStoreResult(NotificationPreferencesStoreOutcome Outcome)
{
    public bool IsSuccess => Outcome == NotificationPreferencesStoreOutcome.Success;

    public static NotificationPreferencesStoreResult Success { get; } = new(
        NotificationPreferencesStoreOutcome.Success);

    public static NotificationPreferencesStoreResult StorageFailure { get; } = new(
        NotificationPreferencesStoreOutcome.StorageFailure);
}

/// <summary>
/// Stores the small non-secret notification preference document beside the **Account
/// Collection** and display preferences, never inside either of them. A missing file
/// means all notifications are off. A successful save is a same-directory atomic
/// replacement, and a failed save leaves the previous file intact. The caller must
/// already hold the application-lifetime collection owner.
/// </summary>
public sealed class NotificationPreferencesStore
{
    public const int MaximumFileBytes = VerifiedPreferenceFile.MaximumFileBytes;

    private const string PreferenceName = "notification";

    private readonly VerifiedPreferenceFile _file;

    public NotificationPreferencesStore()
        : this(DefaultFilePath)
    {
    }

    public NotificationPreferencesStore(string filePath)
        : this(filePath, PhysicalPreferenceFileSystem.Instance)
    {
    }

    internal NotificationPreferencesStore(
        string filePath,
        IPreferenceFileSystem fileSystem)
    {
        _file = new VerifiedPreferenceFile(
            filePath,
            fileSystem,
            PreferenceName,
            static text => NotificationPreferencesValidator.Parse(text).Status == NotificationPreferencesParseStatus.Valid);
    }

    public string FilePath => _file.FilePath;

    public static string DefaultFilePath => VerifiedPreferenceFile.GetDefaultPath(PreferenceName);

    public async Task<NotificationPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var read = await _file.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (read.Status == PreferenceFileReadStatus.Missing)
        {
            return new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Missing);
        }

        if (read.Status != PreferenceFileReadStatus.Success)
        {
            return new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Invalid);
        }

        var parse = NotificationPreferencesValidator.Parse(read.Text);
        return parse.Status switch
        {
            NotificationPreferencesParseStatus.Valid => new NotificationPreferencesLoadResult(
                parse.Preferences,
                NotificationPreferencesLoadStatus.Valid),
            NotificationPreferencesParseStatus.UnsupportedVersion => new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.UnsupportedVersion),
            _ => new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Invalid),
        };
    }

    public async Task<NotificationPreferencesStoreResult> SaveAsync(
        NotificationPreferences preferences,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var replaced = await _file
            .TryReplaceAsync(() => NotificationPreferencesValidator.Serialize(preferences), cancellationToken)
            .ConfigureAwait(false);
        return replaced ? NotificationPreferencesStoreResult.Success : NotificationPreferencesStoreResult.StorageFailure;
    }

    /// <summary>
    /// Explicitly resets notifications to the all-off missing-file state. The prior bytes
    /// are removed only by this user-approved action.
    /// </summary>
    public Task<NotificationPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_file.TryReset(cancellationToken)
            ? NotificationPreferencesStoreResult.Success
            : NotificationPreferencesStoreResult.StorageFailure);
}
