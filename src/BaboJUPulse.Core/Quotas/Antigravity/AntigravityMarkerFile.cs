using System.IO;
using BaboJUPulse.Core.Quotas.PassiveCapture;

namespace BaboJUPulse.Core.Quotas.Antigravity;

internal sealed record AntigravityMarkerReadResult(
    AntigravityMarkerParseOutcome Outcome,
    AntigravityCaptureMarker? Marker);

/// <summary>
/// Owns marker reading, generation/context verification, and atomic marker creation. The
/// marker carries only opaque routing metadata and keyed comparison material.
/// </summary>
internal static class AntigravityMarkerFile
{
    internal static bool HasGenerationState(string rootDirectory)
    {
        try
        {
            return Directory.Exists(rootDirectory) &&
                Directory.EnumerateDirectories(rootDirectory)
                    .Any(path => Guid.TryParseExact(Path.GetFileName(path), "D", out _));
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    internal static AntigravityMarkerReadResult Read(PassiveCapturePaths paths)
    {
        var file = PassiveCaptureFileOperations.ReadBounded(paths.MarkerPath);
        if (file.Status == PassiveCaptureFileReadStatus.Missing)
        {
            return new AntigravityMarkerReadResult(AntigravityMarkerParseOutcome.Missing, null);
        }

        if (file.Status != PassiveCaptureFileReadStatus.Success)
        {
            return new AntigravityMarkerReadResult(AntigravityMarkerParseOutcome.Malformed, null);
        }

        var outcome = AntigravityCaptureMarkerSerializer.TryRead(file.Content, out var marker);
        return new AntigravityMarkerReadResult(outcome, marker);
    }

    internal static QuotaFailureKind? MapFailure(
        AntigravityMarkerReadResult markerRead,
        Guid generation,
        Guid contextMarker) =>
        markerRead.Outcome switch
        {
            AntigravityMarkerParseOutcome.Success when
                markerRead.Marker is { } marker &&
                marker.Generation == generation &&
                marker.ContextMarker == contextMarker => null,
            AntigravityMarkerParseOutcome.Success => QuotaFailureKind.AccountMismatch,
            AntigravityMarkerParseOutcome.Missing => QuotaFailureKind.NotAvailable,
            AntigravityMarkerParseOutcome.UnsupportedVersion => QuotaFailureKind.Unsupported,
            _ => QuotaFailureKind.Malformed,
        };

    internal static bool MatchesEnrollment(
        AntigravityCaptureMarker marker,
        Guid generation,
        Guid contextMarker,
        ReadOnlySpan<byte> identitySalt,
        string identityMarker) =>
        marker.Generation == generation &&
        marker.ContextMarker == contextMarker &&
        marker.IdentitySalt.AsSpan().SequenceEqual(identitySalt) &&
        AntigravityIdentityMarker.Matches(marker.IdentityMarker, identityMarker);

    internal static bool Write(
        PassiveCapturePaths paths,
        Guid generation,
        Guid contextMarker,
        ReadOnlySpan<byte> identitySalt,
        string identityMarker)
    {
        var marker = new AntigravityCaptureMarker(
            AntigravityCaptureMarkerSerializer.CurrentVersion,
            generation,
            contextMarker,
            identitySalt.ToArray(),
            identityMarker);
        return PassiveCaptureFileOperations.WriteAtomically(
            paths,
            paths.MarkerPath,
            stream => AntigravityCaptureMarkerSerializer.Write(stream, marker));
    }
}
