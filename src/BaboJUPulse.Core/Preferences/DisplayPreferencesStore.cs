using System.Globalization;
using System.IO;
using System.Text;

namespace BaboJUPulse.Core.Preferences;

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

internal enum DisplayPreferencesFileReadStatus
{
    Missing,
    Success,
    TooLarge,
    Failed,
}

internal sealed record DisplayPreferencesFileReadResult(
    DisplayPreferencesFileReadStatus Status,
    string Text)
{
    internal static DisplayPreferencesFileReadResult Missing { get; } =
        new(DisplayPreferencesFileReadStatus.Missing, string.Empty);

    internal static DisplayPreferencesFileReadResult Failed { get; } =
        new(DisplayPreferencesFileReadStatus.Failed, string.Empty);
}

internal interface IDisplayPreferencesFileSystem
{
    Task<DisplayPreferencesFileReadResult> ReadAllTextAsync(
        string path,
        int maximumBytes,
        CancellationToken cancellationToken);

    Task WriteAllTextAsync(string path, string text, CancellationToken cancellationToken);

    void MoveReplace(string sourcePath, string destinationPath);

    void Delete(string path);

    void CreateDirectory(string path);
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
    public const int MaximumFileBytes = 64 * 1024;

    private readonly string _filePath;
    private readonly IDisplayPreferencesFileSystem _fileSystem;

    public DisplayPreferencesStore()
        : this(DefaultFilePath)
    {
    }

    public DisplayPreferencesStore(string filePath)
        : this(filePath, PhysicalDisplayPreferencesFileSystem.Instance)
    {
    }

    internal DisplayPreferencesStore(string filePath, IDisplayPreferencesFileSystem fileSystem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(fileSystem);
        _filePath = Path.GetFullPath(filePath);
        _fileSystem = fileSystem;
    }

    public string FilePath => _filePath;

    public static string DefaultFilePath => CreateDefaultPath();

    public async Task<DisplayPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var read = await _fileSystem
            .ReadAllTextAsync(_filePath, MaximumFileBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Status == DisplayPreferencesFileReadStatus.Missing)
        {
            return new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Missing);
        }

        if (read.Status != DisplayPreferencesFileReadStatus.Success)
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

        string? temporaryPath = null;
        try
        {
            temporaryPath = CreateTemporaryPath();
            var json = DisplayPreferencesValidator.Serialize(preferences);
            if (DisplayPreferencesValidator.Parse(json).Status != DisplayPreferencesParseStatus.Valid)
            {
                return DisplayPreferencesStoreResult.StorageFailure;
            }

            await _fileSystem
                .WriteAllTextAsync(temporaryPath, json, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var readBack = await _fileSystem
                .ReadAllTextAsync(temporaryPath, MaximumFileBytes, cancellationToken)
                .ConfigureAwait(false);
            if (readBack.Status != DisplayPreferencesFileReadStatus.Success ||
                DisplayPreferencesValidator.Parse(readBack.Text).Status != DisplayPreferencesParseStatus.Valid)
            {
                return DisplayPreferencesStoreResult.StorageFailure;
            }

            // The last precommit cancellation boundary. Once the same-directory replace
            // starts, the outcome is either a verified commit or a storage failure; a
            // cancellation observed after the replace must not hide durable success.
            cancellationToken.ThrowIfCancellationRequested();
            _fileSystem.MoveReplace(temporaryPath, _filePath);
            temporaryPath = null;
            return DisplayPreferencesStoreResult.Success;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return DisplayPreferencesStoreResult.StorageFailure;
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
    /// Explicitly resets preferences to the missing-file default state. The prior bytes
    /// are removed only by this user-approved action.
    /// </summary>
    public Task<DisplayPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            _fileSystem.Delete(_filePath);
            return Task.FromResult(DisplayPreferencesStoreResult.Success);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return Task.FromResult(DisplayPreferencesStoreResult.StorageFailure);
        }
    }

    private string CreateTemporaryPath()
    {
        var directory = Path.GetDirectoryName(_filePath) ??
            throw new InvalidOperationException("The display preference directory is unavailable.");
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

        return Path.Combine(localApplicationData, "BaboJUPulse", "display-preferences.json");
    }
}

internal sealed class PhysicalDisplayPreferencesFileSystem : IDisplayPreferencesFileSystem
{
    private static readonly UTF8Encoding StrictUtf8Instance = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    internal static PhysicalDisplayPreferencesFileSystem Instance { get; } = new();

    public async Task<DisplayPreferencesFileReadResult> ReadAllTextAsync(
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
                    return new DisplayPreferencesFileReadResult(
                        DisplayPreferencesFileReadStatus.TooLarge,
                        string.Empty);
                }

                await buffer
                    .WriteAsync(chunk.AsMemory(0, read), cancellationToken)
                    .ConfigureAwait(false);
            }

            return new DisplayPreferencesFileReadResult(
                DisplayPreferencesFileReadStatus.Success,
                StrictUtf8Instance.GetString(buffer.ToArray()));
        }
        catch (FileNotFoundException)
        {
            return DisplayPreferencesFileReadResult.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return DisplayPreferencesFileReadResult.Missing;
        }
        catch (IOException)
        {
            return DisplayPreferencesFileReadResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return DisplayPreferencesFileReadResult.Failed;
        }
        catch (DecoderFallbackException)
        {
            return DisplayPreferencesFileReadResult.Failed;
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
        // File.Exists reports false for access and other filesystem failures as well as
        // absence. Delete directly and treat only a confirmed absent target as success so
        // an access or I/O failure cannot be mistaken for a durable reset.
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
