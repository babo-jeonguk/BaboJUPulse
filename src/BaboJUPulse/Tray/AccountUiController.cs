using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Accounts;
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

    internal Task LoadAsync(CancellationToken cancellationToken) =>
        _accountManager.LoadAsync(cancellationToken);

    internal Task<bool> StopAsync() => _accountManager.StopAsync();

    internal void RequestPopupOpenRefresh() =>
        _accountManager.TryRequestRefresh(QuotaRefreshTrigger.PopupOpen);

    internal void ShowMessage(string message) =>
        _ = _dispatcher.InvokeAsync(() => _viewModel.Quota.ShowUnavailable(message));

    public void Dispose() => _accountManager.Dispose();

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

        var result = await _accountManager.EnrollAsync(
            new CodexEnrollmentInput(dialog.ExecutablePath, dialog.CodexHome, dialog.Alias),
            CancellationToken.None);
        ShowAccountResult(result);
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
        dialog.Prefill(configuration.ExecutablePath, configuration.CodexHome, configuration.Alias);
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ShowAccountResult(await _accountManager.RebindAsync(CancellationToken.None));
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

        ShowAccountResult(await _accountManager.UpdateAliasAsync(dialog.Alias, CancellationToken.None));
    }

    private async void OnDisableAccountRequested(object? sender, EventArgs e) =>
        ShowAccountResult(await _accountManager.DisableAsync(CancellationToken.None));

    private async void OnEnableAccountRequested(object? sender, EventArgs e) =>
        ShowAccountResult(await _accountManager.EnableAsync(CancellationToken.None));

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

        ShowAccountResult(await _accountManager.RemoveAsync(CancellationToken.None));
    }

    private void OnRefreshQuotaRequested(object? sender, EventArgs e) =>
        _accountManager.TryRequestRefresh(QuotaRefreshTrigger.Manual);

    private void ShowAccountResult(AccountOperationResult result)
    {
        if (result.IsSuccess)
        {
            return;
        }

        var message = result.IsStorageFailure
            ? "The local account configuration or protected binding key could not be updated."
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
