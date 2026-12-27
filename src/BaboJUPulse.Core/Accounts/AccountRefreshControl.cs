using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Routes refresh intent to one selected Account. The row Refresh action starts one
/// explicit manual attempt when the active coordinator is explicit-manual and uses the
/// existing Manual trigger otherwise; no trigger is inferred from a popup event, and an
/// alias or list index is never a lookup key.
/// </summary>
public sealed class AccountRefreshControl
{
    private readonly AccountRuntimeSet _runtimes;

    internal AccountRefreshControl(AccountRuntimeSet runtimes)
    {
        ArgumentNullException.ThrowIfNull(runtimes);
        _runtimes = runtimes;
    }

    public bool TryRequestRefresh(QuotaAccountId accountId, QuotaRefreshTrigger trigger) =>
        _runtimes.TryGet(accountId, out var runtime) && runtime.TryRequestRefresh(trigger);

    public bool TryRequestRowRefresh(QuotaAccountId accountId, out QuotaAccountState? explicitAdmission)
    {
        explicitAdmission = null;
        return _runtimes.TryGet(accountId, out var runtime) &&
            runtime.TryRequestRowRefresh(out explicitAdmission);
    }
}
