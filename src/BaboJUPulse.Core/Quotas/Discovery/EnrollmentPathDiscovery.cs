using System.Collections.ObjectModel;
using System.IO;

namespace BaboJUPulse.Core.Quotas.Discovery;

/// <summary>
/// The bounded result of one read-only discovery pass. <see cref="IsComplete"/> is false
/// when a bound truncated the search or an inaccessible location or source failure left
/// the result partial; callers then keep manual selection instead of guessing.
/// </summary>
public sealed record EnrollmentDiscoveryResult(
    IReadOnlyList<string> Candidates,
    bool IsComplete)
{
    public static EnrollmentDiscoveryResult Complete(IReadOnlyList<string> candidates) =>
        new(candidates, IsComplete: true);

    public static EnrollmentDiscoveryResult Incomplete(IReadOnlyList<string> candidates) =>
        new(candidates, IsComplete: false);

    public static EnrollmentDiscoveryResult Empty { get; } =
        Complete(Array.Empty<string>());
}

/// <summary>
/// Bounded read-only Windows-style local path discovery for Add account enrollment.
/// It searches explicit local absolute PATH entries for exact executable names, or one
/// Claude Code configuration directory from an explicit environment setting or the
/// default user profile location. It never searches the current directory, network
/// paths, wrappers, reparse redirects, or arbitrary directory contents, and never
/// launches a candidate or reads credentials or configuration contents.
/// </summary>
public static class EnrollmentPathDiscovery
{
    public const int MaximumPathEntries = 64;
    public const int MaximumCandidates = 8;
    public const int MaximumPathLength = 32767;
    public const int MaximumPathComponents = 64;
    public const string PathVariable = "PATH";
    public const string ClaudeConfigDirectoryVariable = "CLAUDE_CONFIG_DIR";
    public const string UserProfileVariable = "USERPROFILE";
    public const string CodexExecutableName = "codex.exe";
    public const string AntigravityExecutableName = "antigravity.exe";
    public const string AgyExecutableName = "agy.exe";
    public const string ClaudeConfigDirectoryName = ".claude";

    private static readonly string[] CodexExecutableNames = [CodexExecutableName];
    private static readonly string[] AntigravityExecutableNames =
        [AntigravityExecutableName, AgyExecutableName];

