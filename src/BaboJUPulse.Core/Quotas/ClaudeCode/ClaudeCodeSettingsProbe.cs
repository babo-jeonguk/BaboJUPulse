namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Looks at whether the user's Claude settings file exists and how long it is. The app never
/// opens, reads, creates, or changes that file.
/// </summary>
public static class ClaudeCodeSettingsProbe
{
    // The shortest JSON object with a member is {"":0}, six bytes. Anything shorter, such as
    // {} with a line break, holds no setting that replacing the whole file could lose.
    private const int LongestFileWithoutSettings = 5;

    /// <summary>
    /// True only when the file is known to be missing or too short to hold a setting. A file
    /// that cannot be inspected, or is a link, counts as holding settings.
    /// </summary>
    public static bool HasNothingToKeep(string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        try
        {
            // Unlike FileInfo.Exists, this tells a missing file from an inaccessible one.
            // A link reports its own length, which says nothing about the file it opens.
            return (File.GetAttributes(settingsPath) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 &&
                new FileInfo(settingsPath).Length <= LongestFileWithoutSettings;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
