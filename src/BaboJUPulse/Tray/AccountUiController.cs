using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Hosts the account dialogs and user intent for the tray popup. Every action captures
/// the selected **QuotaAccountId** before it awaits, so a later selection change can
/// never redirect the operation to another **Account**.
/// </summary>
internal sealed class AccountUiController : IDisposable
{
    private readonly AccountManager _accountManager;
    private readonly ProviderEnrollmentFlow _enrollmentFlow;
    private readonly AccountOperationFeedback _feedback;
    private readonly TraySecondarySettingsHost _secondarySettings;
    private readonly Action<Window> _attachDialogTheme;
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private readonly Dispatcher _dispatcher;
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
        _attachDialogTheme = attachDialogTheme;
        _popup = popup;
        _viewModel = viewModel;
        _dispatcher = dispatcher;
        _feedback = CreateFeedback(popup);
        _enrollmentFlow = CreateEnrollmentFlow(popup);

        _popup.AddAccountRequested += OnAddAccountRequested;
        _popup.RefreshQuotaRequested += OnRefreshQuotaRequested;
        _popup.DisableAccountRequested += OnDisableAccountRequested;
        _popup.EnableAccountRequested += OnEnableAccountRequested;
        _popup.RebindAccountRequested += OnRebindAccountRequested;
        _popup.ReplaceKeyRequested += OnReplaceKeyRequested;
        _popup.RenameAccountRequested += OnRenameAccountRequested;
        _popup.RemoveAccountRequested += OnRemoveAccountRequested;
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

    private static AccountOperationFeedback CreateFeedback(TrayPopup owner) => new(owner);

    private ProviderEnrollmentFlow CreateEnrollmentFlow(TrayPopup popup) =>
        new(_accountManager, popup, _feedback.RunAsync, ShowMessage, _attachDialogTheme);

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
        await AccountAddFlow.AddAccountAsync(
            _accountManager,
            _popup,
            ShowMessage,
            ShowAccountCollectionNotice,
            _enrollmentFlow,
            _attachDialogTheme,
            _lifetime.Token).ConfigureAwait(true);

    private async void OnRebindAccountRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account ||
            _accountManager.GetConfiguration(account.AccountId) is not { } configuration)
        {
            return;
        }

        await _enrollmentFlow.RebindAsync(account.AccountId, configuration, _lifetime.Token);
    }

    private async void OnReplaceKeyRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account ||
            _accountManager.GetConfiguration(account.AccountId) is not { } configuration)
        {
            return;
        }

        await _enrollmentFlow.ReplaceKeyAsync(account.AccountId, configuration, _lifetime.Token);
    }

    private async void OnRenameAccountRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account)
        {
            return;
        }

        var accountId = account.AccountId;
        var dialog = new AccountAliasDialog(account.Alias)
        {
            Owner = _popup,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _feedback.RunAsync(
            () => _accountManager.UpdateAliasAsync(accountId, dialog.Alias, _lifetime.Token));
    }

    private async void OnDisableAccountRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account)
        {
            return;
        }

        var accountId = account.AccountId;
        await _feedback.RunAsync(() => _accountManager.DisableAsync(accountId, _lifetime.Token));
    }

    private async void OnEnableAccountRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account)
        {
            return;
        }

        var accountId = account.AccountId;
        await _feedback.RunAsync(() => _accountManager.EnableAsync(accountId, _lifetime.Token));
    }

    private async void OnRemoveAccountRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account)
        {
            return;
        }

        var accountId = account.AccountId;
        if (!AccountRemovalPrompt.Confirm(_popup))
        {
            return;
        }

        await _feedback.RunAsync(() => _accountManager.RemoveAsync(accountId, _lifetime.Token));
    }

    private async void OnRefreshQuotaRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is not { } account)
        {
            return;
        }

        var state = _accountManager.GetCurrentState(account.AccountId);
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

            var confirmation = _accountManager.Refresh
                .CreateManualRefreshConfirmation(account.AccountId);
            if (confirmation is null ||
                !_accountManager.Refresh.TryRequestManualRefresh(
                    account.AccountId,
                    confirmation))
            {
                ShowMessage(
                    "Refresh is not available yet. Wait for the current read or the minimum refresh age, then try again.");
            }

            return;
        }

        _accountManager.Refresh.TryRequestRefresh(
            account.AccountId,
            QuotaRefreshTrigger.Manual);
    }

    private AccountListItemViewModel? SelectedAccount() => _viewModel.AccountList.SelectedAccount;
}
