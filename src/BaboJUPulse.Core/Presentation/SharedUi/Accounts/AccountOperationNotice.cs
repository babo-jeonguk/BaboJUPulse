using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

/// <summary>
/// What the user reads after an account operation that did not succeed. The text does not
/// expose keys, HTTP status, raw provider responses, exception detail, or account
/// identifiers.
/// </summary>
public sealed record AccountOperationNotice(string Text, bool IsInformation)
{
    /// <summary>
    /// Runs one operation and shows its notice in the caller's context. A success and a
    /// cancellation show nothing. An expected local failure of the operation, or of showing
    /// its notice, becomes a notice, and any other exception propagates.
    /// </summary>
    public static async Task RunAsync(
        Func<Task<AccountOperationResult>> operation,
        Action<AccountOperationNotice> show,
        ProviderDescription? provider = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(show);
        try
        {
            var result = await operation().ConfigureAwait(true);
            if (!result.IsSuccess)
            {
                show(From(result, provider));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (AccountCleanupException)
        {
            show(From(AccountOperationResult.CleanupIncomplete));
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            show(From(AccountOperationResult.StorageFailure));
        }
    }

    private static AccountOperationNotice From(
        AccountOperationResult result,
        ProviderDescription? provider = null) =>
        new(Describe(result, provider), result.IsDeferredActivation);

    public static string Describe(AccountOperationResult result, ProviderDescription? provider = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsCleanupIncomplete)
        {
            return "The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete.";
        }

        if (result.IsDeferredActivation)
        {
            return "The previous quota read is still finishing. Quota monitoring was not started; try again after it completes.";
        }

        if (result.IsStorageFailure)
        {
            return "The local account configuration or protected credential could not be updated.";
        }

        if (result.IsLocalBindingFailure)
        {
            return "The local account binding is missing. Rebind, replace the key, or remove the account.";
        }

        return provider is not null &&
            AccountFailureText.Describe(provider, result.Failure?.Kind) is { } providerText
            ? providerText
            : DescribeQuotaFailure(result.Failure);
    }

    private static string DescribeQuotaFailure(QuotaReadFailure? failure) => failure?.Kind switch
    {
        QuotaFailureKind.AuthRequired => "The provider rejected or lost the saved authorization. Sign in with the provider CLI, or replace the key, then try again.",
        QuotaFailureKind.PermissionDenied => "The provider denied quota access. Check the account permissions or subscription, then replace or remove the account.",
        QuotaFailureKind.Unsupported => "This account does not expose a supported subscription quota.",
        QuotaFailureKind.ExecutableRejected => "The selected Antigravity executable was rejected. Choose a Google-signed Windows x64 antigravity.exe or agy.exe. Scripts, shims, and files with untrusted or unreadable metadata are not accepted.",
        QuotaFailureKind.DuplicateContext => "Another account already uses this local context directory. Select a distinct existing directory for the new account.",
        QuotaFailureKind.ContextRequired => "Select an existing local context directory for this account.",
        QuotaFailureKind.ContextUnavailable => "The local context directory could not be resolved safely. Select an existing directory and try again.",
        QuotaFailureKind.EnrollmentLimitReached => "The account was not added because the local limit, the provider's one-account limit, or another in-flight add prevented it. Remove an account or wait for the other operation, then try again.",
        QuotaFailureKind.Transient => "The provider did not respond. Try again later.",
        QuotaFailureKind.Malformed => "The provider returned an unsupported response.",
        QuotaFailureKind.AccountMismatch => "The saved credential no longer matches this account. Rebind or replace the key, then try again.",
        QuotaFailureKind.BindingUnavailable => "The protected provider key is missing or invalid. Rebind, replace the key, or remove the account.",
        QuotaFailureKind.Deferred => "The provider asked to wait longer than the supported retry window. Quota monitoring is paused; re-enable it later to retry.",
        QuotaFailureKind.NotAvailable => "The passive source has not provided data yet. Run the forwarding command in the intended application, then refresh.",
        QuotaFailureKind.Conflict => "Conflicting passive values were received. Wait for a consistent update before trusting the displayed quota.",
        _ => "The account operation could not be completed.",
    };
}
