using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>The version-2 envelope with one account. It is only read, to migrate it.</summary>
public sealed record AccountConfigurationFile
{
    public int Version { get; init; }

    public AccountConfiguration? Account { get; init; }
}

public sealed record AccountCollectionFile
{
    public const int CurrentVersion = 3;

    public int Version { get; init; }

    public IReadOnlyList<AccountConfiguration>? Accounts { get; init; }
}

public sealed record AccountConfiguration
{
    public const int CurrentVersion = 2;

    public required Guid AccountId { get; init; }

    public required string ProviderId { get; init; }

    public required string Alias { get; init; }

    public required bool Enabled { get; init; }

    public IReadOnlyDictionary<string, string> ProviderSettings { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public required Guid BindingKeyId { get; init; }

    public required string BindingFingerprint { get; init; }

    /// <summary>Names the protected secret of a user-supplied key. Null for a delegated login.</summary>
    public Guid? ProviderSecretKeyId { get; init; }

    public IReadOnlyList<string>? PendingCleanupTargets { get; init; }

    public QuotaAuthorizationKind? AuthorizationKind { get; init; }

    public DateTimeOffset? LastVerifiedAt { get; init; }

    public bool IsUsable(out string? reason)
    {
        if (AccountId == Guid.Empty)
        {
            reason = "The local account identifier is missing.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ProviderId))
        {
            reason = "The account provider is missing.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Alias) || Alias.Trim().Length > QuotaAccount.MaximumAliasLength)
        {
            reason = "The account alias is invalid.";
            return false;
        }

        if (ProviderSettings is null)
        {
            reason = "The provider configuration is missing.";
            return false;
        }

        if (BindingKeyId == Guid.Empty || string.IsNullOrWhiteSpace(BindingFingerprint))
        {
            reason = "The account binding is missing.";
            return false;
        }

        if (PendingCleanupTargets is { } pendingCleanupTargets)
        {
            foreach (var target in pendingCleanupTargets)
            {
                if (!AccountKeyTarget.IsValidAccountTarget(target, ProviderId, AccountId))
                {
                    reason = "The pending account cleanup target is invalid for this account.";
                    return false;
                }
            }
        }

        if (AuthorizationKind is not { } authorizationKind || !Enum.IsDefined(authorizationKind))
        {
            reason = "The account authorization kind is not supported.";
            return false;
        }

        if (authorizationKind == QuotaAuthorizationKind.UserSuppliedKey &&
            (ProviderSecretKeyId is not { } providerSecretKeyId || providerSecretKeyId == Guid.Empty))
        {
            reason = "The protected provider secret reference is missing or invalid.";
            return false;
        }

        reason = null;
        return true;
    }

    public QuotaAccount CreateQuotaAccount() =>
        new(
            new QuotaAccountId(AccountId),
            new ProviderId(ProviderId),
            Alias,
            AuthorizationKind ?? throw new InvalidOperationException(
                "The account authorization kind is unavailable."));
}
