namespace BaboJUPulse.Core.Quotas.Discovery;

/// <summary>
/// The provider enrollment surface that may offer one or more local path candidates.
/// Discovery is read-only metadata inspection only; it never launches a candidate or
/// reads credentials, configuration contents, or transcripts.
/// </summary>
public enum EnrollmentDiscoveryTarget
{
    CodexExecutable,
    ClaudeCodeConfigDirectory,
    AntigravityExecutable,
}

public enum EnrollmentDiscoveryPathKind
{
    File,
    Directory,
}

/// <summary>
/// One bounded metadata observation for a local path. A source must not follow an
/// untrusted reparse redirect to establish this result and must report a network target
/// or a reparse point explicitly so discovery excludes it.
/// </summary>
public readonly record struct EnrollmentDiscoveryPathStatus(
    bool Exists,
    bool IsDirectory,
    bool IsReparsePoint,
    bool IsNetwork,
    bool IsAccessible)
{
    public bool IsUsable(EnrollmentDiscoveryPathKind kind) =>
        Exists &&
        IsAccessible &&
        !IsReparsePoint &&
        !IsNetwork &&
        (kind == EnrollmentDiscoveryPathKind.Directory ? IsDirectory : !IsDirectory);

    public static EnrollmentDiscoveryPathStatus Missing =>
        new(Exists: false, IsDirectory: false, IsReparsePoint: false, IsNetwork: false, IsAccessible: true);

    public static EnrollmentDiscoveryPathStatus Inaccessible(bool isDirectory) =>
        new(Exists: false, IsDirectory: isDirectory, IsReparsePoint: false, IsNetwork: false, IsAccessible: false);

    public static EnrollmentDiscoveryPathStatus Excluded(bool isDirectory, bool isNetwork, bool isReparsePoint) =>
        new(Exists: true, isDirectory, isReparsePoint, isNetwork, IsAccessible: true);
}

/// <summary>
/// Read-only environment and metadata seam for enrollment path discovery. The Windows
/// implementation reads only environment variables and file attributes; synthetic tests
/// supply controlled paths, statuses, and cancellation behavior.
/// </summary>
public interface IEnrollmentDiscoverySource
{
    string? GetEnvironmentVariable(string name);

    string? GetCurrentDirectory();

    ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken);
}
