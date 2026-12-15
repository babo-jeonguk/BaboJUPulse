using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the secondary settings surfaces that are independent of Account detail: **Display
/// Preferences**, **Startup**, and notification preferences. It keeps all of them under the
/// same application-lifetime owner and exposes one completion so the owner is retained
/// until any surface's admitted work actually ends.
/// </summary>
internal sealed class TraySecondarySettingsHost : IDisposable
{
    private readonly TrayDisplayPreferencesHost _displayPreferences;
    private readonly TrayStartupRegistrationHost _startup;
    private readonly TrayNotificationPreferencesHost _notifications;

    internal TraySecondarySettingsHost(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        AccountManager accountManager,
        Action<string> showMessage,
        Action<NotificationPreferences> notificationPreferencesApplied,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(notificationPreferencesApplied);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _displayPreferences = new TrayDisplayPreferencesHost(
            popup,
            viewModel,
            accountManager,
            showMessage,
            attachDialogTheme);
        _notifications = new TrayNotificationPreferencesHost(
            popup,
            notificationPreferencesApplied,
            showMessage,
            attachDialogTheme);
        try
        {
            _startup = new TrayStartupRegistrationHost(popup, attachDialogTheme);
        }
        catch
        {
            _notifications.Dispose();
            _displayPreferences.Dispose();
            throw;
        }
    }

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        await _displayPreferences.LoadAsync(cancellationToken).ConfigureAwait(true);
        await _notifications.LoadAsync(cancellationToken).ConfigureAwait(true);
    }

    internal async Task<bool> StopAsync()
    {
        var startup = _startup.StopAsync();
        var displayPreferences = _displayPreferences.StopAsync();
        var notifications = _notifications.StopAsync();
        var startupTimedOut = await startup.ConfigureAwait(false);
        var displayPreferencesTimedOut = await displayPreferences.ConfigureAwait(false);
        var notificationsTimedOut = await notifications.ConfigureAwait(false);
        return startupTimedOut || displayPreferencesTimedOut || notificationsTimedOut;
    }

    internal Task Completion => Task.WhenAll(
        _startup.Completion,
        _displayPreferences.Completion,
        _notifications.Completion);

    public void Dispose()
    {
        _startup.Dispose();
        _displayPreferences.Dispose();
        _notifications.Dispose();
    }
}
