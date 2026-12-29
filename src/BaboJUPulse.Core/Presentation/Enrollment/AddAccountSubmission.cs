using System.Security.Cryptography;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// Moves the entered key out of its control into a new buffer, or returns false when the
/// control is empty. The buffer is assigned before the control is cleared, so the caller
/// owns it, and must zero it, even when clearing the control throws.
/// </summary>
public delegate bool TryTakeEnrollmentKey(out byte[] key);

/// <summary>The entered key of an open form, and the sentence for an empty control.</summary>
public sealed record EnrollmentKeySource(TryTakeEnrollmentKey TryTake, string MissingMessage);

/// <summary>
/// Enrolls one **Account** from an admitted form and tells the Add account flow how it
/// ended. The caller has already checked the values and the consent.
/// </summary>
public static class AddAccountSubmission
{
    /// <summary>
    /// The key buffer is zeroed on every path. The form is reset, in the caller's context,
    /// before every returned result except a committed **Account**. An unexpected exception
    /// propagates without a reset.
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
        byte[] key = [];
        try
        {
            if (keySource is not null && !keySource.TryTake(out key))
            {
                resetForm();
                return AddAccountSubmissionResult.Failed(keySource.MissingMessage);
            }

            return await EnrollAsync(
                accounts,
                providerId,
                input,
                keySource is null ? null : key,
                resetForm,
                cancellationToken).ConfigureAwait(true);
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
