using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// Creates the tray account controller without turning a local startup failure into an
/// inaccessible background process. The controller itself owns only account behavior.
/// </summary>
internal static class AccountUiControllerFactory
{
    internal static AccountUiController? TryCreate(
        TimeProvider timeProvider,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Dispatcher dispatcher,
        out string failureMessage)
    {
        try
        {
            var controller = new AccountUiController(
                timeProvider,
                publish,
                popup,
                viewModel,
                dispatcher);
            failureMessage = string.Empty;
            return controller;
        }
        catch (AccountCollectionOwnershipException exception)
        {
            failureMessage = exception.Message;
            return null;
        }
        catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            ArgumentException or
            Win32Exception)
        {
            failureMessage = "Quota monitoring is unavailable on this system.";
            return null;
        }
    }
}
