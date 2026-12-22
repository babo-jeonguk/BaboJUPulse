using System.Windows;

namespace BaboJUPulse.Tray;

/// <summary>
/// The explicit local-effects confirmation for removing one **Account**. It is separate
/// from the controller so the controller does not own message-box policy.
/// </summary>
internal static class AccountRemovalPrompt
{
    internal static bool Confirm(PulsePromptHost promptHost, Window owner)
    {
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(owner);
        return promptHost.Confirm(
            owner,
            new PulsePromptMessage(
                "Remove account",
                "Remove this account from BaboJUPulse? The local configuration, protected credentials, and any owned local capture files are deleted. Provider-side access is unchanged; revoke a user-supplied key in the provider Console when you no longer need it. If you installed a Claude Code or Antigravity forwarding command, remove it from your own statusLine settings; BaboJUPulse never edits or restores provider settings.",
                PulsePromptTone.Caution),
            "Remove account");
    }
}
