using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Removes one **Account** after the user confirmed its exact effects. An account that no
/// longer resolves is explained, and is neither confirmed nor removed.
/// </summary>
public static class AccountRemoval
{
    public static async Task<AccountOperationNotice?> RunAsync(
        AccountManager accounts,
        QuotaAccountId accountId,
        Action<string> explain,
        Func<AccountRemovalPresentation, bool> confirm,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(explain);
        ArgumentNullException.ThrowIfNull(confirm);
        if (accounts.GetConfiguration(accountId) is not { } configuration)
        {
            explain("This account is no longer available.");
            return null;
        }

        if (!confirm(AccountRemovalPresentation.Describe(configuration, accounts.Providers)) ||
            cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        return await AccountOperationNotice
            .RunAsync(() => accounts.RemoveAsync(accountId, cancellationToken))
            .ConfigureAwait(false);
    }
}
