using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRemovalPresentationTests
{
    [Theory]
    [InlineData("codex", QuotaAuthorizationKind.DelegatedProviderLogin, "Codex", "credentials", "Codex sign-in")]
    [InlineData("opencode-go", QuotaAuthorizationKind.UserSuppliedKey, "OpenCode Go", "stored key", "revoke it in the provider Console")]
    [InlineData("claude-code", QuotaAuthorizationKind.LocalCapture, "Claude Code", "captured quota", "statusLine command")]
    [InlineData("antigravity", QuotaAuthorizationKind.LocalCapture, "Antigravity", "captured quota", "statusLine command")]
    [InlineData("antigravity", QuotaAuthorizationKind.DelegatedProviderLogin, "Antigravity", "credentials", "Antigravity sign-in")]
    public void StatesOnlyTheEffectsThatApplyToTheAccount(
        string providerId,
        QuotaAuthorizationKind authorizationKind,
        string providerName,
        string deleted,
        string kept)
    {
        var removal = AccountRemovalPresentation.Describe(new AccountConfiguration
        {
            AccountId = Guid.NewGuid(),
            ProviderId = providerId,
            Alias = "Work",
            Enabled = true,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "synthetic-fingerprint",
            AuthorizationKind = authorizationKind,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal),
        });

        Assert.Equal("Work", removal.AccountName);
        Assert.Equal(providerName, removal.ProviderName);
        Assert.Contains(deleted, removal.DeletedText, StringComparison.Ordinal);
        Assert.Contains(kept, removal.KeptText, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownAccountStatesEveryPossibleEffect()
    {
        var removal = AccountRemovalPresentation.Describe(null);

        Assert.Equal("This account", removal.AccountName);
        Assert.Contains("credentials, and captured quota", removal.DeletedText, StringComparison.Ordinal);
        Assert.Contains("Provider access and any statusLine command", removal.KeptText, StringComparison.Ordinal);
    }
}
