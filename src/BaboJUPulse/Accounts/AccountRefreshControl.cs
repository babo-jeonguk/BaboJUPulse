using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Routes explicit refresh intent to one selected Account. Automatic triggers and the
/// one-time manual confirmation cross the same runtime boundary; no trigger is inferred
/// from a popup event, and an alias or list index is never a lookup key.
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

    internal bool TryRequestManualRefresh(
        QuotaAccountId accountId,
        QuotaManualRefreshConfirmation confirmation) =>
        _runtimes.TryGet(accountId, out var runtime) &&
        runtime.ActiveCoordinator?.Manual.TryRequest(confirmation) == true;

    internal QuotaManualRefreshConfirmation? CreateManualRefreshConfirmation(
        QuotaAccountId accountId) =>
        _runtimes.TryGet(accountId, out var runtime)
            ? runtime.ActiveCoordinator?.Manual.Create()
            : null;
}
