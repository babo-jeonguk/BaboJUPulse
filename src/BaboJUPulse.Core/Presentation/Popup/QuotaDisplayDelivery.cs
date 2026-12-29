using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Popup;

/// <summary>
/// Keeps no quota state, only the ids that it could not resolve. The caller runs every operation on the
/// display thread.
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

    public void ReconcileDirty(IReadOnlyList<QuotaAccountId> dirtyAccountIds)
    {
        ArgumentNullException.ThrowIfNull(dirtyAccountIds);
        foreach (var accountId in dirtyAccountIds)
        {
            Reconcile(accountId, isVisible: false);
        }
    }

    /// <summary>
    /// An exception from a read ends the pass. The notice is checked first, against the selected state
    /// from before the reads.
    /// </summary>
    public void ReconcileVisible()
    {
        if (IsStopped())
        {
            return;
        }

        _viewModel.ReconcileQuotaNoticeWithSelection();
        var visible = _viewModel.AccountList.Items.Select(item => item.AccountId).ToArray();
        var deferredOnly = DeferredExcept(visible);
        foreach (var accountId in visible)
        {
            Reconcile(accountId, isVisible: true);
        }

        ReconcileDirty(deferredOnly);
    }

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

    private bool IsStopped()
    {
        lock (_gate)
        {
            return _stopped;
        }
    }

    private void Reconcile(QuotaAccountId accountId, bool isVisible)
    {
        if (IsStopped())
        {
            return;
        }

        var isResolved = _tryRead(accountId, out var state);
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _ = isResolved ? _deferred.Remove(accountId) : _deferred.Add(accountId);
        }

        if (!isResolved)
        {
            if (isVisible)
            {
                _viewModel.AccountList.RefreshCachedRow(accountId);
            }

            return;
        }

        _viewModel.UpdateQuota(accountId, state, state?.IsEnabled == true);
    }
}
