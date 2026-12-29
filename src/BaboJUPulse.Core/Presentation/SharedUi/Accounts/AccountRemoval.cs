using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

/// <summary>
/// Removes one **Account** after the user confirmed its exact effects. An account that no
/// longer resolves is explained, and is neither confirmed nor removed.
/// </summary>
public static class AccountRemoval
{
    public static Task RunAsync(
        AccountManager accounts,
        QuotaAccountId accountId,
        Action<string> explain,
        Func<AccountRemovalPresentation, bool> confirm,
        Action<AccountOperationNotice> show,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(explain);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(show);
        if (accounts.GetConfiguration(accountId) is not { } configuration)
        {
            explain("This account is no longer available.");
            return Task.CompletedTask;
        }

        if (!confirm(AccountRemovalPresentation.Describe(configuration, accounts.Providers)) ||
            cancellationToken.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        return AccountOperationNotice.RunAsync(
            () => accounts.RemoveAsync(accountId, cancellationToken),
            show);
    }
}
