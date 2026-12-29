using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed record AntigravityCaptureReadResult(
    AntigravityCaptureSnapshot? Snapshot,
    QuotaFailureKind? Failure)
{
    internal static AntigravityCaptureReadResult Available(AntigravityCaptureSnapshot snapshot) =>
        new(snapshot, null);

    internal static AntigravityCaptureReadResult Failed(QuotaFailureKind kind) =>
        new(null, kind);
}

internal sealed class AntigravityCaptureStore
{
    private static readonly TimeSpan CoordinationTimeout = TimeSpan.FromSeconds(2);

    private readonly string _rootDirectory;
    private readonly TimeProvider _timeProvider;

    internal AntigravityCaptureStore(string rootDirectory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _rootDirectory = Path.GetFullPath(rootDirectory);
        _timeProvider = timeProvider;
    }

    internal static AntigravityCaptureStore CreateDefault(TimeProvider timeProvider) =>
        new(PassiveCapturePaths.CreateDefaultRoot(PassiveCaptureLayout.Antigravity), timeProvider);

    internal DateTimeOffset GetUtcNow() => _timeProvider.GetUtcNow();

    internal bool CreateEnrollment(
        Guid generation,
        Guid contextMarker,
        ReadOnlySpan<byte> identitySalt,
        string identityMarker,
        CancellationToken cancellationToken = default)
    {
        if (identitySalt.Length != AntigravityIdentityMarker.SaltBytes ||
            !AntigravityIdentityMarker.IsValidMarker(identityMarker))
        {
            return false;
        }

        var paths = CreatePaths(generation);
        try
        {
            Directory.CreateDirectory(paths.GenerationDirectory);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var coordination = PassiveCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return false;
        }

        var existing = AntigravityMarkerFile.Read(paths);
        if (existing.Outcome is AntigravityMarkerParseOutcome.UnsupportedVersion ||
            (existing.Outcome is AntigravityMarkerParseOutcome.Success &&
             existing.Marker is { } marker &&
             !AntigravityMarkerFile.MatchesEnrollment(
                 marker,
                 generation,
                 contextMarker,
                 identitySalt,
                 identityMarker)))
        {
            return false;
        }

        return AntigravityMarkerFile.Write(
            paths,
            generation,
            contextMarker,
            identitySalt,
            identityMarker);
    }

    internal AntigravityCaptureReadResult Read(
        Guid generation,
        Guid contextMarker,
        string expectedIdentityMarker)
    {
        var paths = CreatePaths(generation);
        using var coordination = PassiveCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return AntigravityCaptureReadResult.Failed(QuotaFailureKind.NotAvailable);
        }

        var markerRead = AntigravityMarkerFile.Read(paths);
        if (AntigravityMarkerFile.MapFailure(markerRead, generation, contextMarker) is { } markerFailure)
        {
            return AntigravityCaptureReadResult.Failed(markerFailure);
        }

        var file = PassiveCaptureFileOperations.ReadBounded(paths.SnapshotPath);
        if (file.Status == PassiveCaptureFileReadStatus.Missing)
        {
            return AntigravityCaptureReadResult.Failed(QuotaFailureKind.NotAvailable);
        }

        if (file.Status != PassiveCaptureFileReadStatus.Success)
        {
            return AntigravityCaptureReadResult.Failed(QuotaFailureKind.Malformed);
        }

        var parse = AntigravityCaptureSnapshotSerializer.TryRead(file.Content, out var snapshot);
        if (parse is AntigravitySnapshotParseOutcome.UnsupportedVersion or
            AntigravitySnapshotParseOutcome.AmbiguousLegacy)
        {
            return AntigravityCaptureReadResult.Failed(QuotaFailureKind.Unsupported);
        }

        if (parse != AntigravitySnapshotParseOutcome.Success || snapshot is not { } value)
        {
            return AntigravityCaptureReadResult.Failed(QuotaFailureKind.Malformed);
        }

        if (value.Generation != generation || value.ContextMarker != contextMarker)
        {
            return AntigravityCaptureReadResult.Failed(QuotaFailureKind.AccountMismatch);
        }

