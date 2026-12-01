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
        _accountManager = AccountManager.CreateDefault(timeProvider, publish, ShowMessage);

        _popup.AddAccountRequested += OnAddAccountRequested;
        _popup.RefreshQuotaRequested += OnRefreshQuotaRequested;
        _popup.DisableAccountRequested += OnDisableAccountRequested;
        _popup.EnableAccountRequested += OnEnableAccountRequested;
        _popup.RebindAccountRequested += OnRebindAccountRequested;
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
        var dialog = new CodexAccountDialog(isRebind: false)
        {
            Owner = _popup,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await RunAccountOperationAsync(() => _accountManager.EnrollAsync(
            CodexAccountEnrollmentRequests.Create(
                dialog.ExecutablePath,
                dialog.CodexHome,
                dialog.Alias,
                consentGranted: true),
            _lifetime.Token));
    }

    private async void OnRebindAccountRequested(object? sender, EventArgs e)
    {
        if (_accountManager.Configuration is not { } configuration)
        {
            return;
        }

        var dialog = new CodexAccountDialog(isRebind: true)
        {
            Owner = _popup,
        };
        dialog.Prefill(
            CodexAccountEnrollmentRequests.GetExecutablePath(configuration) ?? string.Empty,
            CodexAccountEnrollmentRequests.GetCodexHome(configuration),
            configuration.Alias);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await RunAccountOperationAsync(() => _accountManager.RebindAsync(
            CodexAccountEnrollmentRequests.FromConfiguration(configuration),
            _lifetime.Token));
    }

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

        await RunAccountOperationAsync(() => _accountManager.UpdateAliasAsync(dialog.Alias, _lifetime.Token));
    }

    private async void OnDisableAccountRequested(object? sender, EventArgs e) =>
        await RunAccountOperationAsync(() => _accountManager.DisableAsync(_lifetime.Token));

    private async void OnEnableAccountRequested(object? sender, EventArgs e) =>
        await RunAccountOperationAsync(() => _accountManager.EnableAsync(_lifetime.Token));

    private async void OnRemoveAccountRequested(object? sender, EventArgs e)
    {
        if (System.Windows.MessageBox.Show(
            _popup,
            "Remove this Codex account from BaboJUPulse? The local configuration and protected binding key are deleted. Codex sign-in is unchanged.",
            "BaboJUPulse",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunAccountOperationAsync(() => _accountManager.RemoveAsync(_lifetime.Token));
    }

    private void OnRefreshQuotaRequested(object? sender, EventArgs e) =>
        _accountManager.TryRequestRefresh(QuotaRefreshTrigger.Manual);

    private async Task RunAccountOperationAsync(Func<Task<AccountOperationResult>> operation)
    {
        try
        {
            ShowAccountResult(await operation());
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            ShowAccountResult(AccountOperationResult.StorageFailure);
        }
    }

    private void ShowAccountResult(AccountOperationResult result)
    {
        if (result.IsSuccess)
        {
            return;
        }

        if (result.IsDeferredActivation)
        {
            System.Windows.MessageBox.Show(
                _popup,
                "The previous quota read is still finishing. Quota monitoring was not started; try again after it completes.",
                "BaboJUPulse",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var message = result.IsStorageFailure
            ? "The local account configuration or protected binding key could not be updated."
            : result.IsLocalBindingFailure
                ? "The local account binding is missing. Rebind or remove the account."
                : DescribeQuotaFailure(result.Failure);
        System.Windows.MessageBox.Show(
            _popup,
            message,
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private static string DescribeQuotaFailure(QuotaReadFailure? failure) => failure?.Kind switch
    {
        QuotaFailureKind.AuthRequired => "Codex is signed out. Sign in with the Codex CLI, then try again.",
        QuotaFailureKind.PermissionDenied => "Codex denied quota access for this account.",
        QuotaFailureKind.Unsupported => "This Codex login does not expose a ChatGPT subscription quota.",
        QuotaFailureKind.Transient => "The Codex app server did not respond. Try again later.",
        QuotaFailureKind.Malformed => "The Codex app server returned an unsupported response. Check the installed version.",
        QuotaFailureKind.AccountMismatch => "The active Codex account does not match this account. Rebind or remove it.",
        _ => "The account operation could not be completed.",
    };
}
