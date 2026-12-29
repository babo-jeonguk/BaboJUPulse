using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Presentation.Settings;

/// <summary>What <see cref="SettingsCoordinator"/> needs from the application.</summary>
/// <param name="AccountList">The account list that shows the account order.</param>
/// <param name="ShowPreferencesNotice">Shows a notice about the display settings, or clears it with null.</param>
/// <param name="ShowQuotaNotice">Shows a notice about accounts that cannot be read.</param>
/// <param name="Sessions">The sessions that own loads, commits, and startup changes.</param>
/// <param name="LoadAccountSnapshot">Reads the configured accounts for the order list.</param>
/// <param name="CurrentExecutableFailureMessage">
/// Why this executable cannot be registered for startup, or null if it can.
/// </param>
/// <param name="NotificationPreferencesApplied">Receives loaded and saved notification preferences.</param>
/// <param name="ShowMessage">Shows a recovery message to the user.</param>
/// <param name="Windows">Shows the Settings window.</param>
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
