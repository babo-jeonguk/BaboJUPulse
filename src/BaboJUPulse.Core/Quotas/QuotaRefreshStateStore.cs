namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Holds one account's retained quota observation, failure, suspension, and next-due
/// state. It is the locality for freshness and backoff transitions; the coordinator
/// owns the loop and the state store owns the state rules.
/// </summary>
internal sealed class QuotaRefreshStateStore
{
    private readonly object _gate = new();
    private QuotaObservation? _observation;
    private QuotaReadFailure? _failure;
    private QuotaRefreshStatus _status = QuotaRefreshStatus.Waiting;
    private DateTimeOffset? _lastAttemptAt;
    private DateTimeOffset? _nextRefreshAt;
    private int _consecutiveTransientFailures;
    private bool _refreshInFlight;
    private bool _suspended;
    private QuotaRefreshStatus _statusBeforeRefresh;

    internal bool IsSuspended
    {
        get
        {
            lock (_gate)
            {
                return _suspended;
            }
        }
    }

    internal bool IsRefreshInFlight
    {
        get
        {
            lock (_gate)
            {
                return _refreshInFlight;
            }
        }
    }

    internal DateTimeOffset? NextRefreshAt
    {
        get
        {
            lock (_gate)
            {
                return _nextRefreshAt;
            }
        }
    }

    internal QuotaAccountState GetState(QuotaAccount account, DateTimeOffset now, TimeSpan staleAfter)
    {
        lock (_gate)
        {
            return CreateStateLocked(account, now, staleAfter);
        }
    }

    internal QuotaObservation? ReadRetainedObservation()
    {
        lock (_gate)
        {
            return _observation;
        }
    }

    internal void SetInitialStatus(QuotaRefreshStatus status)
    {
        lock (_gate)
        {
            if (_observation is null && _failure is null && !_refreshInFlight)
            {
                _status = status;
            }
        }
    }

    internal QuotaAccountState MarkRefreshing(QuotaAccount account, DateTimeOffset now, TimeSpan staleAfter)
    {
        lock (_gate)
        {
            _statusBeforeRefresh = _status;
            _refreshInFlight = true;
            _lastAttemptAt = now;
            _status = QuotaRefreshStatus.Refreshing;
            return CreateStateLocked(account, now, staleAfter);
        }
    }

    internal void MarkReadFinished()
    {
        lock (_gate)
        {
            _refreshInFlight = false;
            if (_status == QuotaRefreshStatus.Refreshing)
            {
                _status = _statusBeforeRefresh;
            }
        }
    }

    internal QuotaAccountState ApplySuccess(
        QuotaAccount account,
        QuotaObservation observation,
        DateTimeOffset now,
        QuotaRefreshPolicy policy,
        Func<double> jitterSample,
        TimeSpan staleAfter)
    {
        lock (_gate)
        {
            if (observation.Account.AccountId != account.AccountId ||
                observation.Account.ProviderId != account.ProviderId)
            {
                return ApplyFailure(
                    account,
                    new QuotaReadFailure(QuotaFailureKind.AccountMismatch),
                    now,
                    policy,
                    jitterSample,
                    staleAfter);
            }

            if (_observation is { } existing &&
                (observation.ObservedAt < existing.ObservedAt ||
                 (observation.ObservedAt == existing.ObservedAt &&
                  observation.AcquiredAt < existing.AcquiredAt)))
            {
                _refreshInFlight = false;
                _failure = null;
                _status = QuotaRefreshStatus.Ready;
                _consecutiveTransientFailures = 0;
                _suspended = false;
                _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                return CreateStateLocked(account, now, staleAfter);
            }

            _refreshInFlight = false;
            _observation = observation;
            _failure = null;
            _status = QuotaRefreshStatus.Ready;
            _consecutiveTransientFailures = 0;
            _suspended = false;
            _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
            return CreateStateLocked(account, now, staleAfter);
        }
    }

