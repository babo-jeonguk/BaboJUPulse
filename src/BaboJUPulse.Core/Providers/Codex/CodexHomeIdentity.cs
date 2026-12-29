using System.IO;
using BaboJUPulse.Core.Providers.Shared.LocalContext;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// Resolves the effective Codex home used by the sanitized child process and produces a
/// comparable local directory identity. It never reads Codex configuration or
/// credential files. On Windows the identity comes from a directory handle and its final
/// volume-GUID path, so links, junctions, drive substitutions, and short names resolve to
/// the same physical directory. A path whose identity cannot be read fails closed rather
/// than being reported as a distinct context.
/// </summary>
public static class CodexHomeIdentity
{
    public static bool TryGetEffectiveHome(
        string? configuredHome,
        out string home,
        out string? reason) =>
        TryGetEffectiveHome(configuredHome, userProfile: null, out home, out reason);

    internal static bool TryGetEffectiveHome(
        string? configuredHome,
        string? userProfile,
        out string home,
        out string? reason)
    {
        if (!string.IsNullOrWhiteSpace(configuredHome))
        {
            if (!Path.IsPathFullyQualified(configuredHome))
            {
                home = string.Empty;
                reason = "The Codex home path must be absolute.";
                return false;
            }

            home = Path.GetFullPath(configuredHome);
        }
        else
        {
            var profile = string.IsNullOrWhiteSpace(userProfile)
                ? Environment.GetEnvironmentVariable("USERPROFILE")
                : userProfile;
            if (string.IsNullOrWhiteSpace(profile))
            {
                profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }

            if (string.IsNullOrWhiteSpace(profile))
            {
                home = string.Empty;
                reason = "The default Codex home could not be determined.";
                return false;
            }

            home = Path.Combine(profile, ".codex");
        }

        return TryGetIdentity(home, requireExisting: !string.IsNullOrWhiteSpace(configuredHome), out home, out reason);
    }

    public static bool TryGetIdentity(string path, out string identity, out string? reason) =>
        TryGetIdentity(path, requireExisting: true, out identity, out reason);

    private static bool TryGetIdentity(
        string path,
        bool requireExisting,
        out string identity,
        out string? reason) =>
        LocalDirectoryIdentity.TryGetIdentity(path, requireExisting, out identity, out reason);

    public static bool AreSame(string first, string second) =>
        LocalDirectoryIdentity.AreSame(first, second);
}
