namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// The saved non-secret manual acquisition settings. A legacy passive record has no
/// acquisition-mode key and keeps its original capture settings. A manual record names
/// only the explicitly selected executable and the exact SHA-256 approved for that
/// selection; the digest is retained only to detect a changed binary, not as a release
/// catalog or subscription identity. No credential, token, or raw provider output is
/// stored. Older manual records may also carry an informational version setting, which
/// is ignored for eligibility and preserved without migration.
/// </summary>
public static class AntigravityManualCliConfiguration
{
    public const string AcquisitionModeKey = "acquisitionMode";
    public const string ManualMode = "manualCli";
    public const string ExecutablePathKey = "cliExecutablePath";
    public const string ExecutableSha256Key = "cliSha256";

    /// <summary>
    /// Legacy records written by the first manual slice carried a release-version
    /// setting. It is ignored now and is not written for new approvals.
    /// </summary>
    public const string ExecutableVersionKey = "cliVersion";

    public const int MaximumPathLength = 32767;

    public static bool IsManual(IReadOnlyDictionary<string, string> settings) =>
        settings.TryGetValue(AcquisitionModeKey, out var mode) &&
        string.Equals(mode, ManualMode, StringComparison.Ordinal);

    public static bool TryReadManualEnrollmentSettings(
        IReadOnlyDictionary<string, string> settings,
        out string executablePath)
    {
        executablePath = string.Empty;
        return settings.Count == 2 &&
            IsManual(settings) &&
            TryReadPath(settings, out executablePath);
    }

    public static bool TryReadManualSettings(
        IReadOnlyDictionary<string, string> settings,
        out string executablePath,
        out string sha256)
    {
        executablePath = string.Empty;
        sha256 = string.Empty;
        if (!IsManual(settings) ||
            !TryReadPath(settings, out executablePath) ||
            !settings.TryGetValue(ExecutableSha256Key, out var digest) ||
            !IsValidSha256(digest))
        {
            return false;
        }

        sha256 = digest;
        return true;
    }

    public static IReadOnlyDictionary<string, string> CreateSettings(
        AntigravityCliExecutableCheck check)
    {
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } path ||
            check.Sha256 is not { } sha256)
        {
            throw new ArgumentException("An accepted executable check is required.", nameof(check));
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AcquisitionModeKey] = ManualMode,
            [ExecutablePathKey] = path,
            [ExecutableSha256Key] = sha256,
            // A supported older passive reader removes an Antigravity record only when
            // its legacy cleanup names a generation and context. These values are inert
            // downgrade-compatibility references: the manual source creates no directory,
            // marker, snapshot, helper target, or passive generation.
            [AntigravityProviderComposition.CaptureGenerationKey] = Guid.NewGuid().ToString("D"),
            [AntigravityProviderComposition.CaptureContextKey] = Guid.NewGuid().ToString("D"),
        };
    }

    public static bool IsExpectedExecutableName(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        var name = FileName(executablePath);
        return string.Equals(name, "antigravity.exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "agy.exe", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsRejectedExtension(string executablePath)
    {
        var extension = Path.GetExtension(executablePath);
        return string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".ps1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".vbs", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".js", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidSha256(string value) =>
        value.Length == 64 &&
        value.All(character =>
            (character >= '0' && character <= '9') ||
            (character >= 'a' && character <= 'f') ||
            (character >= 'A' && character <= 'F'));

    private static string FileName(string path)
    {
        var separator = path.LastIndexOfAny(['\\', '/']);
        return separator < 0 ? path : path[(separator + 1)..];
    }

    private static bool TryReadPath(
        IReadOnlyDictionary<string, string> settings,
        out string executablePath)
    {
        executablePath = string.Empty;
        if (!settings.TryGetValue(ExecutablePathKey, out var path) ||
            string.IsNullOrWhiteSpace(path) ||
            path.Length > MaximumPathLength ||
            path.Any(char.IsControl))
        {
            return false;
        }

        executablePath = path;
        return true;
    }
}
