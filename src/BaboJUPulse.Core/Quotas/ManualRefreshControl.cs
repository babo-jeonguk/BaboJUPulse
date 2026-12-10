namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// The explicit manual acquisition boundary for one coordinator generation. It issues
/// one-time confirmation tokens, consumes them on the admission attempt, and reserves at
/// most one attempt. It never starts a read by itself; the coordinator loop owns execution.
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

    internal ManualRefreshControl(
        QuotaAccountId accountId,
        QuotaRefreshStateStore state,
        QuotaRefreshPolicy policy,
        TimeProvider timeProvider,
        Func<bool> isOutstandingRead,
        Func<bool> isAvailable,
        Action signalWake)
    {
        _accountId = accountId;
        _state = state;
        _policy = policy;
        _timeProvider = timeProvider;
        _isOutstandingRead = isOutstandingRead;
        _isAvailable = isAvailable;
        _signalWake = signalWake;
    }

    internal bool IsPending => _admission.IsPending;

    public QuotaManualRefreshConfirmation? Create()
    {
        if (!_isAvailable() ||
            _state.IsSuspended ||
            _state.IsRefreshInFlight ||
            _isOutstandingRead() ||
            _admission.IsPending ||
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
        if (!_isAvailable() || !_admission.TryConsume(confirmation))
        {
            return false;
        }

        if (_state.IsSuspended ||
            _state.IsRefreshInFlight ||
            _isOutstandingRead() ||
            _admission.IsPending ||
            !_state.CanManualRefresh(
                _timeProvider.GetUtcNow(),
                _policy.MinimumManualRefreshAge))
        {
            return false;
        }

        _admission.MarkPending();
        _signalWake();
        return true;
    }

    internal bool TryTakePending() => _admission.TryTakePending();
}
