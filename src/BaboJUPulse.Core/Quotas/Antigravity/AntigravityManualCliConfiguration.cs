namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// The saved non-secret manual acquisition settings. A legacy passive record has no
/// acquisition-mode key and keeps its original capture settings. A manual record names
/// only the explicitly selected executable and the digest/version observed when it was
/// accepted; no credential, token, or raw provider output is stored.
/// </summary>
internal static class AntigravityManualCliConfiguration
{
    internal const string AcquisitionModeKey = "acquisitionMode";
    internal const string ManualMode = "manualCli";
    internal const string ExecutablePathKey = "cliExecutablePath";
    internal const string ExecutableSha256Key = "cliSha256";
    internal const string ExecutableVersionKey = "cliVersion";
    internal const string SupportedVersion = "1.5.27";
    internal const int MaximumPathLength = 32767;

    internal static bool IsManual(IReadOnlyDictionary<string, string> settings) =>
        settings.TryGetValue(AcquisitionModeKey, out var mode) &&
        string.Equals(mode, ManualMode, StringComparison.Ordinal);

    internal static bool TryReadManualEnrollmentSettings(
        IReadOnlyDictionary<string, string> settings,
        out string executablePath)
    {
        executablePath = string.Empty;
        return settings.Count == 2 &&
            IsManual(settings) &&
            TryReadPath(settings, out executablePath);
    }

    internal static bool TryReadManualSettings(
        IReadOnlyDictionary<string, string> settings,
        out string executablePath,
        out string sha256,
        out string version)
    {
        executablePath = string.Empty;
        sha256 = string.Empty;
        version = string.Empty;
        return IsManual(settings) &&
            TryReadPath(settings, out executablePath) &&
            settings.TryGetValue(ExecutableSha256Key, out var digest) &&
            IsValidSha256(digest) &&
            settings.TryGetValue(ExecutableVersionKey, out var fileVersion) &&
            IsValidVersion(fileVersion) &&
            Assign(digest, fileVersion, out sha256, out version);
    }

    internal static IReadOnlyDictionary<string, string> CreateSettings(
        AntigravityCliExecutableCheck check)
    {
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } path ||
            check.Sha256 is not { } sha256 ||
            check.FileVersion is not { } version)
        {
            throw new ArgumentException("An accepted executable check is required.", nameof(check));
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AcquisitionModeKey] = ManualMode,
            [ExecutablePathKey] = path,
            [ExecutableSha256Key] = sha256,
            [ExecutableVersionKey] = version,
        };
    }

    internal static bool IsRejectedExtension(string executablePath)
    {
        var extension = Path.GetExtension(executablePath);
        return string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".ps1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".vbs", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".js", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsValidSha256(string value) =>
        value.Length == 64 &&
        value.All(character =>
            (character >= '0' && character <= '9') ||
            (character >= 'a' && character <= 'f') ||
            (character >= 'A' && character <= 'F'));

    internal static bool IsValidVersion(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= QuotaSource.MaximumVersionLength &&
        !value.Any(char.IsControl);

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

    private static bool Assign(
        string digest,
        string version,
        out string sha256,
        out string fileVersion)
    {
        sha256 = digest;
        fileVersion = version;
        return true;
    }
}
