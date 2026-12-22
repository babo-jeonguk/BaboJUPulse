using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Composes the account manager, secondary settings surfaces, and tray account controller.
/// The application-lifetime collection owner is acquired before the tray or metric host is
/// exposed, so a confirmed second instance exits without creating a duplicate monitoring
/// host. The controller itself remains a user-intent router.
/// </summary>
internal static class AccountUiControllerFactory
{
    internal static AccountUiController? TryCreate(
        TimeProvider timeProvider,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Action<NotificationPreferences> notificationPreferencesApplied,
        Action<Window> attachDialogTheme,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Dispatcher dispatcher,
        out string failureMessage,
        out bool alreadyRunning)
    {
        alreadyRunning = false;
        try
        {
            var controller = CreateController(
                timeProvider,
                publish,
                notificationPreferencesApplied,
                attachDialogTheme,
                popup,
                viewModel,
                dispatcher,
                out var creationFailure);
            failureMessage = creationFailure;
            return controller;
        }
        catch (AccountCollectionContentionException exception)
        {
            alreadyRunning = true;
            failureMessage = exception.Message;
            return null;
        }
        catch (AccountCollectionAccessException exception)
        {
            failureMessage = exception.Message;
            return null;
        }
        catch (Exception exception) when (IsExpectedStartupFailure(exception))
        {
            failureMessage = "Quota monitoring is unavailable on this system.";
            return null;
        }
    }

    private static AccountUiController CreateController(
        TimeProvider timeProvider,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Action<NotificationPreferences> notificationPreferencesApplied,
        Action<Window> attachDialogTheme,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Dispatcher dispatcher,
        out string failureMessage)
    {
        AccountCollectionOwner? ownership = null;
        AccountManager? accountManager = null;
        TraySecondarySettingsHost? secondarySettings = null;
        try
        {
            void ShowMessage(string message) =>
                _ = dispatcher.InvokeAsync(() => viewModel.ShowQuotaNotice(message));

            ownership = AccountManagerFactory.AcquireOwnership();
            accountManager = AccountManagerFactory.CreateDefault(
                timeProvider,
                ownership,
                publish,
                ShowMessage);
            ownership = null;
            secondarySettings = new TraySecondarySettingsHost(
                popup,
                viewModel,
                accountManager,
                ShowMessage,
                notificationPreferencesApplied,
                attachDialogTheme);
            var controller = new AccountUiController(
                accountManager,
                secondarySettings,
                attachDialogTheme,
                popup,
                viewModel,
                dispatcher);
            accountManager = null;
            secondarySettings = null;
            failureMessage = string.Empty;
            return controller;
        }
        finally
        {
            secondarySettings?.Dispose();
            accountManager?.Dispose();
            ownership?.Dispose();
        }
    }

    private static bool IsExpectedStartupFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            ArgumentException or
            Win32Exception;
}
