namespace BaboJUPulse.Core.Presentation.Enrollment.Discovery;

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
/// The volume serial number and the 128-bit file ID of <c>FileIdInfo</c>. It compares directories only
/// and proves nothing about a subscription.
/// </summary>
public readonly record struct EnrollmentDiscoveryDirectoryIdentity(
    ulong VolumeSerialNumber,
    ulong FileIdLow,
    ulong FileIdHigh);

/// <summary>
/// A source must report a network target or a reparse point, and must not follow it. Without an
/// identity, discovery cannot compare aliases or duplicates.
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

/// <summary>An implementation must not read file or directory contents.</summary>
public interface IEnrollmentDiscoverySource
{
    string? GetEnvironmentVariable(string name);

    string? GetCurrentDirectory();

    ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken);
}
