using System.IO;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

public sealed record AccountConfigurationFile
{
    public int Version { get; init; }

    public AccountConfiguration? Account { get; init; }
}

public sealed record AccountConfiguration
{
    public const int CurrentVersion = 1;
    public const string CodexProvider = "codex";
    public const string DelegatedAuthorization = "delegated";

    public required Guid AccountId { get; init; }

    public required string ProviderId { get; init; }

    public required string Alias { get; init; }

    public required bool Enabled { get; init; }

    public required string ExecutablePath { get; init; }

    public string? CodexHome { get; init; }

    public required Guid BindingKeyId { get; init; }

    public required string BindingFingerprint { get; init; }

    public required string AuthorizationKind { get; init; }

    public DateTimeOffset? LastVerifiedAt { get; init; }

    public bool IsUsable(out string? reason)
    {
        if (AccountId == Guid.Empty)
        {
            reason = "The local account identifier is missing.";
            return false;
        }

        if (!string.Equals(ProviderId, CodexProvider, StringComparison.Ordinal))
        {
            reason = "The account provider is not supported.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Alias) || Alias.Trim().Length > QuotaAccount.MaximumAliasLength)
        {
            reason = "The account alias is invalid.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(ExecutablePath) || !Path.IsPathFullyQualified(ExecutablePath))
        {
            reason = "The account executable path is invalid.";
            return false;
        }

        if (BindingKeyId == Guid.Empty || string.IsNullOrWhiteSpace(BindingFingerprint))
        {
            reason = "The account binding is missing.";
            return false;
        }

        if (!string.Equals(AuthorizationKind, DelegatedAuthorization, StringComparison.Ordinal))
        {
            reason = "The account authorization kind is not supported.";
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
            QuotaAuthorizationKind.DelegatedProviderLogin);
}
