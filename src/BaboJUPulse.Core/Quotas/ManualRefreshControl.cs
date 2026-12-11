namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// The explicit manual acquisition boundary for one coordinator generation. It issues
/// one-time confirmation tokens, consumes them on the admission attempt, and reserves at
/// most one attempt. The reservation is atomic across the pending-to-active hand-off, so
/// two simultaneous callers cannot both be admitted. It never starts a read by itself;
/// the coordinator loop owns execution.
/// </summary>
public sealed class ManualRefreshControl
{
    private readonly ManualRefreshAdmission _admission = new();
    private readonly QuotaAccountId _accountId;
    private readonly QuotaRefreshStateStore _state;
    private readonly QuotaRefreshPolicy _policy;
    private readonly TimeProvider _timeProvider;
    private readonly Func<bool> _isOutstandingRead;
    private readonly Func<bool> _isAvailable;
    private readonly Action _signalWake;
    private readonly bool _isExplicitManual;
    private readonly object _reservationGate = new();
    private bool _attemptPending;
    private bool _attemptActive;

    internal ManualRefreshControl(
        QuotaAccountId accountId,
        QuotaRefreshStateStore state,
        QuotaRefreshPolicy policy,
        TimeProvider timeProvider,
        Func<bool> isOutstandingRead,
        Func<bool> isAvailable,
        Action signalWake,
        bool isExplicitManual)
    {
        _accountId = accountId;
        _state = state;
        _policy = policy;
        _timeProvider = timeProvider;
        _isOutstandingRead = isOutstandingRead;
        _isAvailable = isAvailable;
        _signalWake = signalWake;
        _isExplicitManual = isExplicitManual;
    }

    internal bool IsPending
    {
        get
        {
            lock (_reservationGate)
            {
                return _attemptPending || _attemptActive;
            }
        }
    }

    public QuotaManualRefreshConfirmation? Create()
    {
        if (!_isExplicitManual ||
            !_isAvailable() ||
            _state.IsSuspended ||
            _state.IsRefreshInFlight ||
            _isOutstandingRead() ||
            IsPending ||
            !_state.CanManualRefresh(
                _timeProvider.GetUtcNow(),
                _policy.MinimumManualRefreshAge))
        {
            return null;
        }

        return _admission.Create(_accountId);
    }

    public bool TryRequest(QuotaManualRefreshConfirmation confirmation)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (!_isExplicitManual ||
            !_isAvailable() ||
            !_admission.TryConsume(confirmation))
        {
            return false;
        }

        lock (_reservationGate)
        {
            if (_attemptPending ||
                _attemptActive ||
                _state.IsSuspended ||
                _state.IsRefreshInFlight ||
                _isOutstandingRead() ||
                !_state.CanManualRefresh(
                    _timeProvider.GetUtcNow(),
                    _policy.MinimumManualRefreshAge))
            {
                return false;
            }

            _attemptPending = true;
        }

        _signalWake();
        return true;
    }

    internal bool TryTakePending()
    {
        lock (_reservationGate)
        {
            if (!_attemptPending)
            {
                return false;
            }

            _attemptPending = false;
            _attemptActive = true;
            return true;
        }
    }

    internal void CompleteAttempt()
    {
        lock (_reservationGate)
        {
            _attemptActive = false;
        }
    }
}
