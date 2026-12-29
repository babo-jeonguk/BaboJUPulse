using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRemovalPresentationTests
{
    [Theory]
    [InlineData("codex", QuotaAuthorizationKind.DelegatedProviderLogin, "Codex", "credentials", "Codex sign-in")]
    [InlineData("opencode-go", QuotaAuthorizationKind.UserSuppliedKey, "OpenCode Go", "stored key", "revoke it in the provider Console")]
    [InlineData("claude-code", QuotaAuthorizationKind.LocalCapture, "Claude Code", "captured quota", "statusLine command")]
    [InlineData("antigravity", QuotaAuthorizationKind.LocalCapture, "Antigravity", "captured quota", "statusLine command")]
    [InlineData("antigravity", QuotaAuthorizationKind.DelegatedProviderLogin, "Antigravity", "credentials", "Antigravity sign-in")]
    [InlineData(" codex ", QuotaAuthorizationKind.DelegatedProviderLogin, "Codex", "credentials", "Your Codex sign-in")]
    [InlineData("custom", QuotaAuthorizationKind.DelegatedProviderLogin, "custom", "credentials", "Your custom sign-in")]
    [InlineData(" custom ", QuotaAuthorizationKind.DelegatedProviderLogin, " custom ", "credentials", "Your  custom  sign-in")]
    public void StatesOnlyTheEffectsThatApplyToTheAccount(
        string providerId,
        QuotaAuthorizationKind authorizationKind,
        string providerName,
        string deleted,
        string kept)
    {
        var configuration = new AccountConfiguration
        {
            AccountId = Guid.NewGuid(),
            ProviderId = providerId,
            Alias = "Work",
            Enabled = true,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "synthetic-fingerprint",
            AuthorizationKind = authorizationKind,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal),
        };
        var removal = AccountRemovalPresentation.Describe(configuration, TestProviders.Catalog);

        Assert.Equal("Work", removal.AccountName);
        Assert.Equal(providerName, removal.ProviderName);
        Assert.Contains(deleted, removal.DeletedText, StringComparison.Ordinal);
        Assert.Contains(kept, removal.KeptText, StringComparison.Ordinal);
    }
}
