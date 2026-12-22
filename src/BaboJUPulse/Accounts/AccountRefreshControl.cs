using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Routes refresh intent to one selected Account. The row Refresh action starts one
/// explicit manual attempt when the active coordinator is explicit-manual and uses the
/// existing Manual trigger otherwise; no trigger is inferred from a popup event, and an
/// alias or list index is never a lookup key.
/// </summary>
internal sealed class AccountRefreshControl
{
    private readonly AccountRuntimeSet _runtimes;

    internal AccountRefreshControl(AccountRuntimeSet runtimes)
    {
        ArgumentNullException.ThrowIfNull(runtimes);
        _runtimes = runtimes;
    }

    internal bool TryRequestRefresh(QuotaAccountId accountId, QuotaRefreshTrigger trigger) =>
        _runtimes.TryGet(accountId, out var runtime) && runtime.TryRequestRefresh(trigger);

    internal bool TryRequestRowRefresh(QuotaAccountId accountId)
    {
        if (!_runtimes.TryGet(accountId, out var runtime) ||
            runtime.ActiveCoordinator is not { } coordinator)
        {
            return false;
        }

        return coordinator.IsExplicitManual
            ? coordinator.Manual.TryRequest()
            : coordinator.RequestRefresh(QuotaRefreshTrigger.Manual);
    }
}
