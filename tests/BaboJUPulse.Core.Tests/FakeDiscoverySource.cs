using BaboJUPulse.Core.Presentation.Enrollment.Discovery;

namespace BaboJUPulse.Core.Tests;

internal sealed class FakeDiscoverySource : IEnrollmentDiscoverySource
{
    private readonly Dictionary<string, string> _environment =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EnrollmentDiscoveryPathStatus> _paths;
    private readonly Dictionary<string, EnrollmentDiscoveryDirectoryIdentity> _identities;
    private readonly Dictionary<string, Exception> _exceptions;
    private readonly bool _caseSensitive;
    private readonly StringComparison _pathComparison;
    private ulong _nextFileId = 100;

    internal FakeDiscoverySource(bool caseSensitivePaths = false)
    {
        _caseSensitive = caseSensitivePaths;
        _pathComparison = caseSensitivePaths
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        var comparer = caseSensitivePaths
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;
        _paths = new Dictionary<string, EnrollmentDiscoveryPathStatus>(comparer);
        _identities = new Dictionary<string, EnrollmentDiscoveryDirectoryIdentity>(comparer);
        _exceptions = new Dictionary<string, Exception>(comparer);
    }

    internal string? CurrentDirectory { get; set; }

    /// <summary>Every inspection waits for this task before it answers.</summary>
    internal Task InspectionsHeldBy { get; set; } = Task.CompletedTask;

    internal List<(string Path, EnrollmentDiscoveryPathKind Kind)> Inspections { get; } = [];

    public string? GetEnvironmentVariable(string name) =>
        _environment.TryGetValue(name, out var value) ? value : null;

    public string? GetCurrentDirectory() => CurrentDirectory;

    internal void SetEnvironment(string name, string value) => _environment[name] = value;

    internal EnrollmentDiscoveryDirectoryIdentity IdentityFor(string path)
    {
        var key = Key(path);
        if (_identities.TryGetValue(key, out var identity))
        {
            return identity;
        }

        identity = new EnrollmentDiscoveryDirectoryIdentity(1, ++_nextFileId, 0);
        _identities[key] = identity;
        return identity;
    }

    internal void AddDirectory(
        string path,
        bool reparse = false,
        bool network = false,
        bool inaccessible = false,
        EnrollmentDiscoveryDirectoryIdentity? identity = null,
        bool identityUnavailable = false)
    {
        var directoryIdentity = identity ?? (identityUnavailable ? null : IdentityFor(path));
        if (directoryIdentity is { } explicitIdentity)
        {
            _identities[Key(path)] = explicitIdentity;
        }

        _paths[Key(path)] = inaccessible
            ? EnrollmentDiscoveryPathStatus.Inaccessible(isDirectory: true)
            : new EnrollmentDiscoveryPathStatus(
                Exists: true,
                IsDirectory: true,
                IsReparsePoint: reparse,
                IsNetwork: network,
                IsAccessible: true)
            {
                DirectoryIdentity = reparse || network || identityUnavailable ? null : directoryIdentity,
            };
    }

    internal void AddFile(string path, bool reparse = false, bool network = false)
    {
        _paths[Key(path)] = new EnrollmentDiscoveryPathStatus(
            Exists: true,
            IsDirectory: false,
            IsReparsePoint: reparse,
            IsNetwork: network,
            IsAccessible: true);
    }

    internal void ThrowOn(string path, Exception exception) => _exceptions[Key(path)] = exception;

    internal int InspectCount(string path) =>
        Inspections.Count(inspection =>
            string.Equals(Normalize(inspection.Path), Normalize(path), _pathComparison));

    public async ValueTask<EnrollmentDiscoveryPathStatus> InspectAsync(
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken)
    {
        await InspectionsHeldBy.ConfigureAwait(false);
        return Inspect(path, kind, cancellationToken);
    }

    private EnrollmentDiscoveryPathStatus Inspect(
        string path,
        EnrollmentDiscoveryPathKind kind,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = Key(path);
        Inspections.Add((path, kind));
        if (_exceptions.TryGetValue(key, out var exception))
        {
            throw exception;
        }

        if (_paths.TryGetValue(key, out var status))
        {
            return status;
        }

        if (kind == EnrollmentDiscoveryPathKind.Directory &&
            CurrentDirectory is not null &&
            string.Equals(
                Normalize(path),
                Normalize(CurrentDirectory),
                _pathComparison))
        {
            return new EnrollmentDiscoveryPathStatus(
                Exists: true,
                IsDirectory: true,
                IsReparsePoint: false,
                IsNetwork: false,
                IsAccessible: true)
            {
                DirectoryIdentity = IdentityFor(path),
            };
        }

        return EnrollmentDiscoveryPathStatus.Missing;
    }

    private string Key(string path) =>
        _caseSensitive ? Normalize(path) : Normalize(path).ToUpperInvariant();

    private static string Normalize(string path) =>
        path.Replace('/', '\\').TrimEnd('\\');
}
