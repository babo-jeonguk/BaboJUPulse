using System.Windows;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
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
    private readonly Action<AccountOperationNotice> _showNotice;
    private readonly Action<string> _showMessage;
    private readonly Action<Window> _attachDialogTheme;

    internal ProviderEnrollmentFlow(
        AccountManager accountManager,
        Window owner,
        PulsePromptHost promptHost,
        Action<AccountOperationNotice> showNotice,
        Action<string> showMessage,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(showNotice);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _promptHost = promptHost;
        _showNotice = showNotice;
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

        await AccountOperationNotice.RunAsync(
            () => _accountManager.RebindAsync(
                accountId,
                CodexEnrollmentInput.FromConfiguration(configuration),
                cancellationToken),
            _showNotice).ConfigureAwait(true);
    }

    internal Task ReplaceKeyAsync(QuotaAccountId accountId, CancellationToken cancellationToken) =>
        AccountKeyReplacement.RunAsync(
            _accountManager,
            accountId,
            () => EnrollmentDialogMessages.ConfirmReplaceKey(_promptHost, _owner),
            AskForReplacementKey,
            _showNotice,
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
