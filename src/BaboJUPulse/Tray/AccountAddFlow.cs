using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// The provider chooser and add-account entry path. It delegates eligibility refreshes,
/// per-provider draft retention, navigation, and cleanup to the portable coordinator so
/// Back never writes an Account or credential and re-entry always uses fresh eligibility.
/// </summary>
internal static class AccountAddFlow
{
    internal static async Task AddAccountAsync(
        AccountManager accountManager,
        Window owner,
        Action<string> showMessage,
        Action<string> showAccountCollectionNotice,
        ProviderEnrollmentFlow enrollmentFlow,
        Action<Window> attachDialogTheme,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(showAccountCollectionNotice);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        var host = new AccountAddFlowHost(
            accountManager,
            owner,
            showMessage,
            showAccountCollectionNotice,
            enrollmentFlow,
            attachDialogTheme);
        await AddAccountFlowCoordinator.RunAsync(host, cancellationToken).ConfigureAwait(true);
    }
}
