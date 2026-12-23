using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Reads the authoritative current state for one local Account. A true result with a
/// null state is a confirmed absence; false means the owner could not resolve the
/// account transiently and the caller must retry later rather than removing or replaying
/// an old payload.
/// </summary>
public delegate bool TryReadQuotaState(QuotaAccountId accountId, out QuotaAccountState? state);

/// <summary>
/// Applies authoritative current quota state to the display and retains ids that could
/// not be resolved until the next normal reconciliation tick. It caches no quota state.
/// </summary>
public sealed class QuotaDisplayDelivery
{
    private readonly TryReadQuotaState _tryRead;
    private readonly Action<QuotaAccountId, QuotaAccountState?, bool> _apply;
    private readonly object _gate = new();
    private readonly HashSet<QuotaAccountId> _deferred = [];
    private bool _stopped;

    public QuotaDisplayDelivery(
        TryReadQuotaState tryRead,
        Action<QuotaAccountId, QuotaAccountState?, bool> apply)
    {
        ArgumentNullException.ThrowIfNull(tryRead);
        ArgumentNullException.ThrowIfNull(apply);
        _tryRead = tryRead;
        _apply = apply;
    }

    public static TryReadQuotaState NotReady { get; } =
        static (QuotaAccountId _, out QuotaAccountState? state) =>
        {
            state = null;
            return false;
        };

    public IReadOnlyList<QuotaAccountId> DeferredAccountIds
    {
        get
        {
            lock (_gate)
            {
                return [.. _deferred];
            }
        }
    }

    public bool ApplyCurrent(QuotaAccountId accountId) => ApplyCurrent(accountId, out _);

    public bool ApplyCurrent(QuotaAccountId accountId, out QuotaAccountState? state)
    {
        state = null;
        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }
        }

        if (!_tryRead(accountId, out state))
        {
            lock (_gate)
            {
                if (!_stopped)
                {
                    _deferred.Add(accountId);
                }
            }

            return false;
        }

        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            _ = _deferred.Remove(accountId);
        }

        _apply(accountId, state, state?.IsEnabled == true);
        return true;
    }

    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _deferred.Clear();
        }
    }
}
