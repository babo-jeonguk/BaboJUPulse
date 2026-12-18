using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

internal static class EnrollmentDialogMessages
{
    internal static bool ConfirmReplaceKey(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return MessageBox.Show(
            owner,
            "Replace this key? BaboJUPulse removes the current account, its protected key, and its saved observations, then asks for a new key and creates a new local account. To revoke the old provider-side key, delete or revoke it in OpenCode Console; BaboJUPulse never performs that action.",
            "BaboJUPulse",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    internal static void ShowAntigravityEnrollment(Window owner, AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(configuration);
        MessageBox.Show(
            owner,
            AntigravityAccountEnrollmentRequests.CreateEnrollmentMessage(configuration),
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    internal static void ShowClaudeCodeInstallation(Window owner, AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(configuration);
        MessageBox.Show(
            owner,
            ClaudeCodeAccountEnrollmentRequests.CreateInstallationMessage(configuration),
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
