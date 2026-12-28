using System.Windows;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse.Tray.Enrollment;

internal static class EnrollmentDialogMessages
{
    internal static bool ConfirmReplaceKey(PulsePromptHost promptHost, Window owner)
    {
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(owner);
        return promptHost.Confirm(
            owner,
            new PulsePromptMessage(
                "Replace key",
                "Replace this key? BaboJUPulse removes the current account, its protected key, and its saved observations, then asks for a new key and creates a new local account. To revoke the old provider-side key, delete or revoke it in OpenCode Console; BaboJUPulse never performs that action.",
                PulsePromptTone.Caution),
            "Replace key");
    }
}
