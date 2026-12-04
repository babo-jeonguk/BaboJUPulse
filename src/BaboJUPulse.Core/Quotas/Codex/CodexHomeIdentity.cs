using System.IO;

namespace BaboJUPulse.Core.Quotas.Codex;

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
        out string? reason)
    {
        identity = string.Empty;
        reason = null;
        try
        {
            var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (requireExisting && !Directory.Exists(fullPath))
            {
                reason = "The Codex home directory is unavailable.";
                return false;
            }

            var resolved = Directory.Exists(fullPath)
                ? ResolveExistingPath(fullPath)
                : fullPath;
            identity = Normalize(resolved);
            return true;
        }
        catch (IOException)
        {
            reason = "The Codex home directory could not be resolved.";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            reason = "The Codex home directory could not be resolved.";
            return false;
        }
        catch (ArgumentException)
        {
            reason = "The Codex home path is invalid.";
            return false;
        }
        catch (NotSupportedException)
        {
            reason = "The Codex home path is not supported.";
            return false;
        }
    }

    public static bool AreSame(string first, string second) =>
        string.Equals(Normalize(first), Normalize(second), StringComparison.Ordinal);

    private static string ResolveExistingPath(string fullPath) =>
        OperatingSystem.IsWindows()
            ? WindowsPathIdentity.ResolveExistingDirectory(fullPath)
            : ResolveManagedLinkPath(fullPath);

    private static string ResolveManagedLinkPath(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
        {
            return fullPath;
        }

        var current = root;
        var remainder = fullPath[root.Length..];
        foreach (var segment in remainder.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var target = Directory.Exists(current)
                ? new DirectoryInfo(current).ResolveLinkTarget(returnFinalTarget: true)
                : null;
            if (target is not null)
            {
                current = target.FullName;
            }
        }

        return current;
    }

    private static string Normalize(string path)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return OperatingSystem.IsWindows() ? trimmed.ToUpperInvariant() : trimmed;
    }
}
