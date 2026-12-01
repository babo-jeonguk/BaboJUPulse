using System.Security.Cryptography;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// The two protected entries written for one local account: the keyed binding key and
/// an optional provider-owned secret. It owns their targets and zeroing so the binding
/// workflow does not spread raw secret buffers across its public methods.
/// </summary>
internal sealed class AccountSecretSet : IDisposable
{
    private readonly BindingSecret _binding;
    private readonly ProviderSecret? _providerSecret;

    private AccountSecretSet(BindingSecret binding, ProviderSecret? providerSecret)
    {
        _binding = binding;
        _providerSecret = providerSecret;
    }

    internal Guid? ProviderSecretKeyId => _providerSecret?.SecretId;

    internal BindingSecret Binding => _binding;

    internal byte[] KeyData => _binding.KeyData;

    internal static AccountSecretSet Create(
        ProviderId providerId,
        QuotaAccountId accountId,
        QuotaBindingMaterial material,
        ReadOnlyMemory<byte>? providerSecret)
    {
        var binding = AccountBindingService.CreateSecret(providerId, accountId, material);
        var provider = providerSecret is { } value
            ? AccountBindingService.CreateProviderSecret(providerId, accountId, value.Span)
            : null;
        return new AccountSecretSet(binding, provider);
    }

    internal void Write(AccountBindingService binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        binding.WriteKey(_binding);
        if (_providerSecret is not null)
        {
            binding.WriteProviderSecret(_providerSecret);
        }
    }

    internal void DeleteTargets(AccountBindingService binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        AccountBindingService.DeleteTargetQuietly(binding.KeyStore, _binding.Target);
        if (_providerSecret is not null)
        {
            AccountBindingService.DeleteTargetQuietly(binding.KeyStore, _providerSecret.Target);
        }
    }

    public void Dispose()
    {
        _providerSecret?.Dispose();
        CryptographicOperations.ZeroMemory(_binding.KeyData);
    }
}
