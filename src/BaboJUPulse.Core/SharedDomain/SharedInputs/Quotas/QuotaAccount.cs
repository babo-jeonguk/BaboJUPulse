namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public sealed record QuotaAccount
{
    public const int MaximumAliasLength = 80;

    public QuotaAccount(
        QuotaAccountId accountId,
        ProviderId providerId,
        string alias,
        QuotaAuthorizationKind authorizationKind)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            throw new ArgumentException("An account alias is required.", nameof(alias));
        }

        var trimmed = alias.Trim();
        if (trimmed.Length > MaximumAliasLength)
        {
            throw new ArgumentException("The account alias is too long.", nameof(alias));
        }

        AccountId = accountId;
        ProviderId = providerId;
        Alias = trimmed;
        AuthorizationKind = authorizationKind;
    }

    public QuotaAccountId AccountId { get; }

    public ProviderId ProviderId { get; }

    public string Alias { get; }

    public QuotaAuthorizationKind AuthorizationKind { get; }
}