    public static Task<EnrollmentDiscoveryResult> DiscoverAsync(
        EnrollmentDiscoveryTarget target,
        IEnrollmentDiscoverySource source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        return target switch
        {
            EnrollmentDiscoveryTarget.CodexExecutable =>
                DiscoverExecutablesAsync(source, CodexExecutableNames, cancellationToken),
            EnrollmentDiscoveryTarget.AntigravityExecutable =>
                DiscoverExecutablesAsync(source, AntigravityExecutableNames, cancellationToken),
            EnrollmentDiscoveryTarget.ClaudeCodeConfigDirectory =>
                DiscoverClaudeConfigDirectoryAsync(source, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unknown discovery target."),
        };
    }

    private static async Task<EnrollmentDiscoveryResult> DiscoverExecutablesAsync(
        IEnrollmentDiscoverySource source,
        string[] fileNames,
        CancellationToken cancellationToken)
    {
        var pathValue = source.GetEnvironmentVariable(PathVariable);
        if (string.IsNullOrWhiteSpace(pathValue))
        {
            return EnrollmentDiscoveryResult.Empty;
        }

        if (!TryNormalizeLocalPath(source.GetCurrentDirectory(), out var currentDirectory))
        {
            return EnrollmentDiscoveryResult.Incomplete(Array.Empty<string>());
        }

        cancellationToken.ThrowIfCancellationRequested();
        var currentInspection = await InspectAsync(
            source,
            currentDirectory,
            EnrollmentDiscoveryPathKind.Directory,
            cancellationToken).ConfigureAwait(false);
        if (!currentInspection.IsReliable ||
            !currentInspection.Status.IsAccessible ||
            !currentInspection.Status.IsUsable(EnrollmentDiscoveryPathKind.Directory) ||
            currentInspection.Status.DirectoryIdentity is not { } currentDirectoryIdentity)
        {
            return EnrollmentDiscoveryResult.Incomplete(Array.Empty<string>());
        }

        var entries = pathValue.Split(';');
        var candidates = new List<string>();
        var candidateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directoryIdentities = new HashSet<EnrollmentDiscoveryDirectoryIdentity>();
        var complete = true;
        var limitReached = false;
        for (var index = 0; index < entries.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (index >= MaximumPathEntries)
            {
                complete = false;
                break;
            }

            if (!TryReadEntryDirectory(entries[index], out var directory))
            {
                continue;
            }

            var directoryInspection = await InspectAsync(
                source,
                directory,
                EnrollmentDiscoveryPathKind.Directory,
                cancellationToken).ConfigureAwait(false);
            if (!directoryInspection.IsReliable)
            {
                complete = false;
                continue;
            }

            if (!directoryInspection.Status.IsAccessible)
            {
                complete = false;
                continue;
            }

            if (!directoryInspection.Status.IsUsable(EnrollmentDiscoveryPathKind.Directory))
            {
                continue;
            }

            if (directoryInspection.Status.DirectoryIdentity is not { } directoryIdentity)
            {
                complete = false;
                continue;
            }

            if (directoryIdentity == currentDirectoryIdentity ||
                !directoryIdentities.Add(directoryIdentity))
            {
                continue;
            }

            foreach (var fileName in fileNames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var candidate = Combine(directory, fileName);
                if (!candidateKeys.Add(NormalizeKey(candidate)))
                {
                    continue;
                }

                var fileInspection = await InspectAsync(
                    source,
                    candidate,
                    EnrollmentDiscoveryPathKind.File,
                    cancellationToken).ConfigureAwait(false);
                if (!fileInspection.IsReliable)
                {
                    complete = false;
                    continue;
                }

                if (!fileInspection.Status.IsAccessible)
                {
                    complete = false;
                    continue;
                }

                if (!fileInspection.Status.IsUsable(EnrollmentDiscoveryPathKind.File))
                {
                    continue;
                }

                if (candidates.Count >= MaximumCandidates)
                {
                    complete = false;
                    limitReached = true;
                    break;
                }

                candidates.Add(candidate);
            }

            if (limitReached)
            {
                break;
            }
        }

        IReadOnlyList<string> result = new ReadOnlyCollection<string>(candidates);
        return complete
            ? EnrollmentDiscoveryResult.Complete(result)
            : EnrollmentDiscoveryResult.Incomplete(result);
    }

    private static async Task<EnrollmentDiscoveryResult> DiscoverClaudeConfigDirectoryAsync(
        IEnrollmentDiscoverySource source,
        CancellationToken cancellationToken)
    {
        string candidate;
        var configured = source.GetEnvironmentVariable(ClaudeConfigDirectoryVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!TryNormalizeLocalPath(configured, out var explicitDirectory))
            {
                return EnrollmentDiscoveryResult.Empty;
            }

            candidate = explicitDirectory;
        }
        else
        {
            var profile = source.GetEnvironmentVariable(UserProfileVariable);
            if (!TryNormalizeLocalPath(profile, out var userProfile))
            {
                return EnrollmentDiscoveryResult.Incomplete(Array.Empty<string>());
            }

            candidate = Combine(userProfile, ClaudeConfigDirectoryName);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var inspection = await InspectAsync(
            source,
            candidate,
            EnrollmentDiscoveryPathKind.Directory,
            cancellationToken).ConfigureAwait(false);
        if (!inspection.IsReliable)
        {
            return EnrollmentDiscoveryResult.Incomplete(Array.Empty<string>());
        }

        if (!inspection.Status.IsUsable(EnrollmentDiscoveryPathKind.Directory))
        {
            return inspection.Status.IsAccessible
                ? EnrollmentDiscoveryResult.Empty
                : EnrollmentDiscoveryResult.Incomplete(Array.Empty<string>());
        }

        return EnrollmentDiscoveryResult.Complete([candidate]);
    }

    private static bool TryReadEntryDirectory(
        string rawEntry,
        out string directory)
    {
        directory = string.Empty;
        if (!TryNormalizeLocalPath(rawEntry, out var normalized))
        {
            return false;
        }

        directory = normalized;
        return true;
    }

    private static async Task<EnrollmentDiscoveryInspection> InspectAsync(
        IEnrollmentDiscoverySource source,
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken)
    {
        try
        {
            var status = await source.InspectAsync(path, kind, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return new EnrollmentDiscoveryInspection(status, IsReliable: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                NotSupportedException or ArgumentException or InvalidOperationException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new EnrollmentDiscoveryInspection(
                EnrollmentDiscoveryPathStatus.Inaccessible(kind == EnrollmentDiscoveryPathKind.Directory),
                IsReliable: false);
        }
    }

    private static bool TryNormalizeLocalPath(string? rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return false;
        }

        var value = rawPath.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            value = value[1..^1].Trim();
        }

        if (value.Length < 3 ||
            value.Length > MaximumPathLength ||
            value.Contains('"') ||
            value.Any(char.IsControl))
        {
            return false;
        }

        if (!char.IsAsciiLetter(value[0]) || value[1] != ':')
        {
            return false;
        }

        var separator = value[2];
        if (separator != '\\' && separator != '/')
        {
            return false;
        }

        var remainder = value[3..].Replace('/', '\\');
        var trimmed = remainder.TrimEnd('\\');
        if (trimmed.Length == 0)
        {
            normalized = $"{char.ToUpperInvariant(value[0])}:\\";
            return true;
        }

        var segments = trimmed.Split('\\');
        if (segments.Length > MaximumPathComponents)
        {
            return false;
        }

        foreach (var segment in segments)
        {
            if (!IsValidLocalSegment(segment))
            {
                return false;
            }
        }

        normalized = $"{char.ToUpperInvariant(value[0])}:\\{string.Join('\\', segments)}";
        return true;
    }

    private static bool IsValidLocalSegment(string segment)
    {
        if (segment.Length == 0 ||
            segment is "." or ".." ||
            segment.EndsWith(' ') ||
            segment.EndsWith('.'))
        {
            return false;
        }

        foreach (var character in segment)
        {
            if (character is ':' or '<' or '>' or '|' or '?' or '*' or '"' or '/' or '\\')
            {
                return false;
            }
        }

        return true;
    }

    private static string Combine(string directory, string name) =>
        directory.EndsWith('\\')
            ? $"{directory}{name}"
            : $"{directory}\\{name}";

    private static string NormalizeKey(string normalizedPath) =>
        normalizedPath.ToUpperInvariant();

    private readonly record struct EnrollmentDiscoveryInspection(
        EnrollmentDiscoveryPathStatus Status,
        bool IsReliable);
}
