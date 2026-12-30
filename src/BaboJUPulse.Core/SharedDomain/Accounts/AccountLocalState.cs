using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed class AccountLocalState
{
    private readonly Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>
        _remove;

    public AccountLocalState(
        Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>> remove)
    {
        ArgumentNullException.ThrowIfNull(remove);
        _remove = remove;
    }

    internal Task<bool> TryRemoveAsync(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return TryAsync(
            _remove,
            new ProviderId(configuration.ProviderId),
            configuration.ProviderSettings,
            CancellationToken.None);
    }

    internal Task<bool> TryRemoveAsync(QuotaEnrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return TryAsync(
            _remove,
            enrollment.ProviderId,
            enrollment.ProviderSettings,
            CancellationToken.None);
    }

    private static async Task<bool> TryAsync(
        Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>> operation,
        ProviderId providerId,
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken)
    {
        try
        {
            return await operation(providerId, providerSettings, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return false;
        }
    }
}
