using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Tray;

/// <summary>
/// Provider-specific enrollment submission and fixed standalone Rebind/Replace-key
/// flows. Add account passes the active validated editor snapshot once; standalone
/// flows keep read-only prefill, fresh consent, removal-before-enrollment, and provider
/// execution unchanged.
/// </summary>
internal sealed class ProviderEnrollmentFlow
{
    private readonly AccountManager _accountManager;
    private readonly Window _owner;
    private readonly PulsePromptHost _promptHost;
    private readonly Func<Func<Task<AccountOperationResult>>, Task> _runOperation;
    private readonly Action<string> _showMessage;
    private readonly Action<Window> _attachDialogTheme;
    private readonly AddAccountProviderSubmission _addSubmission;

    internal ProviderEnrollmentFlow(
        AccountManager accountManager,
        Window owner,
        PulsePromptHost promptHost,
        Func<Func<Task<AccountOperationResult>>, Task> runOperation,
        Action<string> showMessage,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(runOperation);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _promptHost = promptHost;
        _runOperation = runOperation;
        _showMessage = showMessage;
        _attachDialogTheme = attachDialogTheme;
        _addSubmission = new AddAccountProviderSubmission(accountManager);
    }

    internal Task<AddAccountSubmissionResult> SubmitAddAsync(
        ProviderId providerId,
        IEnrollmentEditor editor,
        CancellationToken cancellationToken) =>
        _addSubmission.SubmitAsync(providerId, editor, cancellationToken);

    internal async Task RebindAsync(
        QuotaAccountId accountId,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        using var dialog = new CodexAccountDialog
        {
            Owner = _owner,
        };
        dialog.Prefill(
            CodexAccountEnrollmentRequests.GetExecutablePath(configuration) ?? string.Empty,
            CodexAccountEnrollmentRequests.GetCodexHome(configuration),
            configuration.Alias);
        _attachDialogTheme(dialog);
        dialog.PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _runOperation(() => _accountManager.RebindAsync(
            accountId,
            CodexAccountEnrollmentRequests.FromConfiguration(configuration),
            cancellationToken)).ConfigureAwait(true);
    }

    internal async Task ReplaceKeyAsync(
        QuotaAccountId accountId,
        AccountConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.AuthorizationKind != QuotaAuthorizationKind.UserSuppliedKey)
        {
            return;
        }

        if (!EnrollmentDialogMessages.ConfirmReplaceKey(_promptHost, _owner))
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        AccountOperationResult removed;
        try
        {
            removed = await _accountManager.RemoveAsync(accountId, cancellationToken).ConfigureAwait(true);
        }
        catch (AccountCleanupException)
        {
            removed = AccountOperationResult.CleanupIncomplete;
        }

        if (!removed.IsSuccess)
        {
            await _runOperation(() => Task.FromResult(removed)).ConfigureAwait(true);
            return;
        }

        await EnrollReplacementKeyAsync(new ProviderId(configuration.ProviderId), cancellationToken)
            .ConfigureAwait(true);
    }

    private async Task EnrollReplacementKeyAsync(
        ProviderId providerId,
        CancellationToken cancellationToken)
    {
        if (providerId != OpenCodeGoProvider.ProviderId)
        {
            return;
        }

        using var dialog = new OpenCodeGoAccountDialog
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        dialog.PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            dialog.DiscardConfirmedSubmission();
            return;
        }

        var submission = dialog.TakeConfirmedSubmission();
        if (submission is null)
        {
            _showMessage("Enter the OpenCode Go API key.");
            return;
        }

        using (submission)
        {
            await _runOperation(() => _accountManager.EnrollAsync(
                providerId,
                OpenCodeGoAccountEnrollmentRequests.Create(
                    submission.Alias,
                    consentGranted: true),
                submission.Key,
                cancellationToken)).ConfigureAwait(true);
        }
    }
}