        if (AntigravitySnapshotFile.MapIdentity(value, expectedIdentityMarker) is { } identityFailure)
        {
            return AntigravityCaptureReadResult.Failed(identityFailure);
        }

        return value.Conflict
            ? AntigravityCaptureReadResult.Failed(QuotaFailureKind.Conflict)
            : AntigravityCaptureReadResult.Available(value);
    }

    internal bool Write(
        Guid generation,
        Guid contextMarker,
        AntigravityParseResult parseResult,
        DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(parseResult);
        return parseResult.Outcome != AntigravityParseOutcome.Malformed &&
            WriteUnderCoordination(
                CreatePaths(generation),
                generation,
                contextMarker,
                parseResult.Payload,
                receivedAt);
    }

    private static bool WriteUnderCoordination(
        PassiveCapturePaths paths,
        Guid generation,
        Guid contextMarker,
        AntigravityStatusLinePayload? payload,
        DateTimeOffset receivedAt)
    {
        using var coordination = PassiveCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return false;
        }

        var markerRead = AntigravityMarkerFile.Read(paths);
        if (AntigravityMarkerFile.MapFailure(markerRead, generation, contextMarker) is not null ||
            markerRead.Marker is not { } marker)
        {
            return false;
        }

        var draft = AntigravitySnapshotDraft.Create(
            generation,
            contextMarker,
            marker,
            payload);
        var existing = AntigravitySnapshotFile.ReadExisting(paths, generation, contextMarker);
        if (!existing.CanWrite)
        {
            return false;
        }

        var snapshot = AntigravitySnapshotPolicy.CreateSnapshot(
            existing.Snapshot,
            generation,
            contextMarker,
            draft.IdentityState,
            draft.IdentityMarker,
            draft.ProducerMarker,
            draft.CliVersion,
            draft.PlanTier,
            draft.Windows,
            receivedAt);
        return snapshot is not null && AntigravitySnapshotFile.Publish(paths, snapshot);
    }

    internal bool Write(
        Guid generation,
        Guid contextMarker,
        AntigravityParseResult parseResult) =>
        Write(generation, contextMarker, parseResult, _timeProvider.GetUtcNow());

    internal bool Remove(Guid generation, CancellationToken cancellationToken) =>
        Remove(generation, contextMarker: null, cancellationToken);

    /// <summary>
    /// An absent directory counts as removed. A missing marker means a partial creation; an unreadable
    /// or foreign one keeps the files so that removal can be retried.
    /// </summary>
    internal bool Remove(
        Guid generation,
        Guid? contextMarker,
        CancellationToken cancellationToken)
    {
        var paths = CreatePaths(generation);
        if (!Directory.Exists(paths.GenerationDirectory))
        {
            return true;
        }

        using var coordination = PassiveCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return false;
        }

        if (!MarkerBelongsToNamedTarget(paths, generation, contextMarker))
        {
            return false;
        }

        var success = PassiveCaptureFileOperations.TryDelete(paths.MarkerPath);
        success &= PassiveCaptureFileOperations.TryDelete(paths.SnapshotPath);
        success &= PassiveCaptureFileOperations.CleanupTemporaryFiles(paths, ignoreFailures: false);
        if (success)
        {
            PassiveCaptureFileOperations.TryDeleteEmptyDirectory(paths.GenerationDirectory);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return success;
    }

    private static bool MarkerBelongsToNamedTarget(
        PassiveCapturePaths paths,
        Guid generation,
        Guid? contextMarker)
    {
        var markerRead = AntigravityMarkerFile.Read(paths);
        return markerRead.Outcome switch
        {
            AntigravityMarkerParseOutcome.Missing => true,
            AntigravityMarkerParseOutcome.Success when markerRead.Marker is { } marker =>
                marker.Generation == generation &&
                (contextMarker is not { } expected || marker.ContextMarker == expected),
            _ => false,
        };
    }

    private PassiveCapturePaths CreatePaths(Guid generation) =>
        PassiveCapturePaths.Create(_rootDirectory, generation, PassiveCaptureLayout.Antigravity);
}
