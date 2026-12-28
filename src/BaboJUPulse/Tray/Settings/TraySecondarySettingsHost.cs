using System.Windows;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.Startup;
using BaboJUPulse.Infrastructure;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

/// <summary>
/// Owns the unified Settings session lifecycle for the tray tree. It is the single
/// subscriber to the popup's Settings entry event and retains operation completion so
/// the application-lifetime owner is kept until admitted work actually ends.
/// </summary>
internal sealed class TraySecondarySettingsHost : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TrayPopup _popup;
    private readonly SettingsSessionOwnership _sessionOwner;
    private readonly SettingsCoordinator _coordinator;
    private readonly PulsePromptHost _promptHost;
    private readonly object _stopGate = new();
    private Task<bool>? _stopTask;
    private volatile bool _stopping;
    private bool _disposed;

    internal TraySecondarySettingsHost(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        AccountManager accountManager,
        Action<string> showMessage,
        Action<NotificationPreferences> notificationPreferencesApplied,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(notificationPreferencesApplied);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _popup = popup;
        _sessionOwner = CreateSessionOwner();
        _promptHost = CreatePromptHost(popup, viewModel, attachDialogTheme);
        var context = new SettingsCoordinatorContext(
            viewModel,
            _sessionOwner.Sessions,
            cancellationToken => AccountOrderSnapshotFactory.ReadAsync(accountManager, cancellationToken),
            _sessionOwner.CurrentExecutableFailureMessage,
            notificationPreferencesApplied,
            showMessage,
            new SettingsDialogHost(popup, attachDialogTheme, _promptHost));
        try
        {
            _coordinator = new SettingsCoordinator(context);
        }
        catch
        {
            _sessionOwner.Dispose();
            throw;
        }

        popup.SettingsRequested += OnSettingsRequested;
    }

    private static SettingsSessionOwnership CreateSessionOwner() =>
        new(
            new StartupRegistrationStore(
                new WindowsStartupRegistrationRegistry(),
                WindowsStartupRegistrationRegistry.ValueName),
            StartupRegistrationCommand.Create(Environment.ProcessPath));

    private PulsePromptHost CreatePromptHost(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Action<Window> attachDialogTheme) =>
        new(
            popup.Dispatcher,
            attachDialogTheme,
            () => _stopping,
            (message, severity) => _ = popup.Dispatcher.InvokeAsync(
                () => viewModel.ShowFeedbackNotice(message, severity)));

    internal Task LoadAsync(CancellationToken cancellationToken) =>
        _coordinator.LoadAsync(cancellationToken);

    internal Task<bool> StopAsync()
    {
        _stopping = true;
        _promptHost.Stop();
        lock (_stopGate)
        {
            _stopTask ??= StopCoreAsync();
            return _stopTask;
        }
    }

    internal PulsePromptHost PromptHost => _promptHost;

    internal Task Completion => Task.WhenAll(
        _sessionOwner.Completion,
        _coordinator.Completion);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stopping = true;
        _promptHost.Stop();
        Unsubscribe();
        _sessionOwner.Sessions.StopAdmission();
        _coordinator.Dispose();
        _sessionOwner.Dispose();
    }

    private async Task<bool> StopCoreAsync()
    {
        Unsubscribe();
        var sessions = _sessionOwner.StopAsync();
        var coordinator = _coordinator.StopAsync(ShutdownGrace);
        var sessionsTimedOut = await sessions.ConfigureAwait(false);
        var coordinatorTimedOut = await coordinator.ConfigureAwait(false);
        return sessionsTimedOut || coordinatorTimedOut;
    }

    private void Unsubscribe()
    {
        _popup.SettingsRequested -= OnSettingsRequested;
    }

    private async void OnSettingsRequested(object? sender, EventArgs e)
    {
        try
        {
            await _coordinator.OpenSettingsAsync(_coordinator.LifetimeToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
