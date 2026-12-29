using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ProviderCatalogTests
{
    [Theory]
    [InlineData("codex", "Codex")]
    [InlineData("claude-code", "Claude Code")]
    [InlineData("opencode-go", "OpenCode Go")]
    [InlineData("antigravity", "Antigravity")]
    public void CompactProviderNamesStayCrisp(string providerId, string expected)
    {
        Assert.Equal(expected, TestProviders.Catalog.Describe(new ProviderId(providerId)).Name);
    }

    [Theory]
    [InlineData("codex", "Codex")]
    [InlineData("claude-code", "Claude Code (unverified local context)")]
    [InlineData("opencode-go", "OpenCode Go")]
    [InlineData("antigravity", "Antigravity (unverified local context)")]
    public void AccountLabelsKeepTheUnverifiedContext(string providerId, string expected) =>
        Assert.Equal(expected, TestProviders.Catalog.Describe(new ProviderId(providerId)).AccountLabel);

    [Theory]
    [InlineData("codex", true)]
    [InlineData("claude-code", true)]
    [InlineData("opencode-go", true)]
    [InlineData("antigravity", false)]
    [InlineData("custom-provider", false)]
    [InlineData(" codex", false)]
    public void SeveralAccountsAreAllowedOnlyForAListedIdentifier(string savedProviderId, bool expected) =>
        Assert.Equal(expected, TestProviders.Catalog.AllowsMultipleAccounts(savedProviderId));

    [Fact]
    public void UnlistedProviderIsNamedByItsIdentifier()
    {
        var unlisted = TestProviders.Catalog.Describe(new ProviderId("custom-provider"));

        Assert.Equal("custom-provider", unlisted.Name);
        Assert.Equal("custom-provider", unlisted.AccountLabel);
        Assert.False(unlisted.AllowsMultipleAccounts);
        Assert.False(unlisted.CanConfirmSameAccount);
        Assert.Empty(unlisted.FailureTexts);
    }

    [Fact]
    public void AnUnlistedSavedIdentifierIsShownExactlyAsItIsStored() =>
        Assert.Equal(" Custom-Provider ", TestProviders.Catalog.NameOf(" Custom-Provider "));

    [Fact]
    public void DescriptionKeepsItsFactsWhenTheInputsChange()
    {
        var sentence = new ProviderFailureText("Original");
        var fact = new EnrollmentFact("Icon.Settings", "Runs", "Original");
        var sentences = new Dictionary<QuotaFailureKind, ProviderFailureText> { [QuotaFailureKind.Transient] = sentence };
        var facts = new List<EnrollmentFact> { fact };
        var provider = new ProviderDescription(new ProviderId("custom"), "Custom")
        {
            FailureTexts = sentences,
            Enrollment = new ProviderEnrollmentText("Icon.Settings", "Row", facts, "Consent"),
        };

        sentences[QuotaFailureKind.Transient] = new ProviderFailureText("Changed");
        facts.Clear();

        Assert.Same(sentence, provider.FailureTexts[QuotaFailureKind.Transient]);
        Assert.Equal([fact], provider.Enrollment.Facts);
    }

    [Fact]
    public void RejectsTwoDescriptionsOfOneProvider()
    {
        var provider = new ProviderDescription(new ProviderId("same"), "Same");

        Assert.Throws<ArgumentException>(() => new ProviderCatalog([provider, provider]));
    }
}
