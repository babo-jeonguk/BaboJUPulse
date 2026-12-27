using BaboJUPulse.Core.Quotas;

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

    [Fact]
    public void UnlistedProviderIsNamedByItsIdentifier()
    {
        var unlisted = TestProviders.Catalog.Describe(new ProviderId("custom-provider"));

        Assert.Equal("custom-provider", unlisted.Name);
        Assert.Equal("custom-provider", unlisted.AccountLabel);
    }

    [Fact]
    public void RejectsTwoDescriptionsOfOneProvider()
    {
        var provider = new ProviderDescription(new ProviderId("same"), "Same");

        Assert.Throws<ArgumentException>(() => new ProviderCatalog([provider, provider]));
    }
}
