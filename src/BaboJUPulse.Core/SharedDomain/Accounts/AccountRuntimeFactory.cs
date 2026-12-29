using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Composition entry point for the shared account runtime. It keeps provider selection
/// details out of the runtime type while preserving the small injected seam used by
/// tests and the application host.
/// </summary>
public static class AccountRuntimeFactory
{
    public static AccountRuntime Create(
        TimeProvider timeProvider,
        QuotaRefreshPolicy policy,
        IQuotaProviderComposition composition,
        Action<QuotaAccountState?, bool> publish,
        Func<AccountConfiguration, byte[]?>? providerSecretReader = null)
    {
        ArgumentNullException.ThrowIfNull(composition);
        return Create(
            timeProvider,
            policy,
            new QuotaProviderCompositionResolver([composition]),
            publish,
            providerSecretReader);
    }

    public static AccountRuntime Create(
        TimeProvider timeProvider,
        QuotaRefreshPolicy policy,
        QuotaProviderCompositionResolver compositions,
        Action<QuotaAccountState?, bool> publish,
        Func<AccountConfiguration, byte[]?>? providerSecretReader = null)
    {
        ArgumentNullException.ThrowIfNull(compositions);
        return new AccountRuntime(
            timeProvider,
            policy,
            new AccountProviderFactory(compositions, providerSecretReader),
            publish);
    }
}
