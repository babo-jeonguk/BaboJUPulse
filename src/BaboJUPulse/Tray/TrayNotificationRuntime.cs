using BaboJUPulse.Core.Notifications;

namespace BaboJUPulse.Tray;

/// <summary>
/// Adapts the deterministic notification sink contract to the existing **Tray Icon**. A
/// rejected or unavailable submission is reported without changing policy or monitoring
/// state. The shell call is synchronous and runs on the tray dispatcher.
/// </summary>
internal sealed class TrayIconNotificationSink : INotificationSink
{
    private readonly TrayIconHost _trayIcon;

    internal TrayIconNotificationSink(TrayIconHost trayIcon)
    {
        ArgumentNullException.ThrowIfNull(trayIcon);
        _trayIcon = trayIcon;
    }

    public NotificationDeliveryResult Publish(NotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return _trayIcon.TryShowNotification(message)
            ? NotificationDeliveryResult.Delivered
            : NotificationDeliveryResult.Unavailable;
    }
}

/// <summary>
/// Owns the tray notification policy and delivery sink for one process. Settings changes
/// are applied immediately and clear prior condition state, so a new threshold or a newly
/// enabled category starts from a baseline instead of replaying a history. Stopping the
/// runtime suppresses any later observation from the UI dispatcher.
/// </summary>
internal sealed class TrayNotificationRuntime
{
    private readonly NotificationPolicy _policy;
    private readonly NotificationOrchestrator _orchestrator;
    private readonly object _gate = new();
    private bool _stopped;

    internal TrayNotificationRuntime(
        TrayIconHost trayIcon,
        NotificationPreferences initialPreferences,
        NotificationPolicyOptions? options = null,
        Func<NotificationSnapshot>? currentSnapshotProvider = null)
    {
        ArgumentNullException.ThrowIfNull(trayIcon);
        ArgumentNullException.ThrowIfNull(initialPreferences);

        var effectiveOptions = options ?? NotificationPolicyOptions.Default;
        _policy = new NotificationPolicy(initialPreferences, effectiveOptions);
        _orchestrator = new NotificationOrchestrator(
            _policy,
            new TrayIconNotificationSink(trayIcon),
            effectiveOptions,
            currentSnapshotProvider);
    }

    public void Observe(NotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _ = _orchestrator.Evaluate(snapshot);
        }
    }

    internal void ApplyPreferences(NotificationPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _policy.ApplyPreferences(preferences);
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            _orchestrator.Stop();
        }
    }
}
