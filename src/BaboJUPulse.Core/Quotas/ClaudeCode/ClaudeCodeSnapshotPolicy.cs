namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Local ordering and conflict policy for passive snapshots. Equal content preserves
/// the original value-content time, stale or equal-time conflicting writes are rejected,
/// and different content from concurrent sessions becomes explicitly conflicted.
/// </summary>
internal static class ClaudeCodeSnapshotPolicy
{
    private static readonly TimeSpan ConflictWindow = TimeSpan.FromSeconds(2);

    internal static ClaudeCodeCaptureSnapshot? CreateSnapshot(
        ClaudeCodeCaptureSnapshot? existing,
        Guid generation,
        Guid contextMarker,
        ClaudeCodeStatusLinePayload payload,
        DateTimeOffset now)
    {
        if (existing is null)
        {
            return new ClaudeCodeCaptureSnapshot(
                ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
                generation,
                contextMarker,
                payload.CliVersion,
                Sequence: 1,
                now,
                now,
                Conflict: false,
                MapWindow(payload.FiveHour),
                MapWindow(payload.SevenDay));
        }

        var candidate = new ClaudeCodeCaptureSnapshot(
            ClaudeCodeCaptureSnapshotSerializer.CurrentVersion,
            generation,
            contextMarker,
            payload.CliVersion,
            existing.Sequence + 1,
            now,
            now,
            Conflict: false,
            MapWindow(payload.FiveHour),
            MapWindow(payload.SevenDay));

        if (now < existing.LastReceivedAt)
        {
            return null;
        }

        if (existing.HasSameValueContent(candidate))
        {
            if (now == existing.LastReceivedAt && !existing.Conflict)
            {
                return existing;
            }

            return candidate with
            {
                ContentReceivedAt = existing.ContentReceivedAt,
                Conflict = false,
            };
        }

        if (now <= existing.LastReceivedAt)
        {
            return null;
        }

        return now - existing.LastReceivedAt < ConflictWindow
            ? candidate with
            {
                ContentReceivedAt = existing.ContentReceivedAt,
                Conflict = true,
            }
            : candidate;
    }

    private static ClaudeCodeWindowSnapshot? MapWindow(ClaudeCodeStatusLineWindow? window) =>
        window is null
            ? null
            : new ClaudeCodeWindowSnapshot(window.UsedPercentage, window.ResetsAtEpochSeconds);
}
