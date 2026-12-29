using System.Windows;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.Tray.Enrollment;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray;

/// <summary>
/// Runs account dialogs and manager operations for the tray popup. The caller resolves
/// the target <see cref="QuotaAccountId"/> from the clicked row before entering here.
/// </summary>
internal sealed class AccountActionHost
{
    private readonly AccountManager _accountManager;
    private readonly ProviderEnrollmentFlow _enrollmentFlow;
    private readonly AccountOperationFeedback _feedback;
    private readonly TrayPopup _popup;
    private readonly PulsePromptHost _promptHost;
    private readonly Action<string> _showMessage;
    private readonly Action<string> _showAccountCollectionNotice;
    private readonly Action<Window> _attachDialogTheme;
    private readonly AddAccountInvocationGate _addAccountGate = new();

    internal AccountActionHost(
        AccountManager accountManager,
        TrayPopup popup,
        PulsePromptHost promptHost,
        Action<Window> attachDialogTheme,
        Action<string> showMessage,
        Action<string> showAccountCollectionNotice)
    {
        ArgumentNullException.ThrowIfNull(promptHost);
        _accountManager = accountManager;
        _popup = popup;
        _promptHost = promptHost;
        _attachDialogTheme = attachDialogTheme;
        _showMessage = showMessage;
        _showAccountCollectionNotice = showAccountCollectionNotice;
        _feedback = new AccountOperationFeedback(popup, promptHost);
        _enrollmentFlow = new ProviderEnrollmentFlow(
            accountManager,
            popup,
            promptHost,
            _feedback.Show,
            showMessage,
            attachDialogTheme);
    }

    internal async Task AddAccountAsync(CancellationToken cancellationToken)
    {
        if (!_addAccountGate.TryEnter())
        {
            return;
        }

        try
        {
            var host = new AccountAddFlowHost(
                _accountManager,
                _popup,
                _showAccountCollectionNotice,
                _attachDialogTheme);
            await host.RunAsync(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _addAccountGate.Exit();
        }
    }

    internal async Task RebindAsync(QuotaAccountId accountId, CancellationToken cancellationToken)
    {
        if (_accountManager.GetConfiguration(accountId) is not { } configuration)
        {
            return;
        }

        await _enrollmentFlow.RebindAsync(accountId, configuration, cancellationToken).ConfigureAwait(true);
    }

    internal async Task ReplaceKeyAsync(QuotaAccountId accountId, CancellationToken cancellationToken) =>
        await _enrollmentFlow.ReplaceKeyAsync(accountId, cancellationToken).ConfigureAwait(true);

    internal async Task RenameAsync(QuotaAccountId accountId, string alias, CancellationToken cancellationToken)
    {
        var dialog = new AccountAliasDialog(alias)
        {
            Owner = _popup,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _feedback.RunAsync(
            () => _accountManager.UpdateAliasAsync(accountId, dialog.Alias, cancellationToken));
    }

    internal async Task DisableAsync(QuotaAccountId accountId, CancellationToken cancellationToken) =>
        await _feedback.RunAsync(
            () => _accountManager.DisableAsync(accountId, cancellationToken)).ConfigureAwait(true);

    internal async Task EnableAsync(QuotaAccountId accountId, CancellationToken cancellationToken)
    {
        var provider = _accountManager.GetConfiguration(accountId) is { } configuration
            ? _accountManager.Providers.Describe(new ProviderId(configuration.ProviderId))
            : null;
        await _feedback.RunAsync(
            () => _accountManager.EnableAsync(accountId, cancellationToken),
            provider).ConfigureAwait(true);
    }

    internal async Task RemoveAsync(QuotaAccountId accountId, CancellationToken cancellationToken) =>
        await AccountRemoval.RunAsync(
            _accountManager,
            accountId,
            _showMessage,
            removal => AccountRemovalPrompt.Confirm(_promptHost, _popup, removal),
            _feedback.Show,
            cancellationToken).ConfigureAwait(true);

    internal bool Refresh(QuotaAccountId accountId, out QuotaAccountState? explicitAdmission)
    {
        return _accountManager.TryRequestRowRefresh(accountId, out explicitAdmission);
    }
}
