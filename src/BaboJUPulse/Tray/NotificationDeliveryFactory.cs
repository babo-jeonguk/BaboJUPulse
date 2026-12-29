using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Tray;

internal static class NotificationDeliveryFactory
{
    /// <param name="accounts">Null when the account collection could not be opened.</param>
    internal static NotificationDelivery Create(
        TrayIconHost trayIcon,
        TimeProvider timeProvider,
        ProviderCatalog providers,
        AccountUiController? accounts)
    {
        var sink = new TrayIconNotificationSink(trayIcon);
        return accounts?.AccountManager is { } manager
            ? new NotificationDelivery(sink, timeProvider, providers, () => manager.AccountIds, manager.TryReadQuotaState)
            : new NotificationDelivery(sink, timeProvider, providers, () => [], QuotaDisplayDelivery.NotReady);
    }
}
