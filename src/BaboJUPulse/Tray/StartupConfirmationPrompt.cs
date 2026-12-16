using System.Windows;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal static class StartupConfirmationPrompt
{
    internal static bool Confirm(
        SettingsDialog? dialog,
        TrayPopup popup,
        StartupConfirmationRequest request)
    {
        ArgumentNullException.ThrowIfNull(popup);
        Window owner = popup;
        if (dialog is not null)
        {
            owner = dialog;
        }

        return MessageBox.Show(
            owner,
            StartupConfirmationMessages.For(request),
            "BaboJUPulse",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
