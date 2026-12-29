namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>The descriptions are in the order of the Add account window.</summary>
public sealed class ProviderCatalog
{
    private readonly Dictionary<string, ProviderDescription> _byId = new(StringComparer.Ordinal);

    public ProviderCatalog(IReadOnlyList<ProviderDescription> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        foreach (var provider in providers)
        {
            if (!_byId.TryAdd(provider.ProviderId.Value, provider))
            {
                throw new ArgumentException("Provider descriptions must have unique identifiers.", nameof(providers));
            }
        }

        Providers = Array.AsReadOnly(providers.ToArray());
    }

    public IReadOnlyList<ProviderDescription> Providers { get; }

    /// <summary>Never fails: an unlisted provider gets the conservative description.</summary>
    public ProviderDescription Describe(ProviderId providerId) =>
        _byId.TryGetValue(providerId.Value, out var provider)
            ? provider
            : ProviderDescription.Unknown(providerId);

    /// <summary>An identifier that is not listed is shown exactly as it is stored.</summary>
    public string NameOf(string savedProviderId) =>
        _byId.TryGetValue(new ProviderId(savedProviderId).Value, out var provider)
            ? provider.Name
            : savedProviderId;

    /// <summary>An identifier that is not listed permits one **Account**.</summary>
    public bool AllowsMultipleAccounts(string savedProviderId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(savedProviderId);
        return _byId.TryGetValue(savedProviderId, out var provider) && provider.AllowsMultipleAccounts;
    }
}
