using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;
using BaboJUPulse.Core.SharedDomain.Startup;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>
/// The display, notification, and startup sessions one Settings window needs together.
/// A window turn runs only after all three admit it, and every admission it took is
/// released when the turn ends in any way. Loads, commits, and sequential Apply stay with
/// the individual sessions; their operation hosts own real completion.
/// </summary>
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
    /// A checkpoint for work that is already admitted. It does not promise that a later
    /// stop will not arrive.
    /// </summary>
    public bool CanContinue(bool isStopping, CancellationToken cancellationToken) =>
        !isStopping &&
        !cancellationToken.IsCancellationRequested &&
        Display.IsAccepting &&
        Notifications.IsAccepting &&
        Startup.IsAccepting;

    /// <summary>
    /// Runs one window turn when every session admits it. A refusal, stop, or cancellation
    /// before admission completes without running the turn. The returned task covers the
    /// whole turn, and continuations stay on the caller's context.
    /// </summary>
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

    /// <summary>
    /// Refuses later turns on all three sessions. An admitted turn keeps its admissions
    /// until it ends.
    /// </summary>
    public void StopAdmission()
    {
        Display.Stop();
        Notifications.Stop();
        Startup.Stop();
    }
}
