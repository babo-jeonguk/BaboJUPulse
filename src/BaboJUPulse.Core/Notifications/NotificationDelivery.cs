using BaboJUPulse.Core.Metrics;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Notifications;

/// <summary>
/// Owns local alert delivery from publication to the synchronous sink call. Publications,
/// committed preferences, evaluation, and stop share one gate, so nothing can change
/// between the evaluation of a candidate and its admission to the sink.
///
/// Alerts start with <see cref="NotificationPreferences.Default"/>, which is off, until
/// preferences are applied. The host calls <see cref="Evaluate"/> on the thread that owns
/// the sink; the other operations may come from any thread. The sink runs under the gate
/// and must not wait for another thread that needs this module.
///
/// One evaluation submits at most one notification, one global interval separates
/// attempts, and simultaneous candidates take deterministic turns. There is no queue: a
/// candidate that is not selected is re-evaluated from current state later. An attempt is
/// counted whether the sink reports delivery, suppression, or failure, so a failing sink
/// cannot create a retry storm.
/// </summary>
public sealed class NotificationDelivery
{
    private readonly INotificationSink _sink;
    private readonly TimeProvider _timeProvider;
    private readonly long _monotonicOrigin;
    private readonly NotificationPublications _publications = new(NotificationPreferences.Default);
    private readonly NotificationPolicy _policy = new(NotificationPreferences.Default);
    private readonly object _gate = new();
    private long? _lastAttemptTicks;
    private int _rotation;
    private bool _stopped;

    public NotificationDelivery(INotificationSink sink, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _sink = sink;
        _timeProvider = timeProvider;
        _monotonicOrigin = timeProvider.GetTimestamp();
    }

    public void PublishCpu(CpuUtilizationReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishCpu(reading);
            }
        }
    }

    public void PublishRam(RamUsageReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishRam(reading);
            }
        }
    }

    public void PublishGpu(GpuMetricsReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishGpu(reading);
            }
        }
    }

    /// <param name="state">The Account's current state, or null when the Account was removed.</param>
    public void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.PublishQuota(accountId, state, isEnabled);
            }
        }
    }

    /// <summary>
    /// Applies committed preferences. Every condition starts from a new baseline, so a new
    /// threshold or a newly enabled category does not replay history. The latest
    /// publications and the global attempt interval are kept.
    /// </summary>
    public void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        lock (_gate)
        {
            if (!_stopped)
            {
                _publications.ApplyPreferences(preferences);
                _policy.ApplyPreferences(preferences);
            }
        }
    }

    /// <summary>
    /// Evaluates the latest publications and submits at most one notification.
    /// </summary>
    public void Evaluate()
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            var snapshot = _publications.CreateEvaluationSnapshot(
                _timeProvider.GetUtcNow(),
                CurrentMonotonicTicks());
            var allowSubmission = IsGlobalIntervalElapsed(snapshot.MonotonicTicks);
            var candidates = _policy.Evaluate(snapshot, allowSubmission);
            if (_stopped || !allowSubmission || candidates.Count == 0)
            {
                return;
            }

            if (SelectAdmissible(candidates) is { } candidate)
            {
                Submit(candidate);
            }
        }
    }

    /// <summary>
    /// Ends delivery and clears the publications. After a call from another thread returns,
    /// no sink call is running and none will start. A call from inside the sink returns at
    /// once and only prevents further submissions.
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _publications.Clear();
        }
    }

    /// <summary>
    /// Takes the next candidate in turn that is still valid now and counts the attempt. The
    /// current publications are read again for each candidate because reading the clock can
    /// let the same thread publish, apply preferences, or stop.
    /// </summary>
    private NotificationCandidate? SelectAdmissible(IReadOnlyList<NotificationCandidate> candidates)
    {
        var ordered = candidates
            .OrderBy(candidate => candidate.Key.SortKey, StringComparer.Ordinal)
            .ToArray();
        var start = _rotation % ordered.Length;
        _rotation = _rotation == int.MaxValue ? 0 : _rotation + 1;

        for (var offset = 0; offset < ordered.Length; offset++)
        {
            var candidate = ordered[(start + offset) % ordered.Length];
            var current = _publications.CreateCurrentSnapshot(
                _timeProvider.GetUtcNow(),
                CurrentMonotonicTicks());
            if (_stopped)
            {
                return null;
            }

            if (_policy.Validate(candidate, current))
            {
                _lastAttemptTicks = current.MonotonicTicks;
                _policy.Accept(candidate, current.Now, current.MonotonicTicks);
                return candidate;
            }
        }

        return null;
    }

    private void Submit(NotificationCandidate candidate)
    {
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
    }

    private static bool IsExpectedSinkFailure(Exception exception) =>
        exception is System.Runtime.InteropServices.ExternalException or
            DllNotFoundException or
            EntryPointNotFoundException or
            InvalidOperationException or
            ObjectDisposedException or
            System.Security.SecurityException;

    private bool IsGlobalIntervalElapsed(long monotonicTicks)
    {
        if (_lastAttemptTicks is not { } last)
        {
            return true;
        }

        var elapsed = monotonicTicks - last;
        return elapsed >= 0 && elapsed >= NotificationPolicyOptions.Default.GlobalMinimumInterval.Ticks;
    }

    private long CurrentMonotonicTicks() =>
        _timeProvider.GetElapsedTime(_monotonicOrigin).Ticks;
}
