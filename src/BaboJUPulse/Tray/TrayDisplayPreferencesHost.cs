using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the display-preference operation host, coordinator, and settings event for the
/// tray surface. It exists only after the application-lifetime account-collection owner is
/// held, so no preference write can occur without that owner. Shutdown stops settings
/// admission and exposes <see cref="Completion"/> so the owner can be retained until any
/// admitted preference work ends.
/// </summary>
internal sealed class TrayDisplayPreferencesHost : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly DisplayPreferencesOperationHost _operations = new();
    private readonly DisplayPreferencesCoordinator _coordinator;
    private readonly CancellationToken _lifetimeToken;
    private readonly TrayPopup _popup;
    private int _stopRequested;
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
        _lifetimeToken = _operations.LifetimeToken;
        _coordinator = new DisplayPreferencesCoordinator(
            popup,
            viewModel,
            accountManager.LoadAccountOrderSnapshotAsync,
            showMessage,
            _operations,
            _lifetimeToken);
        _popup.SettingsRequested += OnSettingsRequested;
    }

    internal Task LoadAsync(CancellationToken cancellationToken) =>
        _coordinator.LoadAsync(cancellationToken);

    internal Task<bool> StopAsync()
    {
        if (Interlocked.Exchange(ref _stopRequested, 1) == 0)
        {
            _popup.SettingsRequested -= OnSettingsRequested;
            _coordinator.Stop();
        }

        return _operations.StopAsync(ShutdownGrace);
    }

    internal Task Completion => _operations.Completion;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _popup.SettingsRequested -= OnSettingsRequested;
        _coordinator.Stop();
        _operations.Dispose();
    }

    private async void OnSettingsRequested(object? sender, EventArgs e)
    {
        try
        {
            await _coordinator.OpenSettingsAsync(_lifetimeToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
