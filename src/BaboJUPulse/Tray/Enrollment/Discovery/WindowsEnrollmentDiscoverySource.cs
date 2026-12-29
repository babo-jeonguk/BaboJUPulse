using System.IO;
using BaboJUPulse.Core.Presentation.Enrollment.Discovery;

namespace BaboJUPulse.Tray.Enrollment.Discovery;

/// <summary>
/// Read-only Windows metadata source for enrollment path discovery. It reads environment
/// variables, file attributes, and directory-handle identity metadata on a bounded worker
/// task, rejects reparse points along every path component, reports network drives
/// explicitly, and never opens a candidate for data or reads credentials or configuration
/// contents.
/// </summary>
internal sealed class WindowsEnrollmentDiscoverySource : IEnrollmentDiscoverySource
{
    public string? GetEnvironmentVariable(string name) =>
        Environment.GetEnvironmentVariable(name);

    public string? GetCurrentDirectory()
    {
        try
        {
            return Environment.CurrentDirectory;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<EnrollmentDiscoveryPathStatus>(
            Task.Run(
                () => InspectCore(path, kind, cancellationToken),
                cancellationToken));
    }

    private static EnrollmentDiscoveryPathStatus InspectCore(
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrWhiteSpace(root) || root.Length < 3)
            {
                return EnrollmentDiscoveryPathStatus.Missing;
            }

            var drive = new DriveInfo(root);
            if (drive.DriveType is DriveType.Network or DriveType.NoRootDirectory)
            {
                return EnrollmentDiscoveryPathStatus.Excluded(
                    isDirectory: kind == EnrollmentDiscoveryPathKind.Directory,
                    isNetwork: true,
                    isReparsePoint: false);
            }

            var remainder = path[root.Length..];
            var segments = remainder.Split(
                ['\\', '/'],
                StringSplitOptions.RemoveEmptyEntries);
            if (path.Length > EnrollmentPathDiscovery.MaximumPathLength ||
                segments.Length > EnrollmentPathDiscovery.MaximumPathComponents)
            {
                return EnrollmentDiscoveryPathStatus.Missing;
            }

            var current = root.EndsWith('\\') ? root : root + '\\';
            var attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0 &&
                (attributes & FileAttributes.Directory) != 0)
            {
                return EnrollmentDiscoveryPathStatus.Excluded(
                    isDirectory: true,
                    isNetwork: false,
                    isReparsePoint: true);
            }

            foreach (var segment in segments)
            {
                cancellationToken.ThrowIfCancellationRequested();
                current = Path.Combine(current, segment);
                attributes = File.GetAttributes(current);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return EnrollmentDiscoveryPathStatus.Excluded(
                        isDirectory: (attributes & FileAttributes.Directory) != 0,
                        isNetwork: false,
                        isReparsePoint: true);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            var isDirectory = (attributes & FileAttributes.Directory) != 0;
            EnrollmentDiscoveryDirectoryIdentity? directoryIdentity = null;
            if (isDirectory)
            {
                if (WindowsDirectoryIdentity.TryGetDirectoryIdentity(path, out var identity))
                {
                    directoryIdentity = identity;
                }
            }

            return new EnrollmentDiscoveryPathStatus(
                Exists: true,
                IsDirectory: isDirectory,
                IsReparsePoint: false,
                IsNetwork: false,
                IsAccessible: true)
            {
                DirectoryIdentity = directoryIdentity,
            };
        }
        catch (Exception exception) when (
            exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return EnrollmentDiscoveryPathStatus.Missing;
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or IOException)
        {
            return EnrollmentDiscoveryPathStatus.Inaccessible(
                isDirectory: kind == EnrollmentDiscoveryPathKind.Directory);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException)
        {
            return EnrollmentDiscoveryPathStatus.Missing;
        }
    }
}
