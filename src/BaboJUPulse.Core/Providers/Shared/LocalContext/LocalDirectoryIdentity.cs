using System.IO;

namespace BaboJUPulse.Core.Providers.Shared.LocalContext;

/// <summary>
/// Produces a comparable identity for a local directory without reading its contents.
/// On Windows the identity comes from a directory handle and its final volume-GUID path,
/// so links, junctions, drive substitutions, and short names resolve to the same physical
/// directory. A path whose identity cannot be read fails closed rather than being reported
/// as a distinct context.
/// </summary>
internal static class LocalDirectoryIdentity
{
    internal static bool TryGetIdentity(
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
                reason = "The local context directory is unavailable.";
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
            reason = "The local context directory could not be resolved.";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            reason = "The local context directory could not be resolved.";
            return false;
        }
        catch (ArgumentException)
        {
            reason = "The local context path is invalid.";
            return false;
        }
        catch (NotSupportedException)
        {
            reason = "The local context path is not supported.";
            return false;
        }
    }

    internal static bool AreSame(string first, string second) =>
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
