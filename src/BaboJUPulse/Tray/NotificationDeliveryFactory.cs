using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Connects alert delivery to the tray icon and to the Accounts whose quota states it reads.
/// </summary>
internal static class NotificationDeliveryFactory
{
    /// <param name="accounts">Null when the account collection could not be opened.</param>
    internal static NotificationDelivery Create(
        TrayIconHost trayIcon,
        TimeProvider timeProvider,
        AccountUiController? accounts)
    {
        var sink = new TrayIconNotificationSink(trayIcon);
        return accounts?.AccountManager is { } manager
            ? new NotificationDelivery(sink, timeProvider, () => manager.AccountIds, manager.TryReadQuotaState)
            : new NotificationDelivery(sink, timeProvider, () => [], QuotaDisplayDelivery.NotReady);
    }
}
