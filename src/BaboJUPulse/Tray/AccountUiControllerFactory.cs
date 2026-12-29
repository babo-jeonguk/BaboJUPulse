using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.Notifications;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.Tray.AccountComposition;
using BaboJUPulse.Tray.Settings;

namespace BaboJUPulse.Tray;

internal static class AccountUiControllerFactory
{
    internal static ProviderCatalog CreateProviderCatalog() =>
        new(
            [
                CodexDescription.Value,
                ClaudeCodeDescription.Value,
                OpenCodeGoDescription.Value,
                AntigravityDescription.Value,
            ]);

    internal static AccountUiController? TryCreate(
        TimeProvider timeProvider,
        ProviderCatalog providers,
        Action<QuotaAccountId> quotaChanged,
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
                providers,
                quotaChanged,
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
        ProviderCatalog providers,
        Action<QuotaAccountId> quotaChanged,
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
                providers,
                ownership,
                (accountId, _, _) => quotaChanged(accountId),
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
