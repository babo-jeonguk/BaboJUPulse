using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// Removes the **Account** and enrolls a new one. If the user gives no key after the removal, nothing
/// is created again.
/// </summary>
public static class AccountKeyReplacement
{
    /// <param name="askForKey">Returns null when there is no key. The result is disposed here.</param>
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
