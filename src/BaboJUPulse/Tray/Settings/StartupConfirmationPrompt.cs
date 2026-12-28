using System.Windows;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Settings;

internal static class StartupConfirmationPrompt
{
    internal static bool Confirm(
        PulsePromptHost promptHost,
        SettingsDialog? dialog,
        TrayPopup popup,
        StartupConfirmationRequest request)
    {
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(popup);
        Window owner = popup;
        if (dialog is not null)
        {
            owner = dialog;
        }

        return promptHost.Confirm(
            owner,
            new PulsePromptMessage(
                "Startup registration",
                StartupConfirmationMessages.For(request),
                PulsePromptTone.Caution),
            "Yes",
            "No");
    }
}
