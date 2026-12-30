namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>A record of the earlier passive source has no acquisition-mode key.</summary>
public static class AntigravityManualCliConfiguration
{
    public const string AcquisitionModeKey = "acquisitionMode";
    public const string ManualMode = "manualCli";
    public const string ExecutablePathKey = "cliExecutablePath";

    /// <summary>Earlier records keep this value. It is ignored, and new records omit it.</summary>
    public const string ExecutableSha256Key = "cliSha256";

    /// <summary>Earlier records keep this value. It is ignored, and new records omit it.</summary>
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
        out string executablePath)
    {
        executablePath = string.Empty;
        return IsManual(settings) && TryReadPath(settings, out executablePath);
    }

    public static IReadOnlyDictionary<string, string> CreateSettings(
        AntigravityCliExecutableCheck check)
    {
        if (!check.IsAccepted ||
            check.CanonicalPath is not { } path)
        {
            throw new ArgumentException("An accepted executable check is required.", nameof(check));
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AcquisitionModeKey] = ManualMode,
            [ExecutablePathKey] = path,
            // An older version removes an Antigravity record only when it names a generation and
            // context. These values exist only for that; nothing is stored under them.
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
