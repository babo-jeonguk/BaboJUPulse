using System.IO;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

internal sealed record ClaudeCodeCaptureReadResult(
    ClaudeCodeCaptureSnapshot? Snapshot,
    QuotaFailureKind? Failure)
{
    internal static ClaudeCodeCaptureReadResult Available(ClaudeCodeCaptureSnapshot snapshot) =>
        new(snapshot, null);

    internal static ClaudeCodeCaptureReadResult Failed(QuotaFailureKind kind) =>
        new(null, kind);
}

/// <summary>
/// Owns the fixed local capture directory, marker, snapshot, and coordination boundary.
/// The helper writes only through this type; the adapter reads only through this type;
/// removal deletes only app-owned targets under the same lock.
/// </summary>
internal sealed class ClaudeCodeCaptureStore
{
    private static readonly TimeSpan CoordinationTimeout = TimeSpan.FromSeconds(2);

    private readonly string _rootDirectory;
    private readonly TimeProvider _timeProvider;

    internal ClaudeCodeCaptureStore(string rootDirectory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _rootDirectory = Path.GetFullPath(rootDirectory);
        _timeProvider = timeProvider;
    }

    internal static ClaudeCodeCaptureStore CreateDefault(TimeProvider timeProvider) =>
        new(ClaudeCodeCapturePaths.CreateDefaultRoot(), timeProvider);

    internal DateTimeOffset GetUtcNow() => _timeProvider.GetUtcNow();

    internal bool CreateEnrollment(
        Guid generation,
        Guid contextMarker,
        CancellationToken cancellationToken = default)
    {
        var paths = ClaudeCodeCapturePaths.Create(_rootDirectory, generation);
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
        using var coordination = ClaudeCodeCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return false;
        }

        var existing = ReadMarker(paths);
        if (existing.Outcome is ClaudeCodeMarkerParseOutcome.UnsupportedVersion ||
            (existing.Outcome is ClaudeCodeMarkerParseOutcome.Success &&
             existing.Marker is { } marker &&
             (marker.Generation != generation || marker.ContextMarker != contextMarker)))
        {
            return false;
        }

