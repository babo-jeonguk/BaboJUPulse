using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

internal sealed class VerifiedPreferenceFile
{
    internal const int MaximumFileBytes = 64 * 1024;

    private readonly IPreferenceFileSystem _fileSystem;
    private readonly string _preferenceName;
    private readonly Func<string, bool> _isValid;

    /// <param name="preferenceName">The document's own name, not a path or user input.</param>
    internal VerifiedPreferenceFile(
        string filePath,
        IPreferenceFileSystem fileSystem,
        string preferenceName,
        Func<string, bool> isValid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(preferenceName);
        ArgumentNullException.ThrowIfNull(isValid);
        FilePath = Path.GetFullPath(filePath);
        _fileSystem = fileSystem;
        _preferenceName = preferenceName;
        _isValid = isValid;
    }

    internal string FilePath { get; }

    internal static string GetDefaultPath(string preferenceName)
    {
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException("The local application data directory is unavailable.");
        }

        return Path.Combine(localApplicationData, "BaboJUPulse", $"{preferenceName}-preferences.json");
    }

    internal Task<PreferenceFileReadResult> ReadAsync(CancellationToken cancellationToken) =>
        _fileSystem.ReadAllTextAsync(FilePath, MaximumFileBytes, cancellationToken);

    /// <summary>
    /// Returns false after an expected storage failure or for text that the store cannot load.
    /// Cancellation throws, and is observed until the replacement starts.
    /// </summary>
    internal async Task<bool> TryReplaceAsync(Func<string> serialize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serialize);

        string? temporaryPath = null;
        try
        {
            temporaryPath = PrepareTemporaryPath();
            var text = serialize();
            if (!_isValid(text))
            {
                return false;
            }

            await _fileSystem
                .WriteAllTextAsync(temporaryPath, text, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var readBack = await _fileSystem
                .ReadAllTextAsync(temporaryPath, MaximumFileBytes, cancellationToken)
                .ConfigureAwait(false);
            if (readBack.Status != PreferenceFileReadStatus.Success || !_isValid(readBack.Text))
            {
                return false;
            }

            // From here on, the replacement commits or fails. A later cancellation must not hide a
            // durable success.
            cancellationToken.ThrowIfCancellationRequested();
            _fileSystem.MoveReplace(temporaryPath, FilePath);
            temporaryPath = null;
            return true;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return false;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                _ = TryDelete(temporaryPath);
            }
        }
    }

    /// <summary>
    /// An absent document counts as success. Cancellation is observed only before the delete.
    /// </summary>
    internal bool TryReset(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return TryDelete(FilePath);
    }

    private string PrepareTemporaryPath()
    {
        var directory = Path.GetDirectoryName(FilePath) ??
            throw new InvalidOperationException($"The {_preferenceName} preference directory is unavailable.");
        _fileSystem.CreateDirectory(directory);
        return Path.Combine(
            directory,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp"));
    }

    private bool TryDelete(string path)
    {
        try
        {
            _fileSystem.Delete(path);
            return true;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return false;
        }
    }

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            NotSupportedException or
            System.Security.SecurityException;
}
