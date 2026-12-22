using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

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
        Assert.Equal("Finish Claude Code setup", setup.Heading);
        Assert.Equal(
            "<forwarder-path> --capture generation-1 --context context-1",
            setup.CommandTemplate);
        Assert.DoesNotContain("\\\"", setup.CommandTemplate, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", setup.CommandTemplate, StringComparison.Ordinal);
        Assert.DoesNotContain("<missing>", setup.CommandTemplate, StringComparison.Ordinal);
        Assert.Equal(string.Empty, setup.UnavailableMessage);
        Assert.Equal(string.Empty, setup.UnavailableExplanation);
    }

    [Fact]
    public void NamesTheSettingsFileInTheDeclaredDirectoryAndTheUnverifiedSubscription()
    {
        var accountId = QuotaAccountId.New();
        var setup = ClaudeCodeSetupPresentation.Create(
            CreateConfiguration(accountId, "generation-1", "context-1"),
            accountId);

        Assert.Equal(@"C:\Synthetic\ClaudeConfig\settings.json", setup.SettingsPath);
        Assert.Equal("Subscription not verified", setup.ContextNotice);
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
    public void ValidGenerationAndContextDoNotRequireConfigDirectoryMetadata()
    {
        var accountId = QuotaAccountId.New();
        var configuration = CreateConfiguration(
            accountId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.CaptureGenerationKey] = "generation-1",
                [ClaudeCodeProviderComposition.CaptureContextKey] = "context-1",
            });

        var setup = ClaudeCodeSetupPresentation.Create(configuration, accountId);

        Assert.True(setup.IsAvailable);
        Assert.Equal(
            "<forwarder-path> --capture generation-1 --context context-1",
            setup.CommandTemplate);
        Assert.Equal("settings.json", setup.SettingsPath);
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
            ClaudeCodeSetupPresentation.Create(
                CreateConfiguration(accountId, new Dictionary<string, string>(StringComparer.Ordinal)),
                accountId),
            ClaudeCodeSetupPresentation.Create(
                CreateConfiguration(
                    accountId,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [ClaudeCodeProviderComposition.CaptureGenerationKey] = "generation-1",
                    }),
                accountId),
            ClaudeCodeSetupPresentation.Create(
                CreateConfiguration(
                    accountId,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [ClaudeCodeProviderComposition.CaptureContextKey] = "context-1",
                    }),
                accountId),
            ClaudeCodeSetupPresentation.Create(CreateConfiguration(accountId, string.Empty, "context-1"), accountId),
            ClaudeCodeSetupPresentation.Create(CreateConfiguration(accountId, "generation-1", string.Empty), accountId),
            ClaudeCodeSetupPresentation.Create(CreateConfiguration(accountId, "   ", "context-1"), accountId),
            ClaudeCodeSetupPresentation.Create(CreateConfiguration(accountId, "generation-1", " \t "), accountId),
            ClaudeCodeSetupPresentation.Create(
                valid with { ProviderId = "codex" },
                accountId),
        };

        foreach (var setup in cases)
        {
            AssertUnavailable(setup);
        }

        AssertUnavailable(ClaudeCodeSetupPresentation.Unavailable);
    }

    private static void AssertUnavailable(ClaudeCodeSetupPresentation setup)
    {
        Assert.False(setup.IsAvailable);
        Assert.Equal("Finish Claude Code setup", setup.Heading);
        Assert.Equal("Subscription not verified", setup.ContextNotice);
        Assert.Equal(string.Empty, setup.CommandTemplate);
        Assert.Equal(string.Empty, setup.SettingsPath);
        Assert.Equal("Account added; setup command unavailable.", setup.UnavailableMessage);
        Assert.Contains("No command for this account", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Contains("Don't reuse another account's", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Equal(string.Empty, new ClaudeCodeSetupGuide(setup).CopyText);
    }

    private static AccountConfiguration CreateConfiguration(
        QuotaAccountId accountId,
        string generation,
        string context) =>
        CreateConfiguration(
            accountId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.CaptureGenerationKey] = generation,
                [ClaudeCodeProviderComposition.CaptureContextKey] = context,
                [ClaudeCodeProviderComposition.ConfigDirectoryKey] = @"C:\Synthetic\ClaudeConfig",
            });

    private static AccountConfiguration CreateConfiguration(
        QuotaAccountId accountId,
        Dictionary<string, string> providerSettings) =>
        new()
        {
            AccountId = accountId.Value,
            ProviderId = "claude-code",
            Alias = "Synthetic Claude Code",
            Enabled = true,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "synthetic-fingerprint",
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
            ProviderSettings = new Dictionary<string, string>(providerSettings, StringComparer.Ordinal),
        };
}
