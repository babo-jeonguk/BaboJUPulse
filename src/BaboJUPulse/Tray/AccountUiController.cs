using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Hosts the account dialogs and user intent for the tray popup. It forwards operations
/// to the account manager and never starts a provider or interprets a provider payload.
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

    internal static AccountUiController? TryCreate(
        TimeProvider timeProvider,
        Action<QuotaAccountState?, bool> publish,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Dispatcher dispatcher)
    {
        try
        {
            return new AccountUiController(timeProvider, publish, popup, viewModel, dispatcher);
        }
        catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            ArgumentException or
            Win32Exception)
        {
            return null;
        }
    }

    internal AccountUiController(
        TimeProvider timeProvider,
        Action<QuotaAccountState?, bool> publish,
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

    internal bool IsEnabled => _accountManager.IsEnabled;

    internal QuotaAccountState? GetCurrentState() => _accountManager.GetCurrentState();

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        await _accountManager.LoadAsync(linked.Token);
    }

    internal async Task<bool> StopAsync()
    {
        var timedOut = await _accountManager.StopAsync();
        _stopped = true;
        DisposeLifetime();
        return timedOut;
    }

    internal void RequestPopupOpenRefresh() =>
        _accountManager.TryRequestRefresh(QuotaRefreshTrigger.PopupOpen);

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
        var dialog = new ProviderChooserDialog(_accountManager.Providers)
        {
            Owner = _popup,
        };
        if (dialog.ShowDialog() != true || dialog.SelectedProvider is not { } provider)
        {
            return;
        }

        await _enrollmentFlow.EnrollAsync(provider.ProviderId, _lifetime.Token);
    }

    private async void OnRebindAccountRequested(object? sender, EventArgs e) =>
        await _enrollmentFlow.RebindAsync(_lifetime.Token);

    private async void OnReplaceKeyRequested(object? sender, EventArgs e) =>
        await _enrollmentFlow.ReplaceKeyAsync(_lifetime.Token);

    private async void OnRenameAccountRequested(object? sender, EventArgs e)
    {
        if (_accountManager.GetCurrentState()?.Account is not { } account)
        {
            return;
        }

        var dialog = new AccountAliasDialog(account.Alias)
        {
            Owner = _popup,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await _feedback.RunAsync(() => _accountManager.UpdateAliasAsync(dialog.Alias, _lifetime.Token));
    }

    private async void OnDisableAccountRequested(object? sender, EventArgs e) =>
        await _feedback.RunAsync(() => _accountManager.DisableAsync(_lifetime.Token));

    private async void OnEnableAccountRequested(object? sender, EventArgs e) =>
        await _feedback.RunAsync(() => _accountManager.EnableAsync(_lifetime.Token));

    private async void OnRemoveAccountRequested(object? sender, EventArgs e)
    {
        if (System.Windows.MessageBox.Show(
            _popup,
            "Remove this account from BaboJUPulse? The local configuration, protected credentials, and any owned local capture files are deleted. Provider-side access is unchanged; revoke a user-supplied key in the provider Console when you no longer need it. If you installed a Claude Code or Antigravity forwarding command, remove it from your own statusLine settings; BaboJUPulse never edits or restores provider settings.",
            "BaboJUPulse",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        await _feedback.RunAsync(() => _accountManager.RemoveAsync(_lifetime.Token));
    }

    private void OnRefreshQuotaRequested(object? sender, EventArgs e) =>
        _accountManager.TryRequestRefresh(QuotaRefreshTrigger.Manual);

}
