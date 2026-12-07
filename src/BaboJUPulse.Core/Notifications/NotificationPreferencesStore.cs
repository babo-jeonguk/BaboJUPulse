using System.Globalization;
using System.IO;
using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Notifications;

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
    public const int MaximumFileBytes = 64 * 1024;

    private readonly string _filePath;
    private readonly IPreferenceFileSystem _fileSystem;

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
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(fileSystem);
        _filePath = Path.GetFullPath(filePath);
        _fileSystem = fileSystem;
    }

    public string FilePath => _filePath;

    public static string DefaultFilePath => CreateDefaultPath();

    public async Task<NotificationPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var read = await _fileSystem
            .ReadAllTextAsync(_filePath, MaximumFileBytes, cancellationToken)
            .ConfigureAwait(false);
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

        string? temporaryPath = null;
        try
        {
            temporaryPath = CreateTemporaryPath();
            var json = NotificationPreferencesValidator.Serialize(preferences);
            if (NotificationPreferencesValidator.Parse(json).Status != NotificationPreferencesParseStatus.Valid)
            {
                return NotificationPreferencesStoreResult.StorageFailure;
            }

            await _fileSystem
                .WriteAllTextAsync(temporaryPath, json, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var readBack = await _fileSystem
                .ReadAllTextAsync(temporaryPath, MaximumFileBytes, cancellationToken)
                .ConfigureAwait(false);
            if (readBack.Status != PreferenceFileReadStatus.Success ||
                NotificationPreferencesValidator.Parse(readBack.Text).Status !=
                    NotificationPreferencesParseStatus.Valid)
            {
                return NotificationPreferencesStoreResult.StorageFailure;
            }

            cancellationToken.ThrowIfCancellationRequested();
            _fileSystem.MoveReplace(temporaryPath, _filePath);
            temporaryPath = null;
            return NotificationPreferencesStoreResult.Success;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return NotificationPreferencesStoreResult.StorageFailure;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                TryDelete(temporaryPath);
            }
        }
    }

    /// <summary>
    /// Explicitly resets notifications to the all-off missing-file state. The prior bytes
    /// are removed only by this user-approved action.
    /// </summary>
    public Task<NotificationPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            _fileSystem.Delete(_filePath);
            return Task.FromResult(NotificationPreferencesStoreResult.Success);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return Task.FromResult(NotificationPreferencesStoreResult.StorageFailure);
        }
    }

    private string CreateTemporaryPath()
    {
        var directory = Path.GetDirectoryName(_filePath) ??
            throw new InvalidOperationException("The notification preference directory is unavailable.");
        _fileSystem.CreateDirectory(directory);
        return Path.Combine(
            directory,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{Path.GetFileName(_filePath)}.{Guid.NewGuid():N}.tmp"));
    }

    private void TryDelete(string path)
    {
        try
        {
            _fileSystem.Delete(path);
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
        }
    }

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            NotSupportedException or
            System.Security.SecurityException;

    private static string CreateDefaultPath()
    {
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException("The local application data directory is unavailable.");
        }

        return Path.Combine(localApplicationData, "BaboJUPulse", "notification-preferences.json");
    }
}
