using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Narrow seam for provider-owned non-credential local files. Shared removal invokes it
/// before deleting protected entries and configuration so a failed cleanup retains the
/// provider settings needed for a safe retry.
/// </summary>
public sealed class AccountLocalStateCleanup
{
    private readonly Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>
        _remove;

    public AccountLocalStateCleanup(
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

    internal async Task<bool> TryRemoveAsync(QuotaEnrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        try
        {
            return await _remove(
                enrollment.ProviderId,
                enrollment.ProviderSettings,
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (AccountBindingService.IsExpectedLocalFailure(exception))
        {
            return false;
        }
    }
}
