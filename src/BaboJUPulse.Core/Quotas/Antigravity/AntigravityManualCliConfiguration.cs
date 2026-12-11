namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// The saved non-secret manual acquisition settings. A legacy passive record has no
/// acquisition-mode key and keeps its original capture settings. A manual record names
/// only the explicitly selected executable, its digest, and the supported release version
/// resolved from that digest when it was accepted; no credential, token, or raw provider
/// output is stored.
/// </summary>
public static class AntigravityManualCliConfiguration
{
    public const string AcquisitionModeKey = "acquisitionMode";
    public const string ManualMode = "manualCli";
    public const string ExecutablePathKey = "cliExecutablePath";
    public const string ExecutableSha256Key = "cliSha256";
    public const string ExecutableVersionKey = "cliVersion";
    public const string SupportedVersion = "1.5.27";

    /// <summary>
    /// The tested official Windows x64 1.5.27 <c>antigravity.exe</c> digest from the
    /// bounded release-asset verification. The gate additionally requires an AMD64 PE32+
    /// image, a trusted Google Authenticode signer, and an exact digest-to-release match,
    /// reducing trust in a single digest to an explicit pinned compatibility target.
    /// </summary>
    public const string OfficialExecutableSha256 =
        "d9ed57ca40f41b2df6b063c47691c0bad0957f95b1cd8c633be6e463e90f6cd4";

    public const int MaximumPathLength = 32767;

    private static readonly Dictionary<string, string> SupportedVersionsBySha256 =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [OfficialExecutableSha256] = SupportedVersion,
        };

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
            settings.TryGetValue(ExecutableVersionKey, out var releaseVersion) &&
            IsValidVersion(releaseVersion) &&
            Assign(digest, releaseVersion, out sha256, out version);
    }

    public static IReadOnlyDictionary<string, string> CreateSettings(
        AntigravityCliExecutableCheck check)
    {
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } path ||
            check.Sha256 is not { } sha256 ||
            check.ReleaseVersion is not { } version)
        {
            throw new ArgumentException("An accepted executable check is required.", nameof(check));
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AcquisitionModeKey] = ManualMode,
            [ExecutablePathKey] = path,
            [ExecutableSha256Key] = sha256,
            [ExecutableVersionKey] = version,
            // A supported older passive reader removes an Antigravity record only when
            // its legacy cleanup names a generation and context. These values are inert
            // downgrade-compatibility references: the manual source creates no directory,
            // marker, snapshot, helper target, or passive generation.
            [AntigravityProviderComposition.CaptureGenerationKey] = Guid.NewGuid().ToString("D"),
            [AntigravityProviderComposition.CaptureContextKey] = Guid.NewGuid().ToString("D"),
        };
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

    public static bool IsValidVersion(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= QuotaSource.MaximumVersionLength &&
        !value.Any(char.IsControl);

    /// <summary>
    /// Resolves a digest to the supported release version. Only the compiled-in official
    /// target mapping is authoritative; a caller cannot supply a version for an arbitrary
    /// digest.
    /// </summary>
    public static bool TryResolveSupportedVersion(string sha256, out string version)
    {
        version = string.Empty;
        if (!IsValidSha256(sha256) ||
            !SupportedVersionsBySha256.TryGetValue(sha256, out var resolved))
        {
            return false;
        }

        version = resolved;
        return true;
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

    private static bool Assign(
        string digest,
        string releaseVersion,
        out string sha256,
        out string version)
    {
        sha256 = digest;
        version = releaseVersion;
        return true;
    }
}
