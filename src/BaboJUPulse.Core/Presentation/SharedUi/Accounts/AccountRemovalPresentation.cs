using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.SharedUi.Accounts;

/// <summary>
/// What removing one **Account** deletes and what it leaves for the user, limited to the
/// facts that apply to that account.
/// </summary>
public sealed record AccountRemovalPresentation(
    string AccountName,
    string ProviderName,
    string DeletedText,
    string KeptText)
{
    private const string KeptStatusLine = "Your statusLine command · remove it yourself";

    public static AccountRemovalPresentation Describe(
        AccountConfiguration configuration,
        ProviderCatalog providers)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(providers);
        var providerName = providers.NameOf(configuration.ProviderId);
        var (deleted, kept) = configuration.AuthorizationKind switch
        {
            QuotaAuthorizationKind.UserSuppliedKey =>
                ("Local settings and stored key", "API key · revoke it in the provider Console"),
            QuotaAuthorizationKind.LocalCapture =>
                ("Local settings and captured quota", KeptStatusLine),
            _ => ("Local settings and credentials", $"Your {providerName} sign-in"),
        };
        return new AccountRemovalPresentation(
            string.IsNullOrWhiteSpace(configuration.Alias) ? "This account" : configuration.Alias,
            providerName,
            deleted,
            kept);
    }
}
