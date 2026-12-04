using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the display-preference coordinator and the settings event for the tray surface.
/// It exists only after the application-lifetime account-collection owner is held, so no
/// preference write can occur without that owner.
/// </summary>
internal sealed class TrayDisplayPreferencesHost : IDisposable
{
    private readonly DisplayPreferencesCoordinator _coordinator;
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private bool _disposed;

    internal TrayDisplayPreferencesHost(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        AccountManager accountManager,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(showMessage);

        _popup = popup;
        _viewModel = viewModel;
        _coordinator = new DisplayPreferencesCoordinator(
            popup,
            viewModel,
            accountManager.LoadAccountOrderSnapshotAsync,
            showMessage);
        _popup.SettingsRequested += OnSettingsRequested;
    }

    internal Task LoadAsync(CancellationToken cancellationToken) =>
        _coordinator.LoadAsync(cancellationToken);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _popup.SettingsRequested -= OnSettingsRequested;
    }

    private async void OnSettingsRequested(object? sender, EventArgs e)
    {
        try
        {
            await _coordinator.OpenSettingsAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