        return WriteMarker(paths, generation, contextMarker);
    }

    internal ClaudeCodeCaptureReadResult Read(Guid generation, Guid contextMarker)
    {
        var paths = ClaudeCodeCapturePaths.Create(_rootDirectory, generation);
        using var coordination = ClaudeCodeCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.NotAvailable);
        }

        var markerRead = ReadMarker(paths);
        if (MapMarkerFailure(markerRead, generation, contextMarker) is { } markerFailure)
        {
            return ClaudeCodeCaptureReadResult.Failed(markerFailure);
        }

        var file = PassiveCaptureFileOperations.ReadBounded(paths.SnapshotPath);
        if (file.Status == PassiveCaptureFileReadStatus.Missing)
        {
            return ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.NotAvailable);
        }

        if (file.Status != PassiveCaptureFileReadStatus.Success)
        {
            return ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.Malformed);
        }

        var parse = ClaudeCodeCaptureSnapshotSerializer.TryRead(file.Content, out var snapshot);
        if (parse == ClaudeCodeSnapshotParseOutcome.UnsupportedVersion)
        {
            return ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.Unsupported);
        }

        if (parse != ClaudeCodeSnapshotParseOutcome.Success || snapshot is not { } value)
        {
            return ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.Malformed);
        }

        if (value.Generation != generation || value.ContextMarker != contextMarker)
        {
            return ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.AccountMismatch);
        }

        return value.Conflict
            ? ClaudeCodeCaptureReadResult.Failed(QuotaFailureKind.Conflict)
            : ClaudeCodeCaptureReadResult.Available(value);
    }

    internal bool Write(
        Guid generation,
        Guid contextMarker,
        ClaudeCodeStatusLinePayload payload) =>
        Write(generation, contextMarker, payload, _timeProvider.GetUtcNow());

    internal bool Write(
        Guid generation,
        Guid contextMarker,
        ClaudeCodeStatusLinePayload payload,
        DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var paths = ClaudeCodeCapturePaths.Create(_rootDirectory, generation);
        using var coordination = ClaudeCodeCaptureLock.TryAcquire(paths, CoordinationTimeout);
        if (coordination is null)
        {
            return false;
        }

        var markerRead = ReadMarker(paths);
        if (MapMarkerFailure(markerRead, generation, contextMarker) is not null)
        {
            return false;
        }

        return WriteSnapshotCore(paths, generation, contextMarker, payload, receivedAt);
    }

    internal bool Remove(Guid generation, CancellationToken cancellationToken) =>
        Remove(generation, contextMarker: null, cancellationToken);

    /// <summary>
    /// Deletes only the named generation directory. An absent named target is an
    /// idempotent success. A present directory is deleted only when its marker is missing
    /// (a partial creation) or belongs to the named generation and context. An unreadable
    /// or mismatched marker fails closed so the recoverable record and its references are
    /// retained for retry.
    /// </summary>
    internal bool Remove(
        Guid generation,
        Guid? contextMarker,
        CancellationToken cancellationToken)
    {
        var paths = ClaudeCodeCapturePaths.Create(_rootDirectory, generation);
        if (!Directory.Exists(paths.GenerationDirectory))
        {
            return true;
        }

        using var coordination = ClaudeCodeCaptureLock.TryAcquire(paths, CoordinationTimeout);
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
        var markerRead = ReadMarker(paths);
        return markerRead.Outcome switch
        {
            ClaudeCodeMarkerParseOutcome.Missing => true,
            ClaudeCodeMarkerParseOutcome.Success when markerRead.Marker is { } marker =>
                marker.Generation == generation &&
                (contextMarker is not { } expected || marker.ContextMarker == expected),
            _ => false,
        };
    }

    private static bool WriteSnapshotCore(
        PassiveCapturePaths paths,
        Guid generation,
        Guid contextMarker,
        ClaudeCodeStatusLinePayload payload,
        DateTimeOffset receivedAt)
    {
        var existing = ReadExistingSnapshot(paths, generation, contextMarker);
        if (!existing.CanWrite)
        {
            return false;
        }

        var snapshot = ClaudeCodeSnapshotPolicy.CreateSnapshot(
            existing.Snapshot,
            generation,
            contextMarker,
            payload,
            receivedAt);
        if (snapshot is null)
        {
            return false;
        }

        _ = PassiveCaptureFileOperations.CleanupTemporaryFiles(paths, ignoreFailures: true);
        return PassiveCaptureFileOperations.WriteAtomically(
            paths,
            paths.SnapshotPath,
            stream => ClaudeCodeCaptureSnapshotSerializer.Write(stream, snapshot));
    }

    private static QuotaFailureKind? MapMarkerFailure(
        MarkerReadResult markerRead,
        Guid generation,
        Guid contextMarker) =>
        markerRead.Outcome switch
        {
            ClaudeCodeMarkerParseOutcome.Success when
                markerRead.Marker is { } marker &&
                marker.Generation == generation &&
                marker.ContextMarker == contextMarker => null,
            ClaudeCodeMarkerParseOutcome.Success => QuotaFailureKind.AccountMismatch,
            ClaudeCodeMarkerParseOutcome.Missing => QuotaFailureKind.NotAvailable,
            ClaudeCodeMarkerParseOutcome.UnsupportedVersion => QuotaFailureKind.Unsupported,
            _ => QuotaFailureKind.Malformed,
        };

    private static MarkerReadResult ReadMarker(PassiveCapturePaths paths)
    {
        var file = PassiveCaptureFileOperations.ReadBounded(paths.MarkerPath);
        if (file.Status == PassiveCaptureFileReadStatus.Missing)
        {
            return new MarkerReadResult(ClaudeCodeMarkerParseOutcome.Missing, null);
        }

        if (file.Status != PassiveCaptureFileReadStatus.Success)
        {
            return new MarkerReadResult(ClaudeCodeMarkerParseOutcome.Malformed, null);
        }

        var outcome = ClaudeCodeCaptureMarkerSerializer.TryRead(file.Content, out var marker);
        return new MarkerReadResult(outcome, marker);
    }

    private static ExistingSnapshot ReadExistingSnapshot(
        PassiveCapturePaths paths,
        Guid generation,
        Guid contextMarker)
    {
        var file = PassiveCaptureFileOperations.ReadBounded(paths.SnapshotPath);
        if (file.Status is PassiveCaptureFileReadStatus.Missing or PassiveCaptureFileReadStatus.TooLarge)
        {
            return new ExistingSnapshot(true, null);
        }

        if (file.Status != PassiveCaptureFileReadStatus.Success)
        {
            return new ExistingSnapshot(false, null);
        }

        var outcome = ClaudeCodeCaptureSnapshotSerializer.TryRead(file.Content, out var snapshot);
        if (outcome == ClaudeCodeSnapshotParseOutcome.UnsupportedVersion)
        {
            return new ExistingSnapshot(false, null);
        }

        if (outcome != ClaudeCodeSnapshotParseOutcome.Success || snapshot is not { } value)
        {
            return new ExistingSnapshot(true, null);
        }

        return value.Generation == generation && value.ContextMarker == contextMarker
            ? new ExistingSnapshot(true, value)
            : new ExistingSnapshot(false, null);
    }

    private static bool WriteMarker(
        PassiveCapturePaths paths,
        Guid generation,
        Guid contextMarker)
    {
        var marker = new ClaudeCodeCaptureMarker(
            ClaudeCodeCaptureMarkerSerializer.CurrentVersion,
            generation,
            contextMarker);
        return PassiveCaptureFileOperations.WriteAtomically(
            paths,
            paths.MarkerPath,
            stream => ClaudeCodeCaptureMarkerSerializer.Write(stream, marker));
    }

    private sealed record ExistingSnapshot(bool CanWrite, ClaudeCodeCaptureSnapshot? Snapshot);

    private sealed record MarkerReadResult(ClaudeCodeMarkerParseOutcome Outcome, ClaudeCodeCaptureMarker? Marker);
}
