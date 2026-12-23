using System.IO;
using BaboJUPulse.Core.Quotas.LocalContext;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Resolves the user-declared Claude Code configuration directory to a comparable local
/// directory identity. The directory is a routing and collision declaration only:
/// enrollment and refresh do not read its contents, settings, credentials, or
/// authentication state; the setup view checks only `statusLine` in its `settings.json`
/// while setup is open. On Windows the identity uses the shared directory-handle and final
/// volume-GUID primitive, so a junction, symbolic link, drive substitution, short name,
/// case difference, or trailing separator that resolves to the same physical directory is
/// rejected as the same context or fails closed when it cannot be resolved.
/// </summary>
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
