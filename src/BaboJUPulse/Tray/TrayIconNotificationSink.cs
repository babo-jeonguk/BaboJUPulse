using BaboJUPulse.Core.SharedDomain.Notifications;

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
