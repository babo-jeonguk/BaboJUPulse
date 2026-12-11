namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Owns the one-time confirmation tokens and the single reserved manual attempt for one
/// coordinator generation. It admits no request on its own; the coordinator combines this
/// state with enablement, suspension, minimum age, and in-flight checks.
/// </summary>
internal sealed class ManualRefreshAdmission
{
    private readonly object _scope = new();
    private readonly HashSet<QuotaManualRefreshConfirmation> _issued =
        new(ReferenceEqualityComparer.Instance);
    private bool _pending;

    internal bool IsPending
    {
        get
        {
            lock (_scope)
            {
                return _pending;
            }
        }
    }

    internal QuotaManualRefreshConfirmation Create(QuotaAccountId accountId)
    {
        lock (_scope)
        {
            var confirmation = new QuotaManualRefreshConfirmation(_scope, accountId);
            _issued.Add(confirmation);
            return confirmation;
        }
    }

    internal bool TryConsume(QuotaManualRefreshConfirmation? confirmation)
    {
        if (confirmation is null)
        {
            return false;
        }

        lock (_scope)
        {
            return ReferenceEquals(confirmation.CoordinatorScope, _scope) &&
                _issued.Remove(confirmation);
        }
    }

    internal void MarkPending()
    {
        lock (_scope)
        {
            _pending = true;
        }
    }

    internal bool TryTakePending()
    {
        lock (_scope)
        {
            if (!_pending)
            {
                return false;
            }

            _pending = false;
            return true;
        }
    }
}
