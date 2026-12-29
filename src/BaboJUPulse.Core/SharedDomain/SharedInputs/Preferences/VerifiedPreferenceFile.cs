using System.Globalization;
using System.IO;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

/// <summary>
/// One small preference document on disk. Reads are bounded, a replacement is staged beside
/// the document and read back before it takes its place, and a failed or canceled
/// replacement leaves the previous document intact. The owning store decides what the text
/// means and supplies the check for it.
/// </summary>
internal sealed class VerifiedPreferenceFile
{
    internal const int MaximumFileBytes = 64 * 1024;

    private readonly IPreferenceFileSystem _fileSystem;
    private readonly string _preferenceName;
    private readonly Func<string, bool> _isValid;

    /// <param name="filePath">The document path.</param>
    /// <param name="fileSystem">The file operations.</param>
    /// <param name="preferenceName">The document's own name, not a path or user input.</param>
    /// <param name="isValid">Whether the store can load the given text.</param>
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
    /// Returns true only when the staged document replaced the previous one. An expected
    /// storage failure or text the store cannot load returns false; cancellation throws.
    /// </summary>
    /// <param name="serialize">Produces the text once the directory is ready.</param>
    /// <param name="cancellationToken">Observed until the replacement starts.</param>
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

            // The last precommit cancellation boundary. Once the same-directory replace
            // starts, the outcome is either a verified commit or a storage failure; a
            // cancellation observed after the replace must not hide durable success.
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
    /// Deletes the document. An absent document is a success, and cancellation is observed
    /// only before the delete.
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
