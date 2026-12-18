using System.Globalization;
using BaboJUPulse.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

internal sealed class ProviderChooserCatalog
{
    private readonly IReadOnlyList<AccountProviderChoice> _providers;
    private readonly IReadOnlyList<ProviderEnrollmentPresentation> _presentations;

    internal ProviderChooserCatalog(IReadOnlyList<AccountProviderChoice> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers;
        var choices = new ProviderEnrollmentChoice[providers.Count];
        for (var index = 0; index < providers.Count; index++)
        {
            var provider = providers[index];
            choices[index] = new ProviderEnrollmentChoice(
                provider.ProviderId,
                provider.DisplayName,
                provider.Detail);
        }

        _presentations = EnrollmentPresentation.Project(choices);
        CountText = _presentations.Count.ToString(CultureInfo.CurrentCulture);
    }

    internal IReadOnlyList<ProviderEnrollmentPresentation> Presentations => _presentations;

    internal string CountText { get; }

    internal int FindInitialIndex(ProviderId? rememberedProvider) =>
        EnrollmentPresentation.FindInitialSelectionIndex(_presentations, rememberedProvider);

    internal AccountProviderChoice? ResolveChoice(ProviderEnrollmentPresentation? presentation)
    {
        if (presentation is null)
        {
            return null;
        }

        foreach (var provider in _providers)
        {
            if (provider.ProviderId == presentation.ProviderId)
            {
                return provider;
            }
        }

        return null;
    }
}
