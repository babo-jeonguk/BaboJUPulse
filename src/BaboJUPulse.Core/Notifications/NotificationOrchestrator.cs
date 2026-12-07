namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Coordinates one global submission interval and a deterministic fair selection among
/// simultaneous candidates. It owns no queue: a candidate that is not selected is
/// re-evaluated from current state on the next snapshot. An attempt is counted whether the
/// sink reports delivery, suppression, or failure, so a failing sink cannot create a retry
/// storm. A wall-clock change can only delay, not fabricate, a notification.
/// </summary>
public sealed class NotificationOrchestrator
{
    private readonly NotificationPolicy _policy;
    private readonly INotificationSink _sink;
    private readonly TimeSpan _minimumGlobalInterval;
    private readonly Func<NotificationSnapshot>? _currentSnapshotProvider;
    private long? _lastSubmissionTimestamp;
    private int _rotation;
    private volatile bool _stopped;

    /// <param name="currentSnapshotProvider">
    /// An optional narrow publication fence. When supplied, the orchestrator revalidates
    /// each selected candidate against the current bounded publications immediately before
    /// admission to the sink, rather than against the detached evaluation snapshot alone.
    /// The provider must not perform provider, storage, or UI work.
    /// </param>
    public NotificationOrchestrator(
        NotificationPolicy policy,
        INotificationSink sink,
        NotificationPolicyOptions? options = null,
        Func<NotificationSnapshot>? currentSnapshotProvider = null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(sink);

        _policy = policy;
        _sink = sink;
        _minimumGlobalInterval = (options ?? NotificationPolicyOptions.Default).GlobalMinimumInterval;
        _currentSnapshotProvider = currentSnapshotProvider;
    }

    /// <summary>
    /// Evaluates a snapshot and submits at most one notification. Returns the candidate
    /// whose submission attempt was made, or an empty list when nothing was eligible.
    /// </summary>
    public IReadOnlyList<NotificationCandidate> Evaluate(NotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (_stopped)
        {
            return [];
        }

        var allowSubmission = IsGlobalIntervalElapsed(snapshot.MonotonicTicks);
        var candidates = _policy.Evaluate(snapshot, allowSubmission);
        if (!allowSubmission || candidates.Count == 0)
        {
            return [];
        }

        var ordered = candidates
            .OrderBy(candidate => candidate.Key.SortKey, StringComparer.Ordinal)
            .ToArray();
        var start = _rotation % ordered.Length;
        _rotation = _rotation == int.MaxValue ? 0 : _rotation + 1;

        for (var offset = 0; offset < ordered.Length; offset++)
        {
            var candidate = ordered[(start + offset) % ordered.Length];

            // Re-read the narrow publication state immediately before admission. A
            // disablement, removal, newer observation, or continuity break that became
            // known after the evaluation snapshot rejects the candidate instead of
            // displaying stale values. This does not claim atomicity with the OS after a
            // submission is admitted.
            if (_stopped)
            {
                return [];
            }

            var admissionSnapshot = _currentSnapshotProvider?.Invoke() ?? snapshot;
            if (_stopped)
            {
                return [];
            }

            if (!_policy.Validate(candidate, admissionSnapshot))
            {
                continue;
            }

            _lastSubmissionTimestamp = admissionSnapshot.MonotonicTicks;
            _policy.Accept(candidate, admissionSnapshot.Now, admissionSnapshot.MonotonicTicks);
            if (_stopped)
            {
                return [];
            }

            try
            {
                _ = _sink.Publish(new NotificationMessage(
                    candidate.Title,
                    candidate.Body,
                    candidate.Severity));
            }
            catch (Exception exception) when (IsExpectedSinkFailure(exception))
            {
                // A delivery failure is an attempt, not a monitoring or provider failure.
            }

            return [candidate];
        }

        return [];
    }

    public void Stop() => _stopped = true;

    private static bool IsExpectedSinkFailure(Exception exception) =>
        exception is System.Runtime.InteropServices.ExternalException or
            DllNotFoundException or
            EntryPointNotFoundException or
            InvalidOperationException or
            ObjectDisposedException or
            System.Security.SecurityException;

    private bool IsGlobalIntervalElapsed(long monotonicTicks)
    {
        if (_lastSubmissionTimestamp is not { } last)
        {
            return true;
        }

        var elapsed = monotonicTicks - last;
        return elapsed >= 0 && elapsed >= _minimumGlobalInterval.Ticks;
    }
}
