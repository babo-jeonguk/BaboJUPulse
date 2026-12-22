using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Hosts the account dialogs and user intent for the tray popup. Every action resolves
/// the target **QuotaAccountId** from the invoked row before it awaits, so a later
/// selection change can never redirect the operation to another **Account**.
/// </summary>
internal sealed class AccountUiController : IDisposable
{
    private readonly AccountManager _accountManager;
    private readonly TraySecondarySettingsHost _secondarySettings;
    private readonly TrayPopupViewModel _viewModel;
    private readonly Dispatcher _dispatcher;
    private readonly PulsePromptHost _promptHost;
    private readonly AccountActionHost _actions;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _lifetimeGate = new();
    private bool _stopped;
    private bool _lifetimeDisposed;

    internal AccountUiController(
        AccountManager accountManager,
        TraySecondarySettingsHost secondarySettings,
        Action<Window> attachDialogTheme,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(secondarySettings);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _accountManager = accountManager;
        _secondarySettings = secondarySettings;
        _viewModel = viewModel;
        _dispatcher = dispatcher;
        _promptHost = secondarySettings.PromptHost;
        _actions = new AccountActionHost(
            accountManager,
            popup,
            _promptHost,
            attachDialogTheme,
            ShowMessage,
            ShowAccountCollectionNotice);

        popup.AddAccountRequested += OnAddAccountRequested;
        popup.RefreshQuotaRequested += OnRefreshQuotaRequested;
        popup.FinishSetupRequested += OnFinishSetupRequested;
        popup.DisableAccountRequested += OnDisableAccountRequested;
        popup.EnableAccountRequested += OnEnableAccountRequested;
        popup.RebindAccountRequested += OnRebindAccountRequested;
        popup.ReplaceKeyRequested += OnReplaceKeyRequested;
        popup.RenameAccountRequested += OnRenameAccountRequested;
        popup.RemoveAccountRequested += OnRemoveAccountRequested;
    }

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        await _secondarySettings.LoadAsync(linked.Token).ConfigureAwait(true);
        var load = await _accountManager.LoadAsync(linked.Token).ConfigureAwait(true);
        if (load.IsReadOnly)
        {
            _viewModel.ShowQuotaUnavailable(AccountManager.ReadOnlyCollectionRecoveryMessage);
        }
        else if (load.Accounts.Count == 0)
        {
            _viewModel.ShowQuotaUnavailable("No accounts configured. Add an account to monitor provider quota.");
        }
        else
        {
            _viewModel.ClearAccountCollectionNotice();
        }
    }

    internal async Task<bool> StopAsync()
    {
        _promptHost.Stop();
        var secondarySettings = _secondarySettings.StopAsync();
        var accounts = _accountManager.StopAsync();
        var secondarySettingsTimedOut = await secondarySettings.ConfigureAwait(false);
        var accountsTimedOut = await accounts.ConfigureAwait(false);
        _stopped = true;
        DisposeLifetime();
        return secondarySettingsTimedOut || accountsTimedOut;
    }

    internal QuotaAccountState? GetCurrentState(QuotaAccountId accountId) =>
        _accountManager.GetCurrentState(accountId);

    internal AccountManager AccountManager => _accountManager;

    internal void RequestPopupOpenRefresh()
    {
        if (_viewModel.AccountList.SelectedAccountId is { } selected)
        {
            _accountManager.Refresh.TryRequestRefresh(
                new QuotaAccountId(selected),
                QuotaRefreshTrigger.PopupOpen);
        }
    }

    internal void ShowMessage(string message) =>
        _ = _dispatcher.InvokeAsync(() => _viewModel.ShowQuotaNotice(message));

    internal void ShowAccountCollectionNotice(string message) =>
        _ = _dispatcher.InvokeAsync(() => _viewModel.ShowAccountCollectionNotice(message));

    public void Dispose()
    {
        _promptHost.Stop();
        lock (_lifetimeGate)
        {
            if (!_lifetimeDisposed)
            {
                _lifetime.Cancel();
            }
        }

        var secondarySettingsCompletion = _secondarySettings.Completion;
        _secondarySettings.Dispose();
        if (secondarySettingsCompletion.IsCompleted)
        {
            _accountManager.Dispose();
        }
        else
        {
            _ = ReleaseAccountManagerAfterAsync(secondarySettingsCompletion);
        }

        if (_stopped)
        {
            DisposeLifetime();
        }
    }

    private async Task ReleaseAccountManagerAfterAsync(Task completion)
    {
        await completion.ConfigureAwait(false);
        _accountManager.Dispose();
    }

    private void DisposeLifetime()
    {
        lock (_lifetimeGate)
        {
            if (_lifetimeDisposed)
            {
                return;
            }

            _lifetimeDisposed = true;
            _lifetime.Dispose();
        }
    }

    private async void OnAddAccountRequested(object? sender, EventArgs e) =>
        await _actions.AddAccountAsync(_lifetime.Token).ConfigureAwait(true);

    private async void OnRebindAccountRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.RebindAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnReplaceKeyRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.ReplaceKeyAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnRenameAccountRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.RenameAsync(account.AccountId, account.Alias, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnDisableAccountRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.DisableAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnEnableAccountRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.EnableAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnRemoveAccountRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.RemoveAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnRefreshQuotaRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is { } account)
        {
            await _actions.RefreshAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
        }
    }

    private async void OnFinishSetupRequested(object? sender, AccountActionEventArgs e)
    {
        try
        {
            if (AccountFor(e) is { } account)
            {
                await _actions.FinishSetupAsync(account.AccountId, _lifetime.Token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private AccountListItemViewModel? AccountFor(AccountActionEventArgs e) =>
        _viewModel.AccountList.Items.FirstOrDefault(item => item.AccountId == e.AccountId);
}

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
            _feedback.RunAsync,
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
            await AccountAddFlow.AddAccountAsync(
                _accountManager,
                _popup,
                _showAccountCollectionNotice,
                _enrollmentFlow,
                _attachDialogTheme,
                cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _addAccountGate.Exit();
        }
    }

    internal async Task FinishSetupAsync(QuotaAccountId accountId, CancellationToken cancellationToken)
    {
        if (!_addAccountGate.TryEnter())
        {
            return;
        }

        try
        {
            if (_accountManager.GetConfiguration(accountId) is not { } configuration ||
                !string.Equals(configuration.ProviderId, "claude-code", StringComparison.Ordinal))
            {
                _showMessage("This account is no longer available.");
                return;
            }

            var setup = ClaudeCodeAccountEnrollmentRequests.CreateSetupPresentation(
                accountId,
                configuration);
            var reopen = new ClaudeCodeSetupReopen(configuration.Alias, setup);
            await AccountAddFlow.FinishClaudeCodeSetupAsync(
                _accountManager,
                _popup,
                _showAccountCollectionNotice,
                _enrollmentFlow,
                _attachDialogTheme,
                reopen,
                cancellationToken).ConfigureAwait(true);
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

    internal async Task ReplaceKeyAsync(QuotaAccountId accountId, CancellationToken cancellationToken)
    {
        if (_accountManager.GetConfiguration(accountId) is not { } configuration)
        {
            return;
        }

        await _enrollmentFlow.ReplaceKeyAsync(accountId, configuration, cancellationToken).ConfigureAwait(true);
    }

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

    internal async Task EnableAsync(QuotaAccountId accountId, CancellationToken cancellationToken) =>
        await _feedback.RunAsync(
            () => _accountManager.EnableAsync(accountId, cancellationToken)).ConfigureAwait(true);

    internal async Task RemoveAsync(QuotaAccountId accountId, CancellationToken cancellationToken)
    {
        if (_accountManager.GetConfiguration(accountId) is not { } configuration)
        {
            _showMessage("This account is no longer available.");
            return;
        }

        if (!AccountRemovalPrompt.Confirm(_promptHost, _popup, configuration))
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        await _feedback.RunAsync(
            () => _accountManager.RemoveAsync(accountId, cancellationToken)).ConfigureAwait(true);
    }

    internal async Task RefreshAsync(QuotaAccountId accountId, CancellationToken cancellationToken)
    {
        var state = _accountManager.GetCurrentState(accountId);
        if (state?.RequiresManualRefreshConfirmation == true)
        {
            var dialog = new AntigravityManualRefreshDialog
            {
                Owner = _popup,
            };
            _attachDialogTheme(dialog);
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            var confirmation = _accountManager.Refresh.CreateManualRefreshConfirmation(accountId);
            if (confirmation is null ||
                !_accountManager.Refresh.TryRequestManualRefresh(accountId, confirmation))
            {
                _showMessage(
                    "Refresh is not available yet. Wait for the current read or the minimum refresh age, then try again.");
            }

            return;
        }

        _accountManager.Refresh.TryRequestRefresh(accountId, QuotaRefreshTrigger.Manual);
    }
}
