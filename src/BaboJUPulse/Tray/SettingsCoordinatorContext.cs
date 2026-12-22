using System.Windows;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Tray;

internal sealed record SettingsCoordinatorContext(
    TrayPopup Popup,
    TrayPopupViewModel ViewModel,
    DisplayPreferencesSessionController DisplaySession,
    NotificationPreferencesSession NotificationSession,
    StartupRegistrationSession StartupSession,
    Func<CancellationToken, Task<AccountOrderSnapshot>> LoadAccountSnapshot,
    string? CurrentExecutableFailureMessage,
    Action<NotificationPreferences> NotificationPreferencesApplied,
    Action<string> ShowMessage,
    Action<Window> AttachDialogTheme,
    PulsePromptHost PromptHost)
{
    internal bool ConfirmStartupChange(
        SettingsDialog? dialog,
        TrayPopup popup,
        StartupConfirmationRequest request) =>
        StartupConfirmationPrompt.Confirm(
            PromptHost,
            dialog,
            popup,
            request);
}
