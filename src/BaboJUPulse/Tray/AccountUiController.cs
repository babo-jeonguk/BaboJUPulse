using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.Tray.Settings;
using BaboJUPulse.Tray.SharedUi;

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
    private readonly TrayPopup _popup;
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
        _popup = popup;
        _viewModel = viewModel;
        _dispatcher = dispatcher;
        QuotaDisplay = new QuotaDisplayDelivery(viewModel, accountManager.TryReadQuotaState);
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
        popup.DisableAccountRequested += OnDisableAccountRequested;
        popup.EnableAccountRequested += OnEnableAccountRequested;
        popup.RebindAccountRequested += OnRebindAccountRequested;
        popup.ReplaceKeyRequested += OnReplaceKeyRequested;
        popup.RenameAccountRequested += OnRenameAccountRequested;
        popup.RemoveAccountRequested += OnRemoveAccountRequested;
        popup.SettingsRequested += OnSettingsRequested;
    }

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        await _secondarySettings.LoadAsync(linked.Token).ConfigureAwait(true);
        _viewModel.ShowLoadedCollection(await _accountManager.LoadAsync(linked.Token).ConfigureAwait(true));
    }

    internal async Task<bool> StopAsync()
    {
        _promptHost.Stop();
        UnsubscribeSettings();
        var secondarySettings = _secondarySettings.StopAsync();
        var accounts = _accountManager.StopAsync();
        var secondarySettingsTimedOut = await secondarySettings.ConfigureAwait(false);
        var accountsTimedOut = await accounts.ConfigureAwait(false);
        _stopped = true;
        DisposeLifetime();
        return secondarySettingsTimedOut || accountsTimedOut;
    }

    /// <summary>The one display handoff of the tray. The updater shares it and stops it.</summary>
    internal QuotaDisplayDelivery QuotaDisplay { get; }

    internal AccountManager AccountManager => _accountManager;

    internal void RequestPopupOpenRefresh()
    {
        if (_viewModel.AccountList.SelectedAccountId is { } selected)
        {
            _accountManager.TryRequestRefresh(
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
        UnsubscribeSettings();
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

    private void UnsubscribeSettings()
    {
        _popup.SettingsRequested -= OnSettingsRequested;
    }

    private async void OnSettingsRequested(object? sender, EventArgs e) =>
        await _secondarySettings.OpenSettingsAsync().ConfigureAwait(true);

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

    private void OnRefreshQuotaRequested(object? sender, AccountActionEventArgs e)
    {
        if (AccountFor(e) is not { } account)
        {
            return;
        }

        e.Admitted = _actions.Refresh(account.AccountId, out var explicitAdmission);
        QuotaDisplay.PresentRowRefresh(account, e.Admitted, explicitAdmission);
    }

    private AccountListItemViewModel? AccountFor(AccountActionEventArgs e) =>
        _viewModel.AccountList.Items.FirstOrDefault(item => item.AccountId == e.AccountId);
}
