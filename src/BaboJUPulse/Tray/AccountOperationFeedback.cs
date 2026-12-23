using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Presents the provider-independent account operation result. Messages do not expose
/// keys, HTTP status, raw provider responses, or account identifiers.
/// </summary>
internal sealed class AccountOperationFeedback
{
    private readonly TrayPopup _popup;
    private readonly PulsePromptHost _promptHost;

    internal AccountOperationFeedback(TrayPopup popup, PulsePromptHost promptHost)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(promptHost);
        _popup = popup;
        _promptHost = promptHost;
    }

    internal async Task RunAsync(
        Func<Task<AccountOperationResult>> operation,
        ProviderId? providerId = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            Show(await operation().ConfigureAwait(true), providerId);
        }
        catch (OperationCanceledException)
        {
        }
        catch (AccountCleanupException)
        {
            Show(AccountOperationResult.CleanupIncomplete);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            Show(AccountOperationResult.StorageFailure);
        }
    }

    internal void Show(AccountOperationResult result, ProviderId? providerId = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsSuccess)
        {
            return;
        }

        _promptHost.ShowNotice(
            _popup,
            new PulsePromptMessage(
                "Account operation",
                Describe(result, providerId),
                result.IsDeferredActivation
                    ? PulsePromptTone.Information
                    : PulsePromptTone.Caution));
    }

    internal static string Describe(AccountOperationResult result, ProviderId? providerId = null)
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

        return providerId is { } provider &&
            ClaudeCodeFailureText.Describe(provider, result.Failure?.Kind) is { } claudeCode
            ? claudeCode
            : DescribeQuotaFailure(result.Failure);
    }

    private static string DescribeQuotaFailure(QuotaReadFailure? failure) => failure?.Kind switch
    {
        QuotaFailureKind.AuthRequired => "The provider rejected or lost the saved authorization. Sign in with the provider CLI, or replace the key, then try again.",
        QuotaFailureKind.PermissionDenied => "The provider denied quota access. Check the account permissions or subscription, then replace or remove the account.",
        QuotaFailureKind.Unsupported => "This account does not expose a supported subscription quota.",
        QuotaFailureKind.ExecutableRejected => "The selected Antigravity executable was rejected or changed after approval. Choose a signed Windows x64 antigravity.exe or agy.exe, then remove and re-enroll to approve the current binary. Scripts, shims, untrusted or unreadable metadata, and changed files are not accepted.",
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
