using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Startup;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the unified Settings preference and startup operation hosts together with their
/// sessions. Shutdown stops admission, starts every bounded host stop before awaiting,
/// and exposes actual completion so the application owner is not released early.
/// </summary>
internal sealed class SettingsSessionOwnership : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly DisplayPreferencesOperationHost _displayOperations;
    private readonly NotificationPreferencesOperationHost _notificationOperations;
    private readonly StartupRegistrationOperationHost _startupOperations;

    internal SettingsSessionOwnership()
    {
        _displayOperations = new DisplayPreferencesOperationHost();
        DisplaySession = new DisplayPreferencesSessionController(_displayOperations);
        _notificationOperations = new NotificationPreferencesOperationHost();
        NotificationSession = new NotificationPreferencesSession(_notificationOperations);
        var currentCommand = StartupRegistrationCommand.Create(Environment.ProcessPath);
        CurrentExecutableFailureMessage = currentCommand.Command is null
            ? StartupRegistrationMessages.DescribeCommandFailure(currentCommand.Failure)
            : null;
        _startupOperations = new StartupRegistrationOperationHost(
            new StartupRegistrationStore(
                new WindowsStartupRegistrationRegistry(),
                WindowsStartupRegistrationRegistry.ValueName),
            currentCommand);
        StartupSession = new StartupRegistrationSession(_startupOperations);
    }

    internal DisplayPreferencesSessionController DisplaySession { get; }

    internal NotificationPreferencesSession NotificationSession { get; }

    internal StartupRegistrationSession StartupSession { get; }

    internal string? CurrentExecutableFailureMessage { get; }

    internal Task Completion => Task.WhenAll(
        _startupOperations.Completion,
        _displayOperations.Completion,
        _notificationOperations.Completion);

    internal void StopAdmission()
    {
        DisplaySession.Stop();
        NotificationSession.Stop();
        StartupSession.Stop();
    }

    internal async Task<bool> StopAsync()
    {
        StopAdmission();
        var display = _displayOperations.StopAsync(ShutdownGrace);
        var notification = _notificationOperations.StopAsync(ShutdownGrace);
        var startup = _startupOperations.StopAsync(ShutdownGrace);
        var displayTimedOut = await display.ConfigureAwait(false);
        var notificationTimedOut = await notification.ConfigureAwait(false);
        var startupTimedOut = await startup.ConfigureAwait(false);
        return displayTimedOut || notificationTimedOut || startupTimedOut;
    }

    public void Dispose()
    {
        _startupOperations.Dispose();
        _displayOperations.Dispose();
        _notificationOperations.Dispose();
    }
}
