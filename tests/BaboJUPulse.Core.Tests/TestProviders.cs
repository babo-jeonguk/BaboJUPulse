using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// The four real descriptions, in the order that the application uses, and the modules
/// that tests build with them.
/// </summary>
internal static class TestProviders
{
    internal static ProviderCatalog Catalog { get; } = new(
        [
            CodexDescription.Value,
            ClaudeCodeDescription.Value,
            OpenCodeGoDescription.Value,
            AntigravityDescription.Value,
        ]);

    internal static AccountListItemViewModel Row(QuotaAccountId accountId, TimeProvider? timeProvider = null) =>
        new(accountId, Catalog, timeProvider);

    internal static AccountListItemViewModel Row(QuotaAccountId accountId, DateTimeOffset now) =>
        Row(accountId, new ManualTimeProvider(now));

    internal static AccountListViewModel List(TimeProvider? timeProvider = null) => new(Catalog, timeProvider);

    internal static AccountListViewModel List(DateTimeOffset now) => List(new ManualTimeProvider(now));

    internal static TrayPopupViewModel Popup(
        TimeProvider timeProvider,
        TimeSpan freshnessExpiry,
        TimeSpan? gpuFreshnessExpiry = null) =>
        new(timeProvider, Catalog, freshnessExpiry, gpuFreshnessExpiry);

    internal static NotificationPolicy Policy(
        NotificationPreferences preferences,
        NotificationPolicyOptions? options = null) =>
        new(preferences, Catalog, options);

    internal static NotificationDelivery Delivery(
        INotificationSink sink,
        TimeProvider timeProvider,
        Func<IReadOnlyList<QuotaAccountId>> accountIds,
        TryReadQuotaState tryReadQuota) =>
        new(sink, timeProvider, Catalog, accountIds, tryReadQuota);

    internal static AccountEnrollmentReservations Reservations() => new(Catalog);
}
