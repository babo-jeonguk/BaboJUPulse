using BaboJUPulse.Core.Providers.Shared.LocalContext;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>The app never reads the folder's contents; only the started Claude Code does.</summary>
public static class ClaudeCodeConfigDirectory
{
    public const string SettingKey = "claudeConfigDir";

    public static bool TryGetIdentity(
        string? configuredDirectory,
        out string identity,
        out string? reason)
    {
        identity = string.Empty;
        reason = null;
        if (string.IsNullOrWhiteSpace(configuredDirectory))
        {
            reason = "A Claude Code configuration directory is required.";
            return false;
        }

        if (!Path.IsPathFullyQualified(configuredDirectory))
        {
            reason = "The Claude Code configuration directory must be absolute.";
            return false;
        }

        return LocalDirectoryIdentity.TryGetIdentity(
            configuredDirectory,
            requireExisting: true,
            out identity,
            out reason);
    }

    public static bool TryReadStoredDirectory(
        IReadOnlyDictionary<string, string> settings,
        out string directory)
    {
        ArgumentNullException.ThrowIfNull(settings);
        directory = string.Empty;
        if (!settings.TryGetValue(SettingKey, out var value) ||
            string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        directory = value;
        return true;
    }
}
