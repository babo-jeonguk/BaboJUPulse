using System.Windows;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray;

internal static class AccountRemovalPrompt
{
    internal static bool Confirm(
        PulsePromptHost promptHost,
        Window owner,
        AccountRemovalPresentation removal)
    {
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(removal);
        return promptHost.Confirm(
            owner,
            new PulsePromptMessage(
                "Remove account",
                removal.AccountName,
                PulsePromptTone.Caution)
            {
                Caption = removal.ProviderName,
                Effects =
                [
                    new PulsePromptEffect("Deleted", removal.DeletedText, IsDestructive: true),
                    new PulsePromptEffect("Kept", removal.KeptText, IsDestructive: false),
                ],
            },
            "Remove account");
    }
}
