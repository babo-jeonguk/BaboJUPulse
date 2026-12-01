using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Resolves the saved provider composition and supplies its optional protected provider
/// secret. The shared runtime keeps the provider-independence decision here instead of
/// branching on a provider identity.
/// </summary>
internal sealed class AccountProviderFactory
{
    private readonly QuotaProviderCompositionResolver _compositions;
    private readonly Func<AccountConfiguration, byte[]?>? _providerSecretReader;

    internal AccountProviderFactory(
        QuotaProviderCompositionResolver compositions,
        Func<AccountConfiguration, byte[]?>? providerSecretReader)
    {
        ArgumentNullException.ThrowIfNull(compositions);
        _compositions = compositions;
        _providerSecretReader = providerSecretReader;
    }

    internal IQuotaProvider Create(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        var composition = _compositions.Find(new ProviderId(configuration.ProviderId)) ??
            throw new ArgumentException(
                "The saved account names an unsupported provider.",
                nameof(configuration));

        if (composition is not IProviderSecretComposition secretComposition)
        {
            return composition.CreateProvider(configuration, bindingVerifier);
        }

        var providerSecret = _providerSecretReader?.Invoke(configuration);
        try
        {
            return secretComposition.CreateProvider(
                configuration,
                bindingVerifier,
                providerSecret is null ? ReadOnlyMemory<byte>.Empty : providerSecret);
        }
        finally
        {
            if (providerSecret is not null)
            {
                CryptographicOperations.ZeroMemory(providerSecret);
            }
        }
    }
}
