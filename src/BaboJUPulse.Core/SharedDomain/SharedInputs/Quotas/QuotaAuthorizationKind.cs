namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Who authorized BaboJUPulse to read a provider account. The provider's own login
/// boundary is not inferred from a plan, alias, or account display name.
/// </summary>
public enum QuotaAuthorizationKind
{
    DelegatedProviderLogin,
    UserSuppliedKey,
    LocalCapture,
}
