using System.Collections.ObjectModel;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed class QuotaProviderCompositionResolver
{
    private readonly ReadOnlyDictionary<string, IQuotaProviderComposition> _compositions;

    public QuotaProviderCompositionResolver(IEnumerable<IQuotaProviderComposition> compositions)
    {
        ArgumentNullException.ThrowIfNull(compositions);

        var copied = new Dictionary<string, IQuotaProviderComposition>(StringComparer.Ordinal);
        foreach (var composition in compositions)
        {
            ArgumentNullException.ThrowIfNull(composition);
            if (!copied.TryAdd(composition.ProviderId.Value, composition))
            {
                throw new ArgumentException(
                    "Provider compositions must have unique identifiers.",
                    nameof(compositions));
            }
        }

        _compositions = new ReadOnlyDictionary<string, IQuotaProviderComposition>(copied);
    }

    public IReadOnlyCollection<IQuotaProviderComposition> Compositions => _compositions.Values;

    public IQuotaProviderComposition? Find(ProviderId providerId) =>
        _compositions.TryGetValue(providerId.Value, out var composition) ? composition : null;
}