    internal QuotaAccountState ApplyFailure(
        QuotaAccount account,
        QuotaReadFailure failure,
        DateTimeOffset now,
        QuotaRefreshPolicy policy,
        Func<double> jitterSample,
        TimeSpan staleAfter)
    {
        lock (_gate)
        {
            _refreshInFlight = false;
            _failure = failure;
            _nextRefreshAt = null;
            switch (failure.Kind)
            {
                case QuotaFailureKind.AuthRequired:
                    _status = QuotaRefreshStatus.AuthRequired;
                    _suspended = true;
                    break;
                case QuotaFailureKind.PermissionDenied:
                    _status = QuotaRefreshStatus.PermissionDenied;
                    _suspended = true;
                    break;
                case QuotaFailureKind.Unsupported:
                case QuotaFailureKind.EnrollmentLimitReached:
                    _status = QuotaRefreshStatus.Unsupported;
                    _suspended = true;
                    break;
                case QuotaFailureKind.DuplicateContext:
                case QuotaFailureKind.ContextRequired:
                case QuotaFailureKind.ContextUnavailable:
                    _status = QuotaRefreshStatus.ContextUnavailable;
                    _suspended = true;
                    break;
                case QuotaFailureKind.AccountMismatch:
                    _status = QuotaRefreshStatus.AccountMismatch;
                    _suspended = true;
                    break;
                case QuotaFailureKind.BindingUnavailable:
                    _status = QuotaRefreshStatus.BindingUnavailable;
                    _suspended = true;
                    break;
                case QuotaFailureKind.Deferred:
                    _status = QuotaRefreshStatus.Deferred;
                    _suspended = true;
                    break;
                case QuotaFailureKind.NotAvailable:
                    _status = QuotaRefreshStatus.WaitingForData;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.IdentityUnavailable:
                    _status = QuotaRefreshStatus.IdentityUnavailable;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.Conflict:
                    _status = QuotaRefreshStatus.Conflict;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.Malformed:
                    _status = QuotaRefreshStatus.Malformed;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.NoSubscriptionQuota:
                    _status = QuotaRefreshStatus.NoSubscriptionQuota;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.ProviderError:
                    _status = QuotaRefreshStatus.ProviderError;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.PreflightRejected:
                    _status = QuotaRefreshStatus.PreflightRejected;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.ExecutableRejected:
                    _status = QuotaRefreshStatus.Unsupported;
                    _nextRefreshAt = now + policy.WithJitter(policy.Interval, jitterSample());
                    break;
                case QuotaFailureKind.Transient:
                default:
                    _status = QuotaRefreshStatus.TransientFailure;
                    _consecutiveTransientFailures++;
                    var backoff = policy.TransientDelay(_consecutiveTransientFailures, failure.RetryAfter);
                    _nextRefreshAt = now + (failure.RetryAfter is not null
                        ? backoff
                        : policy.WithJitter(backoff, jitterSample()));
                    break;
            }

            return CreateStateLocked(account, now, staleAfter);
        }
    }

    internal bool CanManualRefresh(DateTimeOffset now, TimeSpan minimumAge)
    {
        lock (_gate)
        {
            if (_suspended || IsUnderBackoffLocked(now))
            {
                return false;
            }

            var reference = _observation?.AcquiredAt ?? _lastAttemptAt;
            return reference is not { } last || now - last >= minimumAge;
        }
    }

    private bool IsUnderBackoffLocked(DateTimeOffset now) =>
        _failure is { Kind: QuotaFailureKind.Transient or QuotaFailureKind.Malformed } &&
        _nextRefreshAt is { } next &&
        now < next;

    private QuotaAccountState CreateStateLocked(QuotaAccount account, DateTimeOffset now, TimeSpan staleAfter)
    {
        var isStale = _observation is { } observation &&
            now - observation.ObservedAt >= staleAfter;
        var status = _status;
        if (_failure is null && isStale && _observation is not null && !_refreshInFlight)
        {
            status = QuotaRefreshStatus.Stale;
        }

        return new QuotaAccountState
        {
            Account = account,
            Observation = _observation,
            Failure = _failure,
            Status = status,
            LastAttemptAt = _lastAttemptAt,
            NextRefreshAt = _nextRefreshAt,
            IsSuspended = _suspended,
            IsStale = isStale,
        };
    }
}
