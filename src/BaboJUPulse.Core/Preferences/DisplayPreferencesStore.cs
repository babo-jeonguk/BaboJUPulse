using System.Globalization;
using System.IO;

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
    private readonly IPreferenceFileSystem _fileSystem;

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
            if (readBack.Status != PreferenceFileReadStatus.Success ||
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
