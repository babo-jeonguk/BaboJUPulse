using System.Collections.ObjectModel;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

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
/// Without this, a saved **Account** keeps the automatic refresh. The policy comes from the saved
/// settings, without a provider request.
/// </summary>
public interface IProviderRefreshPolicy
{
    QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration);
}

/// <summary>
/// Runs inside the collection write lease and returns a rejection when a context became invalid after
/// the first check.
/// </summary>
internal delegate AccountStoreOutcome? AccountStoreDurableValidator(
    IReadOnlyList<AccountConfiguration> accounts);

/// <summary>
/// Rejects a local context that collides with a sibling **Account**. It must not call the provider or
/// read credentials.
/// </summary>
public interface IProviderEnrollmentContextValidator
{
    QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId);
}

/// <summary>
/// Checks the saved context again before activation. It must not call the provider, read directory
/// contents, or read credentials.
/// </summary>
public interface IProviderActivationContextValidator
{
    QuotaReadFailure? ValidateActivationContext(
        AccountConfiguration configuration,
        IReadOnlyList<AccountConfiguration> accounts);
}

/// <summary>The key is transient input and never part of the shared request.</summary>
public interface IUserSuppliedKeyEnrollment
{
    Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken);
}

/// <summary>An empty secret means that it is missing. Fail closed then, without a provider request.</summary>
public interface IProviderSecretComposition : IQuotaProviderComposition
{
    IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier,
        IProviderSecretReader providerSecretReader);
}

/// <summary>
/// The reference is saved before the provider creates its files, so that removal can always find them.
/// </summary>
public interface IProviderLocalStateEnrollment : IQuotaProviderComposition
{
    Task<bool> CreateLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken);
}

/// <summary>
/// Removal calls this before it deletes the record, so that an old helper cannot recreate the files and
/// a failed cleanup can be retried.
/// </summary>
public interface IProviderLocalStateCleanup : IQuotaProviderComposition
{
    Task<bool> RemoveLocalStateAsync(
        IReadOnlyDictionary<string, string> providerSettings,
        CancellationToken cancellationToken);
}
