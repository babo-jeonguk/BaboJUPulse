using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// Replaces the user-supplied key of one **Account**: it removes the **Account** after the
/// user confirmed that, asks for the new key, and enrolls a new **Account**. Nothing is
/// created again when the user gives no key after the removal.
/// </summary>
public static class AccountKeyReplacement
{
    /// <param name="accounts">The collection that holds the **Account**.</param>
    /// <param name="accountId">The **Account** to replace.</param>
    /// <param name="confirm">Asks whether to remove the **Account** and its key.</param>
    /// <param name="askForKey">
    /// Asks for the new key, and returns null when there is none. The result is disposed here.
    /// </param>
    /// <param name="show">Shows the notice of a failed removal or enrollment.</param>
    /// <param name="cancellationToken">Ends the replacement when the application stops.</param>
    public static async Task RunAsync(
        AccountManager accounts,
        QuotaAccountId accountId,
        Func<bool> confirm,
        Func<ProviderId, KeyReplacementSubmission?> askForKey,
        Action<AccountOperationNotice> show,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(askForKey);
        ArgumentNullException.ThrowIfNull(show);
        if (accounts.GetConfiguration(accountId) is not
            {
                AuthorizationKind: QuotaAuthorizationKind.UserSuppliedKey,
            } configuration ||
            !confirm() ||
            cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var removed = await RemoveAsync(accounts, accountId, cancellationToken).ConfigureAwait(true);
        if (!removed.IsSuccess)
        {
            await AccountOperationNotice.RunAsync(() => Task.FromResult(removed), show).ConfigureAwait(true);
            return;
        }

        var providerId = new ProviderId(configuration.ProviderId);
        using var submission = askForKey(providerId);
        if (submission is not null)
        {
            await EnrollAsync(accounts, providerId, submission, show, cancellationToken).ConfigureAwait(true);
        }
    }

    private static Task EnrollAsync(
        AccountManager accounts,
        ProviderId providerId,
        KeyReplacementSubmission submission,
        Action<AccountOperationNotice> show,
        CancellationToken cancellationToken) =>
        AccountOperationNotice.RunAsync(
            () => accounts.EnrollAsync(providerId, submission.Request, submission.Key, cancellationToken),
            show);

    private static async Task<AccountOperationResult> RemoveAsync(
        AccountManager accounts,
        QuotaAccountId accountId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await accounts.RemoveAsync(accountId, cancellationToken).ConfigureAwait(false);
        }
        catch (AccountCleanupException)
        {
            return AccountOperationResult.CleanupIncomplete;
        }
    }
}
