using System.Windows;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

/// <summary>
/// WPF adapter for the portable Add account flow coordinator. It resolves provider
/// availability, shows the chooser, creates attached enrollment drafts, and delegates
/// confirmed enrollment writes to the existing provider enrollment flow.
/// </summary>
internal sealed class AccountAddFlowHost : IAddAccountFlowHost
{
    private readonly AccountManager _accountManager;
    private readonly Window _owner;
    private readonly Action<string> _showMessage;
    private readonly Action<string> _showAccountCollectionNotice;
    private readonly ProviderEnrollmentFlow _enrollmentFlow;
    private readonly Action<Window> _attachDialogTheme;

    internal AccountAddFlowHost(
        AccountManager accountManager,
        Window owner,
        Action<string> showMessage,
        Action<string> showAccountCollectionNotice,
        ProviderEnrollmentFlow enrollmentFlow,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(accountManager);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(showAccountCollectionNotice);
        ArgumentNullException.ThrowIfNull(enrollmentFlow);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _accountManager = accountManager;
        _owner = owner;
        _showMessage = showMessage;
        _showAccountCollectionNotice = showAccountCollectionNotice;
        _enrollmentFlow = enrollmentFlow;
        _attachDialogTheme = attachDialogTheme;
    }

    public async Task<AddAccountProviderAvailability> GetAvailabilityAsync(
        CancellationToken cancellationToken)
    {
        var providers = await _accountManager
            .GetAvailableProvidersAsync(cancellationToken)
            .ConfigureAwait(true);
        if (providers.Count == 0)
        {
            var load = await _accountManager
                .LoadAsync(cancellationToken)
                .ConfigureAwait(true);
            return new AddAccountProviderAvailability(
                [],
                AccountManager.DescribeUnavailableProviders(load),
                load.IsReadOnly);
        }

        var choices = new ProviderEnrollmentChoice[providers.Count];
        for (var index = 0; index < providers.Count; index++)
        {
            var provider = providers[index];
            choices[index] = new ProviderEnrollmentChoice(
                provider.ProviderId,
                provider.DisplayName,
                provider.Detail);
        }

        return new AddAccountProviderAvailability(
            EnrollmentPresentation.Project(choices),
            UnavailableMessage: null,
            IsReadOnlyCollection: false);
    }

    public void ShowUnavailable(AddAccountProviderAvailability availability)
    {
        ArgumentNullException.ThrowIfNull(availability);
        var message = availability.UnavailableMessage ?? string.Empty;
        if (availability.IsReadOnlyCollection)
        {
            _showAccountCollectionNotice(message);
        }
        else
        {
            _showMessage(message);
        }
    }

    public ProviderId? ShowChooser(
        IReadOnlyList<ProviderEnrollmentPresentation> eligibleProviders,
        ProviderId? rememberedProvider)
    {
        ArgumentNullException.ThrowIfNull(eligibleProviders);
        var choices = new AccountProviderChoice[eligibleProviders.Count];
        for (var index = 0; index < eligibleProviders.Count; index++)
        {
            var provider = eligibleProviders[index];
            choices[index] = new AccountProviderChoice(
                provider.ProviderId,
                provider.DisplayName,
                provider.RowSubline);
        }

        var dialog = new ProviderChooserDialog(choices, rememberedProvider)
        {
            Owner = _owner,
        };
        _attachDialogTheme(dialog);
        if (dialog.ShowDialog() != true || dialog.SelectedProvider is not { } selected)
        {
            return null;
        }

        return selected.ProviderId;
    }

    public IAddAccountEnrollmentDraft CreateEnrollmentDraft(ProviderId providerId) =>
        _enrollmentFlow.CreateAddDraft(providerId);

    public async Task EnrollAsync(
        ProviderId providerId,
        IAddAccountEnrollmentDraft draft,
        CancellationToken cancellationToken) =>
        await _enrollmentFlow
            .EnrollAddAsync(providerId, draft, cancellationToken)
            .ConfigureAwait(true);
}
