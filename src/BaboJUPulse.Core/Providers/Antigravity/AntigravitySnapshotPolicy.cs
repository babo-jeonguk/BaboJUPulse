namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// Conservative local ordering for Antigravity passive snapshots. The account-scoped
/// identity comparison marker gates every matched receipt. A receipt timestamp is
/// captured before coordination, so a delayed writer cannot appear newer than a receipt
/// that was already published. Identical allowlisted content preserves the original
/// value-content time. Changed content advances that time only from the currently
/// selected conversation producer. A different producer with different content is an
/// explicit ambiguity; matching retained content clears it and may hand off producer
/// selection. An accepted empty value is content, not a never-adopted placeholder, so a
/// later nonempty value from a different or unknown producer is ambiguous. Normal
/// conversation rollover therefore does not require re-enrollment.
/// </summary>
internal static class AntigravitySnapshotPolicy
{
    internal static AntigravityCaptureSnapshot? CreateSnapshot(
        AntigravityCaptureSnapshot? existing,
        Guid generation,
        Guid contextMarker,
        AntigravitySnapshotIdentityState identityState,
        string? identityMarker,
        string? producerMarker,
        string? cliVersion,
        string? planTier,
        IReadOnlyList<AntigravityWindowSnapshot> windows,
        DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(windows);

        if (identityState != AntigravitySnapshotIdentityState.Matched)
        {
            return CreateIdentityFailure(
                existing,
                generation,
                contextMarker,
                identityState,
                receivedAt);
        }

        ArgumentException.ThrowIfNullOrEmpty(identityMarker);

        if (existing is null)
        {
            return new AntigravityCaptureSnapshot(
                AntigravityCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                AntigravitySnapshotIdentityState.Matched,
                identityMarker,
                producerMarker,
                cliVersion,
                planTier,
                HasAcceptedContent: true,
                Sequence: 1,
                receivedAt,
                receivedAt,
                Conflict: false,
                windows);
        }

        if (receivedAt < existing.LastReceivedAt)
        {
            return null;
        }

        if (existing.HasSameValueContent(windows))
        {
            if (existing.HasAcceptedContent &&
                existing.IdentityState == AntigravitySnapshotIdentityState.Matched &&
                string.Equals(existing.IdentityMarker, identityMarker, StringComparison.Ordinal) &&
                string.Equals(existing.ProducerMarker, producerMarker ?? existing.ProducerMarker, StringComparison.Ordinal) &&
                string.Equals(existing.CliVersion, cliVersion, StringComparison.Ordinal) &&
                string.Equals(existing.PlanTier, planTier, StringComparison.Ordinal) &&
                existing.LastReceivedAt == receivedAt &&
                !existing.Conflict)
            {
                return existing;
            }

            return existing with
            {
                Version = AntigravityCaptureSnapshotSerializer.CurrentVersion,
                IdentityState = AntigravitySnapshotIdentityState.Matched,
                IdentityMarker = identityMarker,
                ProducerMarker = producerMarker ?? existing.ProducerMarker,
                CliVersion = cliVersion,
                PlanTier = planTier,
                HasAcceptedContent = true,
                Sequence = existing.Sequence + 1,
                ContentReceivedAt = existing.HasAcceptedContent
                    ? existing.ContentReceivedAt
                    : receivedAt,
                LastReceivedAt = receivedAt,
                Conflict = false,
            };
        }

        if (receivedAt <= existing.LastReceivedAt)
        {
            return null;
        }

        if (existing.Conflict)
        {
            return existing with
            {
                Version = AntigravityCaptureSnapshotSerializer.CurrentVersion,
                IdentityState = AntigravitySnapshotIdentityState.Matched,
                IdentityMarker = identityMarker,
                Sequence = existing.Sequence + 1,
                LastReceivedAt = receivedAt,
            };
        }

        if (!existing.HasAcceptedContent)
        {
            return new AntigravityCaptureSnapshot(
                AntigravityCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                AntigravitySnapshotIdentityState.Matched,
                identityMarker,
                producerMarker,
                cliVersion,
                planTier,
                HasAcceptedContent: true,
                existing.Sequence + 1,
                receivedAt,
                receivedAt,
                Conflict: false,
                windows);
        }

        if (existing.ProducerMarker is null ||
            producerMarker is null ||
            !string.Equals(producerMarker, existing.ProducerMarker, StringComparison.Ordinal))
        {
            return existing with
            {
                Version = AntigravityCaptureSnapshotSerializer.CurrentVersion,
                IdentityState = AntigravitySnapshotIdentityState.Matched,
                IdentityMarker = identityMarker,
                HasAcceptedContent = true,
                Sequence = existing.Sequence + 1,
                LastReceivedAt = receivedAt,
                Conflict = true,
            };
        }

        return new AntigravityCaptureSnapshot(
            AntigravityCaptureSnapshotSerializer.CurrentVersion,
            generation,
            contextMarker,
            AntigravitySnapshotIdentityState.Matched,
            identityMarker,
            producerMarker,
            cliVersion,
            planTier,
            HasAcceptedContent: true,
            existing.Sequence + 1,
            receivedAt,
            receivedAt,
            Conflict: false,
            windows);
    }

    private static AntigravityCaptureSnapshot? CreateIdentityFailure(
        AntigravityCaptureSnapshot? existing,
        Guid generation,
        Guid contextMarker,
        AntigravitySnapshotIdentityState identityState,
        DateTimeOffset receivedAt)
    {
        if (existing is null)
        {
            return new AntigravityCaptureSnapshot(
                AntigravityCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                identityState,
                IdentityMarker: null,
                ProducerMarker: null,
                CliVersion: null,
                PlanTier: null,
                HasAcceptedContent: false,
                Sequence: 1,
                receivedAt,
                receivedAt,
                Conflict: false,
                []);
        }

        if (receivedAt < existing.LastReceivedAt)
        {
            return null;
        }

        if (existing.IdentityState == identityState &&
            existing.LastReceivedAt == receivedAt)
        {
            return existing;
        }

        return existing with
        {
            Version = AntigravityCaptureSnapshotSerializer.CurrentVersion,
            IdentityState = identityState,
            IdentityMarker = null,
            Sequence = existing.Sequence + 1,
            LastReceivedAt = receivedAt,
        };
    }
}
