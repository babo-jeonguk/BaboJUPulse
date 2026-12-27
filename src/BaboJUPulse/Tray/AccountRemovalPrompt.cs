using System.Windows;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// The explicit local-effects confirmation for removing one **Account**. It is separate
/// from the controller so the controller does not own message-box policy.
/// </summary>
internal static class AccountRemovalPrompt
{
    internal static bool Confirm(
        PulsePromptHost promptHost,
        Window owner,
        AccountConfiguration configuration,
        ProviderCatalog providers)
    {
        ArgumentNullException.ThrowIfNull(promptHost);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(configuration);
        var removal = AccountRemovalPresentation.Describe(configuration, providers);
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
