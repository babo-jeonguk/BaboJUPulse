using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// The provider chooser and add-account entry path. It resolves the available provider
/// before provider-specific enrollment and never edits credentials or starts a read.
/// </summary>
internal static class AccountAddFlow
{
    internal static async Task AddAccountAsync(
        AccountManager accountManager,
        Window owner,
        Action<string> showMessage,
        ProviderEnrollmentFlow enrollmentFlow,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);

        IReadOnlyList<AccountProviderChoice> providers;
        try
        {
            providers = await accountManager
                .GetAvailableProvidersAsync(cancellationToken)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (providers.Count == 0)
        {
            LocalAccountLoadResult load;
            try
            {
                load = await accountManager.LoadAsync(cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            showMessage(AccountManager.DescribeUnavailableProviders(load));
            return;
        }

        var dialog = new ProviderChooserDialog(providers)
        {
            Owner = owner,
        };
        if (dialog.ShowDialog() != true || dialog.SelectedProvider is not { } provider)
        {
            return;
        }

        await enrollmentFlow.EnrollAsync(provider.ProviderId, cancellationToken).ConfigureAwait(true);
    }
}
