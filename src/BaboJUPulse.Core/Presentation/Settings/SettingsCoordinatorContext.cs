using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <param name="ShowPreferencesNotice">Null clears the notice.</param>
/// <param name="CurrentExecutableFailureMessage">Null when this executable can be registered for startup.</param>
public sealed record SettingsCoordinatorContext(
    AccountListViewModel AccountList,
    Action<string?> ShowPreferencesNotice,
    Action<string> ShowQuotaNotice,
    SettingsWindowSessions Sessions,
    Func<CancellationToken, Task<AccountOrderSnapshot>> LoadAccountSnapshot,
    string? CurrentExecutableFailureMessage,
    Action<NotificationPreferences> NotificationPreferencesApplied,
    Action<string> ShowMessage,
    ISettingsWindowHost Windows);
