using System.Windows;
using BaboJUPulse.Accounts;

namespace BaboJUPulse.Tray;

/// <summary>
/// The one Add account entry path. It delegates single-window lifetime, availability
/// rechecks, editor epochs, and completion transitions to the portable coordinator.
/// </summary>
internal static class AccountAddFlow
{
    internal static async Task AddAccountAsync(
        AccountManager accountManager,
        Window owner,
        Action<string> showAccountCollectionNotice,
        ProviderEnrollmentFlow enrollmentFlow,
        Action<Window> attachDialogTheme,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showAccountCollectionNotice);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        var host = new AccountAddFlowHost(
            accountManager,
            owner,
            showAccountCollectionNotice,
            enrollmentFlow,
            attachDialogTheme);
        await host.RunAsync(cancellationToken).ConfigureAwait(true);
    }

    internal static async Task FinishClaudeCodeSetupAsync(
        AccountManager accountManager,
        Window owner,
        Action<string> showAccountCollectionNotice,
        ProviderEnrollmentFlow enrollmentFlow,
        Action<Window> attachDialogTheme,
        ClaudeCodeSetupReopen reopen,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showAccountCollectionNotice);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);
        ArgumentNullException.ThrowIfNull(reopen);

        var host = new AccountAddFlowHost(
            accountManager,
            owner,
            showAccountCollectionNotice,
            enrollmentFlow,
            attachDialogTheme);
        await host.RunSetupAsync(reopen, cancellationToken).ConfigureAwait(true);
    }
}
