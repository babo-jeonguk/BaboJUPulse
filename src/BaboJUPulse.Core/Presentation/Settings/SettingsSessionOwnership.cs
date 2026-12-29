using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// Owns the unified Settings preference and startup operation hosts together with their
/// sessions. Shutdown stops admission, starts every bounded host stop before awaiting,
/// and exposes actual completion so the application owner is not released early.
/// </summary>
public sealed class SettingsSessionOwnership : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TimeSpan _shutdownGrace;
    private readonly DisplayPreferencesOperationHost _displayOperations;
    private readonly NotificationPreferencesOperationHost _notificationOperations;
    private readonly StartupRegistrationOperationHost _startupOperations;

    /// <param name="startupStore">Where the startup registration is stored.</param>
    /// <param name="currentCommand">The registration of the running executable.</param>
    public SettingsSessionOwnership(
        IStartupRegistrationStore startupStore,
        StartupRegistrationCommandResult currentCommand)
        : this(
            startupStore,
            currentCommand,
            new DisplayPreferencesStore(),
            new NotificationPreferencesStore())
    {
    }

    internal SettingsSessionOwnership(
        IStartupRegistrationStore startupStore,
        StartupRegistrationCommandResult currentCommand,
        DisplayPreferencesStore displayStore,
        NotificationPreferencesStore notificationStore,
        TimeSpan? shutdownGrace = null)
    {
        ArgumentNullException.ThrowIfNull(startupStore);
        ArgumentNullException.ThrowIfNull(currentCommand);

        _shutdownGrace = shutdownGrace ?? ShutdownGrace;
        _displayOperations = new DisplayPreferencesOperationHost(displayStore);
        _notificationOperations = new NotificationPreferencesOperationHost(notificationStore);
        CurrentExecutableFailureMessage = currentCommand.Command is null
            ? StartupRegistrationMessages.DescribeCommandFailure(currentCommand.Failure)
            : null;
        _startupOperations = new StartupRegistrationOperationHost(startupStore, currentCommand);
        Sessions = new SettingsWindowSessions(
            new DisplayPreferencesSessionController(_displayOperations),
            new NotificationPreferencesSession(_notificationOperations),
            new StartupRegistrationSession(_startupOperations));
    }

    public SettingsWindowSessions Sessions { get; }

    /// <summary>Why this executable cannot be registered for startup, or null if it can.</summary>
    public string? CurrentExecutableFailureMessage { get; }

    /// <summary>Completes after a stop, once the work of all three hosts has ended.</summary>
    public Task Completion => Task.WhenAll(
        _startupOperations.Completion,
        _displayOperations.Completion,
        _notificationOperations.Completion);

    /// <summary>Returns true if a host did not end its work within the grace period.</summary>
    public async Task<bool> StopAsync()
    {
        Sessions.StopAdmission();
        var display = _displayOperations.StopAsync(_shutdownGrace);
        var notification = _notificationOperations.StopAsync(_shutdownGrace);
        var startup = _startupOperations.StopAsync(_shutdownGrace);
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
