namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Conservative local ordering for passive snapshots. A receipt timestamp is captured
/// before coordination, so a delayed writer cannot appear newer than a receipt that was
/// already published. Changed content advances the value-content time only for the one
/// selected local producer; a different producer becomes explicitly ambiguous and cannot
/// advance or clear the selected value. Once ambiguous, only a receipt that matches the
/// retained value content clears the conflict; every other receipt is recorded without
/// changing the value or its content time. Equal content preserves the original
/// value-content time.
/// </summary>
internal static class ClaudeCodeSnapshotPolicy
{
    internal static ClaudeCodeCaptureSnapshot? CreateSnapshot(
        ClaudeCodeCaptureSnapshot? existing,
        Guid generation,
        Guid contextMarker,
        ClaudeCodeStatusLinePayload payload,
        DateTimeOffset receivedAt)
    {
        var producerMarker = ClaudeCodeProducerMarker.Create(
            generation,
            contextMarker,
            payload.SessionId);
        if (existing is null)
        {
            return new ClaudeCodeCaptureSnapshot(
                ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                producerMarker,
                payload.CliVersion,
                Sequence: 1,
                receivedAt,
                receivedAt,
                Conflict: false,
                MapWindow(payload.FiveHour),
                MapWindow(payload.SevenDay));
        }

        if (receivedAt < existing.LastReceivedAt)
        {
            return null;
        }

        var fiveHour = MapWindow(payload.FiveHour);
        var sevenDay = MapWindow(payload.SevenDay);
        if (existing.HasSameValueContent(fiveHour, sevenDay))
        {
            if (existing.ProducerMarker is not null &&
                receivedAt == existing.LastReceivedAt &&
                !existing.Conflict)
            {
                return existing;
            }

            return existing with
            {
                Version = ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
                ProducerMarker = existing.ProducerMarker ?? producerMarker,
                CliVersion = payload.CliVersion,
                Sequence = existing.Sequence + 1,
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
                Version = ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
                ProducerMarker = existing.ProducerMarker ?? producerMarker,
                Sequence = existing.Sequence + 1,
                LastReceivedAt = receivedAt,
            };
        }

        if (existing.ProducerMarker is null)
        {
            return new ClaudeCodeCaptureSnapshot(
                ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                producerMarker,
                payload.CliVersion,
                existing.Sequence + 1,
                receivedAt,
                existing.ContentReceivedAt,
                Conflict: false,
                fiveHour,
                sevenDay);
        }

        if (string.Equals(producerMarker, existing.ProducerMarker, StringComparison.Ordinal))
        {
            return new ClaudeCodeCaptureSnapshot(
                ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                producerMarker,
                payload.CliVersion,
                existing.Sequence + 1,
                receivedAt,
                receivedAt,
                Conflict: false,
                fiveHour,
                sevenDay);
        }

        return existing with
        {
            Sequence = existing.Sequence + 1,
            LastReceivedAt = receivedAt,
            Conflict = true,
        };
    }

    private static ClaudeCodeWindowSnapshot? MapWindow(ClaudeCodeStatusLineWindow? window) =>
        window is null
            ? null
            : new ClaudeCodeWindowSnapshot(window.UsedPercentage, window.ResetsAtEpochSeconds);
}
