namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// The state of one refresh attempt: whether a read may start, the reservation and take of
/// a manual attempt, and how a finished read changes the retained observation, failure,
/// suspension, and next due time. Everything here is read and written under the
/// coordinator's gate, except the retained observation, which can also be read without it.
/// </summary>
public sealed partial class QuotaRefreshCoordinator
{
    private enum ManualPhase
    {
        Idle,
        Reserved,
        Executing,
    }

    private ManualPhase _manualPhase;
    private volatile QuotaObservation? _observation;
    private QuotaReadFailure? _failure;
    private QuotaRefreshStatus _status = QuotaRefreshStatus.Waiting;
    private QuotaRefreshStatus _statusBeforeRefresh;
    private DateTimeOffset? _lastAttemptAt;
    private DateTimeOffset? _nextRefreshAt;
    private int _consecutiveTransientFailures;
    private bool _refreshInFlight;
    private bool _suspended;

    /// <summary>
    /// Whether a new read may start at all. A timed-out provider read still blocks it,
    /// because the attempt can end before the read does.
    /// </summary>
    private bool CanStartReadLocked() =>
        _started &&
        !_stopRequested &&
        !_suspended &&
        !_refreshInFlight &&
        _manualPhase == ManualPhase.Idle &&
        !_reader.IsOutstandingReadActive;

    /// <summary>
    /// Whether the minimum age and the backoff allow a read the user asked for. A
    /// scheduled read does not ask.
    /// </summary>
    private bool IsManualWindowOpenLocked(DateTimeOffset now)
    {
        var isUnderBackoff =
            _failure is { Kind: QuotaFailureKind.Transient or QuotaFailureKind.Malformed } &&
            _nextRefreshAt is { } next &&
            now < next;
        var reference = _observation?.AcquiredAt ?? _lastAttemptAt;
        return !isUnderBackoff &&
            (reference is not { } last || now - last >= _policy.MinimumManualRefreshAge);
    }

    private void BeginReadLocked(DateTimeOffset now)
    {
        _statusBeforeRefresh = _status;
        _refreshInFlight = true;
        _lastAttemptAt = now;
        _status = QuotaRefreshStatus.Refreshing;
        PublishCurrentLocked(now);
    }

    /// <summary>
    /// Settles the attempt. The caller publishes last, because the publisher can ask for
    /// the next attempt.
    /// </summary>
    private void CompleteReadLocked(QuotaReadResult result, DateTimeOffset now)
    {
        var outcome = QuotaReadOutcome.Of(result, _account);
        _refreshInFlight = false;
        if (outcome.Observation is { } observation)
        {
            RetainUnlessOlderLocked(observation);
            _consecutiveTransientFailures = 0;
        }
        else
        {
            _nextRefreshAt = null;
        }

        _failure = outcome.Failure;
        _status = outcome.Status;
        _suspended = outcome.Suspends;
        _nextRefreshAt = outcome switch
        {
            { Suspends: true } => null,
            { BacksOff: true } => NextBackoffAtLocked(outcome.Failure?.RetryAfter, now),
            _ => now + _policy.WithJitter(_policy.Interval, _jitterSample()),
        };
        ReleaseExecutingAttemptLocked();
    }

    private void AbandonReadLocked()
    {
        _refreshInFlight = false;
        if (_status == QuotaRefreshStatus.Refreshing)
        {
            _status = _statusBeforeRefresh;
        }

        ReleaseExecutingAttemptLocked();
    }

    private void ReleaseExecutingAttemptLocked()
    {
        if (_manualPhase == ManualPhase.Executing)
        {
            _manualPhase = ManualPhase.Idle;
        }
    }

    private void RetainUnlessOlderLocked(QuotaObservation observation)
    {
        if (_observation is { } existing &&
            (observation.ObservedAt < existing.ObservedAt ||
             (observation.ObservedAt == existing.ObservedAt &&
              observation.AcquiredAt < existing.AcquiredAt)))
        {
            return;
        }

        _observation = observation;
    }

    private DateTimeOffset NextBackoffAtLocked(TimeSpan? retryAfter, DateTimeOffset now)
    {
        _consecutiveTransientFailures++;
        var backoff = _policy.TransientDelay(_consecutiveTransientFailures, retryAfter);
        return now + (retryAfter is not null ? backoff : _policy.WithJitter(backoff, _jitterSample()));
    }

    private QuotaAccountState SnapshotLocked(DateTimeOffset now)
    {
        var isStale = _observation is { } observation &&
            now - observation.ObservedAt >= _policy.StaleAfter;
        var status = _status;
        if (_manualPhase != ManualPhase.Idle)
        {
            status = QuotaRefreshStatus.Refreshing;
        }
        else if (_failure is null && isStale && !_refreshInFlight)
        {
            status = QuotaRefreshStatus.Stale;
        }

        return new QuotaAccountState
        {
            Account = _account,
            Observation = _observation,
            Failure = _failure,
            Status = status,
            LastAttemptAt = _lastAttemptAt,
            NextRefreshAt = _nextRefreshAt,
            IsSuspended = _suspended,
            IsStale = isStale,
            CanRequestManualRefresh = CanStartReadLocked() && IsManualWindowOpenLocked(now),
            IsNotificationEligible = _allowsNotifications,
            IsExplicitManual = _isExplicitManual,
        };
    }
}
