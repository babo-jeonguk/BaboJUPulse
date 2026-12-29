namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// One receipt's allowlisted content after the enrollment-scoped identity comparison.
/// The raw email and conversation identifier do not leave this boundary.
/// </summary>
internal sealed record AntigravitySnapshotDraft(
    AntigravitySnapshotIdentityState IdentityState,
    string? IdentityMarker,
    string? ProducerMarker,
    string? CliVersion,
    string? PlanTier,
    IReadOnlyList<AntigravityWindowSnapshot> Windows)
{
    internal static AntigravitySnapshotDraft Create(
        Guid generation,
        Guid contextMarker,
        AntigravityCaptureMarker marker,
        AntigravityStatusLinePayload? payload)
    {
        ArgumentNullException.ThrowIfNull(marker);

        if (payload is null)
        {
            return new AntigravitySnapshotDraft(
                AntigravitySnapshotIdentityState.IdentityUnavailable,
                IdentityMarker: null,
                ProducerMarker: null,
                CliVersion: null,
                PlanTier: null,
                []);
        }

        var identityMarker = AntigravityIdentityMarker.Create(
            generation,
            contextMarker,
            marker.IdentitySalt,
            payload.Email);
        var identityState = AntigravityIdentityMarker.Matches(marker.IdentityMarker, identityMarker)
            ? AntigravitySnapshotIdentityState.Matched
            : AntigravitySnapshotIdentityState.Mismatch;
        var producerMarker = payload.ConversationId is { } conversationId
            ? AntigravityProducerMarker.Create(generation, contextMarker, conversationId)
            : null;
        var windows = new List<AntigravityWindowSnapshot>(payload.Buckets.Count);
        foreach (var bucket in payload.Buckets)
        {
            windows.Add(new AntigravityWindowSnapshot(
                bucket.Id,
                bucket.RemainingFraction,
                bucket.ResetsAt));
        }

        return new AntigravitySnapshotDraft(
            identityState,
            identityState == AntigravitySnapshotIdentityState.Matched ? identityMarker : null,
            producerMarker,
            payload.CliVersion,
            payload.PlanTier,
            windows);
    }
}
