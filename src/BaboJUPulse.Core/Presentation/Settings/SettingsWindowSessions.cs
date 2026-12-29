using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

public sealed class SettingsWindowSessions
{
    public SettingsWindowSessions(
        DisplayPreferencesSessionController display,
        NotificationPreferencesSession notifications,
        StartupRegistrationSession startup)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(startup);

        Display = display;
        Notifications = notifications;
        Startup = startup;
    }

    public DisplayPreferencesSessionController Display { get; }

    public NotificationPreferencesSession Notifications { get; }

    public StartupRegistrationSession Startup { get; }

    /// <summary>
    /// For work that is already admitted. A stop can still arrive right after this returns.
    /// </summary>
    public bool CanContinue(bool isStopping, CancellationToken cancellationToken) =>
        !isStopping &&
        !cancellationToken.IsCancellationRequested &&
        Display.IsAccepting &&
        Notifications.IsAccepting &&
        Startup.IsAccepting;

    /// <summary>A refusal completes without running the turn. The task covers the whole turn.</summary>
    public async Task RunIfAdmittedAsync(
        Func<bool> isStopping,
        Func<CancellationToken, Task> run,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(isStopping);
        ArgumentNullException.ThrowIfNull(run);

        bool MayProceed() => CanContinue(isStopping(), cancellationToken);

        if (!MayProceed() ||
            !await Display.TryBeginSettingsAsync(cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            if (!MayProceed() ||
                !await Notifications.TryBeginSettingsAsync(cancellationToken).ConfigureAwait(true))
            {
                return;
            }

            try
            {
                if (!MayProceed() || !Startup.TryBeginSettings())
                {
                    return;
                }

                try
                {
                    await run(cancellationToken).ConfigureAwait(true);
                }
                finally
                {
                    Startup.EndSettings();
                }
            }
            finally
            {
                Notifications.EndSettings();
            }
        }
        finally
        {
            Display.EndSettings();
        }
    }

    public void StopAdmission()
    {
        Display.Stop();
        Notifications.Stop();
        Startup.Stop();
    }
}
