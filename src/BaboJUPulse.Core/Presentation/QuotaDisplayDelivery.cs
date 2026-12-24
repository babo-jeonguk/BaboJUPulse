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
/// Hands quota state to the account rows: the result of one row refresh, a drained batch of
/// changed accounts, and the periodic pass over the visible rows. It caches no quota state,
/// only the ids it could not resolve, which the next reconciliation retries. Its caller runs
/// every operation on the display thread and owns the scheduling.
/// </summary>
public sealed class QuotaDisplayDelivery
{
    private readonly TrayPopupViewModel _viewModel;
    private readonly TryReadQuotaState _tryRead;
    private readonly object _gate = new();
    private readonly HashSet<QuotaAccountId> _deferred = [];
    private bool _stopped;

    public QuotaDisplayDelivery(TrayPopupViewModel viewModel, TryReadQuotaState tryRead)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(tryRead);
        _viewModel = viewModel;
        _tryRead = tryRead;
    }

    public static TryReadQuotaState NotReady { get; } =
        static (QuotaAccountId _, out QuotaAccountState? state) =>
        {
            state = null;
            return false;
        };

    /// <summary>
    /// Shows the result of one refresh request on the row that was activated. Only an
    /// admitted explicit-manual request changes the row: its admission state when there is
    /// one, otherwise one current read. It leaves the pending reconciliation alone, and
    /// <see cref="StopReconciliation"/> does not reject a request that was already admitted.
    /// </summary>
    public void PresentRowRefresh(
        AccountListItemViewModel row,
        bool admitted,
        QuotaAccountState? explicitAdmission)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!admitted || !row.IsExplicitManual)
        {
            return;
        }

        if (explicitAdmission is not null)
        {
            _viewModel.UpdateQuota(row.AccountId, explicitAdmission, explicitAdmission.IsEnabled);
        }
        else if (_tryRead(row.AccountId, out var state))
        {
            _viewModel.UpdateQuota(row.AccountId, state, state?.IsEnabled == true);
        }
    }

    /// <summary>Applies the current state of each changed account, in the given order.</summary>
    public void ReconcileDirty(IReadOnlyList<QuotaAccountId> dirtyAccountIds)
    {
        ArgumentNullException.ThrowIfNull(dirtyAccountIds);
        foreach (var accountId in dirtyAccountIds)
        {
            _ = TryApplyCurrent(accountId, out _);
        }
    }

    /// <summary>
    /// Applies the current state of every row that is visible now, then of the unresolved
    /// accounts without a row. <paramref name="publishVisible"/> receives each state found
    /// for a visible row right after the row shows it.
    /// </summary>
    public void ReconcileVisible(Action<QuotaAccountId, QuotaAccountState>? publishVisible)
    {
        var visible = _viewModel.AccountList.Items.Select(item => item.AccountId).ToArray();
        var deferredOnly = DeferredExcept(visible);
        foreach (var accountId in visible)
        {
            if (TryApplyCurrent(accountId, out var state) && state is not null)
            {
                publishVisible?.Invoke(accountId, state);
            }
        }

        ReconcileDirty(deferredOnly);
    }

    /// <summary>Ends both reconciliations and drops the unresolved ids.</summary>
    public void StopReconciliation()
    {
        lock (_gate)
        {
            _stopped = true;
            _deferred.Clear();
        }
    }

    private QuotaAccountId[] DeferredExcept(QuotaAccountId[] visible)
    {
        lock (_gate)
        {
            return [.. _deferred.Except(visible)];
        }
    }

    private bool TryApplyCurrent(QuotaAccountId accountId, out QuotaAccountState? state)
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

        _viewModel.UpdateQuota(accountId, state, state?.IsEnabled == true);
        return true;
    }
}
