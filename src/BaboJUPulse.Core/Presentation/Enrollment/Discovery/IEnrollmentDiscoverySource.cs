namespace BaboJUPulse.Core.Presentation.Enrollment.Discovery;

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
/// The physical identity of an existing local directory obtained from Windows directory
/// handle <c>FileIdInfo</c> metadata: the 64-bit volume serial number plus the full
/// 128-bit file ID represented as two 64-bit values. It is used only to compare
/// current-directory aliases and duplicate PATH locations, never to read directory
/// contents or establish subscription identity.
/// </summary>
public readonly record struct EnrollmentDiscoveryDirectoryIdentity(
    ulong VolumeSerialNumber,
    ulong FileIdLow,
    ulong FileIdHigh);

/// <summary>
/// One bounded metadata observation for a local path. A source must not follow an
/// untrusted reparse redirect to establish this result and must report a network target
/// or a reparse point explicitly so discovery excludes it. A usable directory carries its
/// physical directory identity when the source can obtain it reliably; absence means
/// discovery cannot safely compare aliases or duplicates.
/// </summary>
public readonly record struct EnrollmentDiscoveryPathStatus(
    bool Exists,
    bool IsDirectory,
    bool IsReparsePoint,
    bool IsNetwork,
    bool IsAccessible)
{
    public EnrollmentDiscoveryDirectoryIdentity? DirectoryIdentity { get; init; }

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
/// implementation reads only environment variables, file attributes, and directory-handle
/// identity metadata without reading contents; synthetic tests supply controlled paths,
/// statuses, identities, and cancellation behavior.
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
