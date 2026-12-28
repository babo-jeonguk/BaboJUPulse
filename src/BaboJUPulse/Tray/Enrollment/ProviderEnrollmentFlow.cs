using System.Windows;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>
/// The dialogs of the fixed standalone Rebind and Replace-key flows. They keep read-only
/// prefill and fresh consent separate from Add account.
/// </summary>
internal sealed class ProviderEnrollmentFlow
{
    private readonly AccountManager _accountManager;
    private readonly Window _owner;
    private readonly PulsePromptHost _promptHost;
    private readonly AccountOperationFeedback _feedback;
    private readonly Action<string> _showMessage;
    private readonly Action<Window> _attachDialogTheme;

    internal ProviderEnrollmentFlow(
        AccountManager accountManager,
        Window owner,
        PulsePromptHost promptHost,
        AccountOperationFeedback feedback,
        Action<string> showMessage,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(feedback);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _promptHost = promptHost;
        _feedback = feedback;
        _showMessage = showMessage;
        _attachDialogTheme = attachDialogTheme;
    }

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
            CodexEnrollmentInput.GetExecutablePath(configuration) ?? string.Empty,
            CodexEnrollmentInput.GetCodexHome(configuration),
            configuration.Alias);
        _attachDialogTheme(dialog);
        dialog.PrepareForShow();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _feedback.RunAsync(() => _accountManager.RebindAsync(
            accountId,
            CodexEnrollmentInput.FromConfiguration(configuration),
            cancellationToken)).ConfigureAwait(true);
    }

    internal Task ReplaceKeyAsync(QuotaAccountId accountId, CancellationToken cancellationToken) =>
        AccountKeyReplacement.RunAsync(
            _accountManager,
            accountId,
            () => EnrollmentDialogMessages.ConfirmReplaceKey(_promptHost, _owner),
            AskForReplacementKey,
            _feedback.Show,
            cancellationToken);

    private KeyReplacementSubmission? AskForReplacementKey(ProviderId providerId)
    {
        if (providerId != OpenCodeGoProvider.ProviderId)
        {
            return null;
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
            return null;
        }

        var submission = dialog.TakeConfirmedSubmission();
        if (submission is null)
        {
            _showMessage(OpenCodeGoEnrollmentInput.MissingKeyMessage);
        }

        return submission;
    }
}
