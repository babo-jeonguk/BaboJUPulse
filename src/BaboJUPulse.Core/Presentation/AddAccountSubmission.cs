using System.Security.Cryptography;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// The entered provider key of an open form. <paramref name="Take"/> moves the key out of
/// its control into a new buffer, or returns null when the control is empty.
/// </summary>
public sealed record EnrollmentKeySource(Func<byte[]?> Take, string MissingMessage);

/// <summary>
/// Enrolls one **Account** from an admitted form and tells the Add account flow how it
/// ended. The caller has already checked the values and the consent.
/// </summary>
public static class AddAccountSubmission
{
    /// <summary>
    /// The key buffer is zeroed on every path. The form is reset, in the caller's context,
    /// after every outcome except a committed **Account**.
    /// </summary>
    public static async Task<AddAccountSubmissionResult> RunAsync(
        AccountManager accounts,
        ProviderId providerId,
        EnrollmentInput input,
        EnrollmentKeySource? keySource,
        Action resetForm,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(resetForm);
        byte[]? key = null;
        try
        {
            if (keySource is not null && (key = keySource.Take()) is null)
            {
                resetForm();
                return AddAccountSubmissionResult.Failed(keySource.MissingMessage);
            }

            return await EnrollAsync(accounts, providerId, input, key, resetForm, cancellationToken)
                .ConfigureAwait(true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static async Task<AddAccountSubmissionResult> EnrollAsync(
        AccountManager accounts,
        ProviderId providerId,
        EnrollmentInput input,
        byte[]? key,
        Action resetForm,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = input.CreateRequest();
            var enrollment = key is null
                ? accounts.EnrollAsync(providerId, request, cancellationToken)
                : accounts.EnrollAsync(providerId, request, key, cancellationToken);
            var result = ResultOf(
                await enrollment.ConfigureAwait(true),
                accounts.Providers.Describe(providerId));
            if (result.Outcome != AddAccountSubmissionOutcome.Committed)
            {
                resetForm();
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            resetForm();
            return AddAccountSubmissionResult.Cancelled();
        }
        catch (AccountCleanupException)
        {
            resetForm();
            return ResultOf(AccountOperationResult.CleanupIncomplete);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            resetForm();
            return ResultOf(AccountOperationResult.StorageFailure);
        }
    }

    internal static AddAccountSubmissionResult ResultOf(
        AccountOperationResult result,
        ProviderDescription? provider = null)
    {
        if (result.IsSuccess)
        {
            return result.AccountId is { } accountId
                ? AddAccountSubmissionResult.Committed(accountId)
                : AddAccountSubmissionResult.CommittedWithoutAccountId();
        }

        var message = AccountOperationNotice.Describe(result, provider);
        return result.IsCleanupIncomplete
            ? AddAccountSubmissionResult.CleanupIncomplete(message)
            : AddAccountSubmissionResult.Failed(message);
    }
}
