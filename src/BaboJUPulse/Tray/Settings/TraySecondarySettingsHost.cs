using System.Windows;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.Startup;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

/// <summary>
/// Owns the unified Settings session lifecycle for the tray tree. It opens Settings for
/// the tray controller and retains operation completion so the application-lifetime
/// owner is kept until admitted work actually ends.
/// </summary>
internal sealed class TraySecondarySettingsHost : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly SettingsSessionOwnership _sessionOwner;
    private readonly SettingsCoordinator _coordinator;
    private readonly PulsePromptHost _promptHost;
    private readonly object _stopGate = new();
    private Task<bool>? _stopTask;
    private volatile bool _stopping;
    private bool _disposed;

    internal TraySecondarySettingsHost(
        Window popup,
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

        _sessionOwner = CreateSessionOwner();
        _promptHost = CreatePromptHost(popup, viewModel, attachDialogTheme);
        var context = new SettingsCoordinatorContext(
            viewModel.AccountList,
            viewModel.ShowPreferencesNotice,
            viewModel.ShowQuotaNotice,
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
    }

    private static SettingsSessionOwnership CreateSessionOwner() =>
        new(
            new StartupRegistrationStore(
                new WindowsStartupRegistrationRegistry(),
                WindowsStartupRegistrationRegistry.ValueName),
            StartupRegistrationCommand.Create(Environment.ProcessPath));

    private PulsePromptHost CreatePromptHost(
        Window popup,
        TrayPopupViewModel viewModel,
        Action<Window> attachDialogTheme) =>
        new(
            popup.Dispatcher,
            attachDialogTheme,
            () => _stopping,
            (message, severity) => _ = popup.Dispatcher.InvokeAsync(
                () => viewModel.ShowFeedbackNotice(message, severity)),
            popup);

    internal Task LoadAsync(CancellationToken cancellationToken) =>
        _coordinator.LoadAsync(cancellationToken);

    internal async Task OpenSettingsAsync()
    {
        try
        {
            await _coordinator.OpenSettingsAsync(_coordinator.LifetimeToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }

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
        _sessionOwner.Sessions.StopAdmission();
        _coordinator.Dispose();
        _sessionOwner.Dispose();
    }

    private async Task<bool> StopCoreAsync()
    {
        var sessions = _sessionOwner.StopAsync();
        var coordinator = _coordinator.StopAsync(ShutdownGrace);
        var sessionsTimedOut = await sessions.ConfigureAwait(false);
        var coordinatorTimedOut = await coordinator.ConfigureAwait(false);
        return sessionsTimedOut || coordinatorTimedOut;
    }
}
