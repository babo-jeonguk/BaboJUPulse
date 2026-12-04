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
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private readonly Dispatcher _dispatcher;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _lifetimeGate = new();
    private bool _stopped;
    private bool _lifetimeDisposed;

    internal AccountUiController(
        TimeProvider timeProvider,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(publish);
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(dispatcher);

        _popup = popup;
        _viewModel = viewModel;
        _dispatcher = dispatcher;
        _accountManager = AccountManagerFactory.CreateDefault(timeProvider, publish, ShowMessage);
        _feedback = new AccountOperationFeedback(popup);
        _enrollmentFlow = new ProviderEnrollmentFlow(
            _accountManager,
            popup,
            _feedback.RunAsync,
            ShowMessage);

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
        var load = await _accountManager.LoadAsync(linked.Token).ConfigureAwait(true);
        if (load.IsReadOnly)
        {
            _viewModel.ShowQuotaUnavailable(
                "The saved account collection needs recovery. Quota monitoring is paused; no account was changed. Exit BaboJUPulse and follow the account recovery guide in the README.");
        }
        else if (load.Accounts.Count == 0)
        {
            _viewModel.ShowQuotaUnavailable("No accounts configured. Add an account to monitor provider quota.");
        }
    }

    internal async Task<bool> StopAsync()
    {
        var timedOut = await _accountManager.StopAsync().ConfigureAwait(false);
        _stopped = true;
        DisposeLifetime();
        return timedOut;
    }

    internal QuotaAccountState? GetCurrentState(QuotaAccountId accountId) =>
        _accountManager.GetCurrentState(accountId);

    internal bool IsEnabled(QuotaAccountId accountId) =>
        _accountManager.IsEnabled(accountId);

    internal void RequestPopupOpenRefresh()
    {
        if (_viewModel.AccountList.SelectedAccountId is { } selected)
        {
            _accountManager.TryRequestRefresh(new QuotaAccountId(selected), QuotaRefreshTrigger.PopupOpen);
        }
    }

    internal void ShowMessage(string message) =>
        _ = _dispatcher.InvokeAsync(() => _viewModel.ShowQuotaNotice(message));

    public void Dispose()
    {
        lock (_lifetimeGate)
        {
            if (!_lifetimeDisposed)
            {
                _lifetime.Cancel();
            }
        }

        _accountManager.Dispose();
        if (_stopped)
        {
            DisposeLifetime();
        }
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

    private async void OnAddAccountRequested(object? sender, EventArgs e)
    {
        IReadOnlyList<AccountProviderChoice> providers;
        try
        {
            providers = await _accountManager
                .GetAvailableProvidersAsync(_lifetime.Token)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (providers.Count == 0)
        {
            LocalAccountLoadResult load;
            try
            {
                load = await _accountManager.LoadAsync(_lifetime.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            ShowMessage(AccountManager.DescribeUnavailableProviders(load));
            return;
        }

        var dialog = new ProviderChooserDialog(providers)
        {
            Owner = _popup,
        };
        if (dialog.ShowDialog() != true || dialog.SelectedProvider is not { } provider)
        {
            return;
        }

        await _enrollmentFlow.EnrollAsync(provider.ProviderId, _lifetime.Token);
    }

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

    private void OnRefreshQuotaRequested(object? sender, EventArgs e)
    {
        if (SelectedAccount() is { } account)
        {
            _accountManager.TryRequestRefresh(account.AccountId, QuotaRefreshTrigger.Manual);
        }
    }

    private AccountListItemViewModel? SelectedAccount() => _viewModel.AccountList.SelectedAccount;
}
