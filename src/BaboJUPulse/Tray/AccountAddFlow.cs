using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// The provider chooser and add-account entry path. It resolves the available provider
/// before provider-specific enrollment and never edits credentials or starts a read.
/// One Add invocation keeps at most one hidden enrollment dialog per visited provider so
/// Back can return to the chooser without discarding drafts or writing an Account.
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

            var message = AccountManager.DescribeUnavailableProviders(load);
            if (load.IsReadOnly)
            {
                showAccountCollectionNotice(message);
            }
            else
            {
                showMessage(message);
            }

            return;
        }

        using var session = new AddAccountSession(owner);
        session.Start();
        while (session.IsChoosing)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _ = session.Cancel();
                return;
            }

            var dialog = new ProviderChooserDialog(providers, session.SelectedProvider)
            {
                Owner = owner,
            };
            attachDialogTheme(dialog);
            if (dialog.ShowDialog() != true || dialog.SelectedProvider is not { } provider)
            {
                _ = session.Cancel();
                return;
            }

            if (!session.Continue(provider.ProviderId))
            {
                _ = session.Cancel();
                return;
            }

            var outcome = await enrollmentFlow.EnrollFromChooserAsync(
                provider.ProviderId,
                session,
                cancellationToken).ConfigureAwait(true);
            if (cancellationToken.IsCancellationRequested)
            {
                _ = session.Cancel();
                return;
            }

            if (outcome == EnrollmentFlowOutcome.Back)
            {
                if (!session.Back())
                {
                    _ = session.Cancel();
                    return;
                }

                continue;
            }

            if (outcome == EnrollmentFlowOutcome.Completed)
            {
                _ = session.Complete();
            }
            else
            {
                _ = session.Cancel();
            }

            return;
        }

        _ = session.Cancel();
    }
}
