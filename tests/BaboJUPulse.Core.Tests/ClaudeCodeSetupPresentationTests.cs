using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupPresentationTests
{
    [Fact]
    public void CreatesExactTemplateOnlyFromCommittedAccountIdAndMetadata()
    {
        var accountId = QuotaAccountId.New();
        var configuration = CreateConfiguration(accountId, "generation-1", "context-1");

        var setup = ClaudeCodeSetupPresentation.Create(configuration, accountId);

        Assert.True(setup.IsAvailable);
        Assert.Equal(
            "\"<forwarder-path>\" --capture generation-1 --context context-1",
            setup.CommandTemplate);
        Assert.Contains("CLAUDE_CONFIG_DIR", setup.InstallInstructions, StringComparison.Ordinal);
        Assert.Contains("same stdin", setup.InstallInstructions, StringComparison.Ordinal);
        Assert.Contains("existing stdout", setup.InstallInstructions, StringComparison.Ordinal);
        Assert.Contains("project-local", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("managed statusLine", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("shared credentials", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("stop old sessions, remove this account, and enroll again", setup.SwitchGuidance, StringComparison.Ordinal);
        Assert.Contains("Never reuse the old capture generation", setup.SwitchGuidance, StringComparison.Ordinal);
        Assert.DoesNotContain("<missing>", setup.CommandTemplate, StringComparison.Ordinal);
    }

    [Fact]
    public void DistinctAccountsKeepDistinctCommittedTemplates()
    {
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        var first = ClaudeCodeSetupPresentation.Create(
            CreateConfiguration(firstId, "generation-a", "context-a"),
            firstId);
        var second = ClaudeCodeSetupPresentation.Create(
            CreateConfiguration(secondId, "generation-b", "context-b"),
            secondId);

        Assert.NotEqual(first.CommandTemplate, second.CommandTemplate);
        Assert.Contains("--capture generation-a --context context-a", first.CommandTemplate, StringComparison.Ordinal);
        Assert.Contains("--capture generation-b --context context-b", second.CommandTemplate, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingIdConfigurationGenerationOrContextIsTypedUnavailable()
    {
        var accountId = QuotaAccountId.New();
        var valid = CreateConfiguration(accountId, "generation-1", "context-1");
        var otherId = QuotaAccountId.New();

        var cases = new[]
        {
            ClaudeCodeSetupPresentation.Create(null, accountId),
            ClaudeCodeSetupPresentation.Create(valid, null),
            ClaudeCodeSetupPresentation.Create(valid, otherId),
            ClaudeCodeSetupPresentation.Create(CreateConfiguration(accountId, string.Empty, "context-1"), accountId),
            ClaudeCodeSetupPresentation.Create(CreateConfiguration(accountId, "generation-1", string.Empty), accountId),
            ClaudeCodeSetupPresentation.Create(
                valid with { ProviderId = "codex" },
                accountId),
        };

        foreach (var setup in cases)
        {
            Assert.False(setup.IsAvailable);
            Assert.Equal(string.Empty, setup.CommandTemplate);
            Assert.Equal("Account added; setup command unavailable.", setup.UnavailableMessage);
        }
    }

    private static AccountConfiguration CreateConfiguration(
        QuotaAccountId accountId,
        string generation,
        string context) =>
        new()
        {
            AccountId = accountId.Value,
            ProviderId = "claude-code",
            Alias = "Synthetic Claude Code",
            Enabled = true,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "synthetic-fingerprint",
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["captureGeneration"] = generation,
                ["captureContext"] = context,
                ["configDirectory"] = @"C:\Synthetic\ClaudeConfig",
            },
        };
}
