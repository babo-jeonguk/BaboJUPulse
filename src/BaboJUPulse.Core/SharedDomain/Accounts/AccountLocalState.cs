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

    internal async Task<bool> TryRemoveAsync(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        try
        {
            return await _remove(
                new ProviderId(configuration.ProviderId),
                configuration.ProviderSettings,
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return false;
        }
    }
}
