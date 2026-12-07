using System.Globalization;
using System.IO;
using System.Text;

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

internal enum NotificationPreferencesFileReadStatus
{
    Missing,
    Success,
    TooLarge,
    Failed,
}

internal sealed record NotificationPreferencesFileReadResult(
    NotificationPreferencesFileReadStatus Status,
    string Text)
{
    internal static NotificationPreferencesFileReadResult Missing { get; } = new(
        NotificationPreferencesFileReadStatus.Missing,
        string.Empty);

    internal static NotificationPreferencesFileReadResult Failed { get; } = new(
        NotificationPreferencesFileReadStatus.Failed,
        string.Empty);
}

internal interface INotificationPreferencesFileSystem
{
    Task<NotificationPreferencesFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken);

    Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken);

    void MoveReplace(string sourcePath, string destinationPath);

    void Delete(string path);

    void CreateDirectory(string path);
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
    private readonly INotificationPreferencesFileSystem _fileSystem;

    public NotificationPreferencesStore()
        : this(DefaultFilePath)
    {
    }

    public NotificationPreferencesStore(string filePath)
        : this(filePath, PhysicalNotificationPreferencesFileSystem.Instance)
    {
    }

    internal NotificationPreferencesStore(
        string filePath,
        INotificationPreferencesFileSystem fileSystem)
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
        if (read.Status == NotificationPreferencesFileReadStatus.Missing)
        {
            return new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Missing);
        }

        if (read.Status != NotificationPreferencesFileReadStatus.Success)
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
            if (readBack.Status != NotificationPreferencesFileReadStatus.Success ||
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

internal sealed class PhysicalNotificationPreferencesFileSystem : INotificationPreferencesFileSystem
{
    private static readonly UTF8Encoding StrictUtf8Instance = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    internal static PhysicalNotificationPreferencesFileSystem Instance { get; } = new();

    public async Task<NotificationPreferencesFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > maximumBytes)
                {
                    return new NotificationPreferencesFileReadResult(
                        NotificationPreferencesFileReadStatus.TooLarge,
                        string.Empty);
                }

                await buffer
                    .WriteAsync(chunk.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
            }

            return new NotificationPreferencesFileReadResult(
                NotificationPreferencesFileReadStatus.Success,
                StrictUtf8Instance.GetString(buffer.ToArray()));
        }
        catch (FileNotFoundException)
        {
            return NotificationPreferencesFileReadResult.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return NotificationPreferencesFileReadResult.Missing;
        }
        catch (IOException)
        {
            return NotificationPreferencesFileReadResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return NotificationPreferencesFileReadResult.Failed;
        }
        catch (DecoderFallbackException)
        {
            return NotificationPreferencesFileReadResult.Failed;
        }
    }

    public async Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public void MoveReplace(string sourcePath, string destinationPath) =>
        File.Move(sourcePath, destinationPath, overwrite: true);

    public void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);
}
