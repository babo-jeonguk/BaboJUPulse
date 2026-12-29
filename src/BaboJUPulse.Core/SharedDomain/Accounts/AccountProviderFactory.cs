using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
        Func<AccountConfiguration, byte[]?>? providerSecretReader,
        IProviderOperationLimiter? operationLimiter = null)
    {
        ArgumentNullException.ThrowIfNull(compositions);
        _compositions = compositions;
        _providerSecretReader = providerSecretReader;
        OperationLimiter = operationLimiter;
    }

    internal IProviderOperationLimiter? OperationLimiter { get; }

    internal QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var composition = _compositions.Find(new ProviderId(configuration.ProviderId)) ??
            throw new ArgumentException(
                "The saved account names an unsupported provider.",
                nameof(configuration));

        return composition is IProviderRefreshPolicy policy
            ? policy.GetRefreshCapability(configuration)
            : QuotaRefreshCapability.Automatic;
    }

    internal bool AllowsAutomaticRefresh(AccountConfiguration configuration) =>
        GetRefreshCapability(configuration).AllowsAutomaticRefresh;

    internal bool IsExplicitManual(AccountConfiguration configuration) =>
        GetRefreshCapability(configuration).IsExplicitManual;

    internal bool AllowsNotifications(AccountConfiguration configuration) =>
        GetRefreshCapability(configuration).AllowsNotifications;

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

        return secretComposition.CreateProvider(
            configuration,
            bindingVerifier,
            new ConfigurationProviderSecretReader(configuration, _providerSecretReader));
    }
}
