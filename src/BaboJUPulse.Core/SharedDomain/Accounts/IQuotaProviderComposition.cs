using System.Collections.ObjectModel;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Provider-independent enrollment input for one local account. Provider-specific
/// values travel only as opaque settings consumed by that provider's composition.
/// </summary>
public sealed record AccountEnrollmentRequest
{
    public AccountEnrollmentRequest(
        string alias,
        bool consentGranted,
        IReadOnlyDictionary<string, string> providerSettings)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            throw new ArgumentException("An account alias is required.", nameof(alias));
        }

        var trimmed = alias.Trim();
        if (trimmed.Length > QuotaAccount.MaximumAliasLength)
        {
            throw new ArgumentException("The account alias is too long.", nameof(alias));
        }

        ArgumentNullException.ThrowIfNull(providerSettings);
        var copied = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in providerSettings)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new ArgumentException("Provider setting keys cannot be empty.", nameof(providerSettings));
            }

            copied.Add(pair.Key, pair.Value);
        }

        Alias = trimmed;
        ConsentGranted = consentGranted;
        ProviderSettings = new ReadOnlyDictionary<string, string>(copied);
    }

    public string Alias { get; }

    public bool ConsentGranted { get; }

    public IReadOnlyDictionary<string, string> ProviderSettings { get; }
}

/// <summary>
/// Composition-owned provider operations. The shared account runtime and enrollment
/// workflow use this seam; a provider module owns its settings, enrollment read, and
/// adapter construction.
/// </summary>
public interface IQuotaProviderComposition
{
    ProviderId ProviderId { get; }

    Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken);

    IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier);
}

/// <summary>
/// Optional provider-owned refresh policy for a saved Account. A composition that does
/// not implement this keeps the shared automatic refresh default. The capability is read
/// from the saved, non-secret provider settings and performs no provider request.
/// </summary>
public interface IProviderRefreshPolicy
{
    QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration);
}

/// <summary>
/// A callback evaluated inside the collection write lease. It returns a rejected store
/// outcome when a Provider-local context became invalid after the pre-check.
/// </summary>
internal delegate AccountStoreOutcome? AccountStoreDurableValidator(
    IReadOnlyList<AccountConfiguration> accounts);

/// <summary>
/// Optional provider-local enrollment guard for context that must not collide with a
/// sibling Account. The shared workflow passes the persisted collection and the Account
/// being rebound, if any; a Provider that does not implement this has no local context
/// rule. The implementation must not perform a provider request or inspect credentials.
/// </summary>
public interface IProviderEnrollmentContextValidator
{
    QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId);
}

/// <summary>
/// Optional provider-local guard evaluated before a persisted Account is activated on
/// restart or re-enable. It rechecks the saved local context against the complete
/// collection, so a directory that became unavailable or collides with a sibling is
/// reported as an account-local failure instead of starting a refresh. It must not
/// perform a provider request, read directory contents, or inspect credentials.
/// </summary>
public interface IProviderActivationContextValidator
{
    QuotaReadFailure? ValidateActivationContext(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts);
}

/// <summary>
/// Optional capability for a provider whose account is authorized by a key that
/// BaboJUPulse owns. The key is transient input and never part of the shared request.
/// </summary>
public interface IUserSuppliedKeyEnrollment
{
    Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken);
}

/// <summary>
/// Optional capability for a composition that needs the protected provider secret when
/// it constructs an adapter. An empty value means the protected secret is missing and
/// must fail closed without a provider request.
/// </summary>
public interface IProviderSecretComposition : IQuotaProviderComposition
{
    IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier,
        IProviderSecretReader providerSecretReader);
}

/// <summary>
/// Optional capability for a provider whose enrollment owns non-credential local files.
/// The provider allocates the opaque references during enrollment without touching the
/// filesystem. Shared binding saves the durable configuration reference first, then asks
/// the provider to create the owned state, so a failed save cannot orphan an unreferenced
/// marker and a partial creation keeps a reference that removal can retry.
/// </summary>
public interface IProviderLocalStateEnrollment : IQuotaProviderComposition
{
    Task<bool> CreateLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken);
}

/// <summary>
/// Optional capability for a provider that owns non-credential local files. Shared
/// removal calls it before deleting the account record so an old helper cannot recreate
/// removed state and a failed cleanup keeps the generation reference for retry.
/// </summary>
public interface IProviderLocalStateCleanup : IQuotaProviderComposition
{
    Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken);
}
