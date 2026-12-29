using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed record AntigravityExistingSnapshot(
    bool CanWrite,
    AntigravityCaptureSnapshot? Snapshot);

/// <summary>
/// Owns bounded snapshot reading and atomic publication. A missing or oversized old
/// snapshot can be replaced with a new valid receipt; an unreadable file cannot.
/// </summary>
internal static class AntigravitySnapshotFile
{
    internal static AntigravityExistingSnapshot ReadExisting(
        PassiveCapturePaths paths,
        Guid generation,
        Guid contextMarker)
    {
        var file = PassiveCaptureFileOperations.ReadBounded(paths.SnapshotPath);
        if (file.Status is PassiveCaptureFileReadStatus.Missing or PassiveCaptureFileReadStatus.TooLarge)
        {
            return new AntigravityExistingSnapshot(true, null);
        }

        if (file.Status != PassiveCaptureFileReadStatus.Success)
        {
            return new AntigravityExistingSnapshot(false, null);
        }

        var outcome = AntigravityCaptureSnapshotSerializer.TryRead(file.Content, out var snapshot);
        if (outcome is AntigravitySnapshotParseOutcome.UnsupportedVersion or
            AntigravitySnapshotParseOutcome.AmbiguousLegacy)
        {
            return new AntigravityExistingSnapshot(false, null);
        }

        if (outcome != AntigravitySnapshotParseOutcome.Success || snapshot is not { } value)
        {
            return new AntigravityExistingSnapshot(true, null);
        }

        return value.Generation == generation && value.ContextMarker == contextMarker
            ? new AntigravityExistingSnapshot(true, value)
            : new AntigravityExistingSnapshot(false, null);
    }

    internal static QuotaFailureKind? MapIdentity(
        AntigravityCaptureSnapshot snapshot,
        string expectedIdentityMarker) =>
        snapshot.IdentityState switch
        {
            AntigravitySnapshotIdentityState.Mismatch => QuotaFailureKind.AccountMismatch,
            AntigravitySnapshotIdentityState.IdentityUnavailable => QuotaFailureKind.IdentityUnavailable,
            AntigravitySnapshotIdentityState.Matched when
                snapshot.IdentityMarker is { } marker &&
                AntigravityIdentityMarker.Matches(expectedIdentityMarker, marker) => null,
            _ => QuotaFailureKind.AccountMismatch,
        };

    internal static bool Publish(
        PassiveCapturePaths paths,
        AntigravityCaptureSnapshot snapshot)
    {
        _ = PassiveCaptureFileOperations.CleanupTemporaryFiles(paths, ignoreFailures: true);
        return PassiveCaptureFileOperations.WriteAtomically(
            paths,
            paths.SnapshotPath,
            stream => AntigravityCaptureSnapshotSerializer.Write(stream, snapshot));
    }
}
