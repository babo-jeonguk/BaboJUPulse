using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Narrow seam for provider-owned non-credential local files. Creation runs only after
/// the durable account configuration is saved, so a failed save cannot orphan an
/// unreferenced marker. Removal runs before the configuration and protected entries are
/// deleted, so a failed cleanup keeps the reference needed for a safe retry.
/// </summary>
public sealed class AccountLocalState
{
    private readonly Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>
        _remove;
    private readonly Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>?
        _create;

    public AccountLocalState(
        Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>> remove,
        Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>? create = null)
    {
        ArgumentNullException.ThrowIfNull(remove);
        _remove = remove;
        _create = create;
    }

    internal Task<bool> TryCreateAsync(
        QuotaEnrollment enrollment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return _create is { } create
            ? TryAsync(create, enrollment.ProviderId, enrollment.ProviderSettings, cancellationToken)
            : Task.FromResult(true);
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
