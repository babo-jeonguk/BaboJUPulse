using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

public sealed class ClaudeCodeSetupPresentationTests
{
    private const string HelperPath = @"C:\App\helpers\claude-code\BaboJUPulse.ClaudeCode.StatusLine.exe";

    [Fact]
    public void CreatesExactCommandOnlyFromCommittedAccountIdAndMetadata()
    {
        var accountId = QuotaAccountId.New();
        var configuration = CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222");

        var setup = Create(configuration, accountId);

        Assert.True(setup.IsAvailable);
        Assert.Equal("Finish Claude Code setup", setup.Heading);
        Assert.Equal(
            "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222",
            setup.Command);
        Assert.DoesNotContain("\\\"", setup.Command, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", setup.Command, StringComparison.Ordinal);
        Assert.Equal("11111111-1111-4111-8111-111111111111", setup.CaptureGeneration);
        Assert.Equal("22222222-2222-4222-8222-222222222222", setup.CaptureContext);
        Assert.True(setup.HasSettingsFolder);
        Assert.Equal(string.Empty, setup.UnavailableMessage);
        Assert.Equal(string.Empty, setup.UnavailableExplanation);
    }

    [Fact]
    public void NamesTheSettingsFileInTheDeclaredDirectoryAndTheUnverifiedSubscription()
    {
        var accountId = QuotaAccountId.New();
        var setup = Create(
            CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"),
            accountId);

        Assert.Equal(@"C:\Synthetic\ClaudeConfig\settings.json", setup.SettingsPath);
        Assert.Equal("Subscription not verified", setup.ContextNotice);
    }

    [Fact]
    public void DistinctAccountsKeepDistinctCommittedCommands()
    {
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        var first = Create(
            CreateConfiguration(firstId, "aaaaaaaa-1111-4111-8111-111111111111", "aaaaaaaa-2222-4222-8222-222222222222"),
            firstId);
        var second = Create(
            CreateConfiguration(secondId, "bbbbbbbb-1111-4111-8111-111111111111", "bbbbbbbb-2222-4222-8222-222222222222"),
            secondId);

        Assert.NotEqual(first.Command, second.Command);
        Assert.Contains("--capture aaaaaaaa-1111-4111-8111-111111111111 --context aaaaaaaa-2222-4222-8222-222222222222", first.Command, StringComparison.Ordinal);
        Assert.Contains("--capture bbbbbbbb-1111-4111-8111-111111111111 --context bbbbbbbb-2222-4222-8222-222222222222", second.Command, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidGenerationAndContextDoNotRequireConfigDirectoryMetadata()
    {
        var accountId = QuotaAccountId.New();
        var configuration = CreateConfiguration(
            accountId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ClaudeCodeProviderComposition.CaptureGenerationKey] = "11111111-1111-4111-8111-111111111111",
                [ClaudeCodeProviderComposition.CaptureContextKey] = "22222222-2222-4222-8222-222222222222",
            });

        var setup = Create(configuration, accountId);

        Assert.True(setup.IsAvailable);
        Assert.Equal(
            "C:/App/helpers/claude-code/BaboJUPulse.ClaudeCode.StatusLine.exe --capture 11111111-1111-4111-8111-111111111111 --context 22222222-2222-4222-8222-222222222222",
            setup.Command);
        Assert.Equal("settings.json", setup.SettingsPath);
        Assert.False(setup.HasSettingsFolder);
    }

    [Fact]
    public void MissingIdConfigurationGenerationOrContextIsTypedUnavailable()
    {
        var accountId = QuotaAccountId.New();
        var valid = CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222");
        var otherId = QuotaAccountId.New();

        var cases = new[]
        {
            Create(null, accountId),
            Create(valid, null),
            Create(valid, otherId),
            Create(
                CreateConfiguration(accountId, new Dictionary<string, string>(StringComparer.Ordinal)),
                accountId),
            Create(
                CreateConfiguration(
                    accountId,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [ClaudeCodeProviderComposition.CaptureGenerationKey] = "11111111-1111-4111-8111-111111111111",
                    }),
                accountId),
            Create(
                CreateConfiguration(
                    accountId,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [ClaudeCodeProviderComposition.CaptureContextKey] = "22222222-2222-4222-8222-222222222222",
                    }),
                accountId),
            Create(CreateConfiguration(accountId, string.Empty, "22222222-2222-4222-8222-222222222222"), accountId),
            Create(CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", string.Empty), accountId),
            Create(CreateConfiguration(accountId, "   ", "22222222-2222-4222-8222-222222222222"), accountId),
            Create(CreateConfiguration(accountId, "not-a-guid; echo", "22222222-2222-4222-8222-222222222222"), accountId),
            Create(CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", " \t "), accountId),
            Create(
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
        Assert.Equal(string.Empty, setup.Command);
        Assert.Equal(string.Empty, setup.SettingsPath);
        Assert.Equal("Account added; setup command unavailable.", setup.UnavailableMessage);
        Assert.Contains("No command for this account", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Contains("Don't reuse another account's", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Equal(string.Empty, new ClaudeCodeSetupGuide(setup).CopyText);
    }

    [Fact]
    public void TwoClaudeAccountsResolveDistinctExactReopenCommands()
    {
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        var firstConfiguration = CreateConfiguration(
            firstId,
            "aaaaaaaa-1111-4111-8111-111111111111",
            "aaaaaaaa-2222-4222-8222-222222222222") with
        {
            Alias = "First Claude",
        };
        var secondConfiguration = CreateConfiguration(
            secondId,
            "bbbbbbbb-1111-4111-8111-111111111111",
            "bbbbbbbb-2222-4222-8222-222222222222") with
        {
            Alias = "Second Claude",
        };

        var first = Create(firstConfiguration, firstId);
        var second = Create(secondConfiguration, secondId);

        Assert.True(first.IsAvailable);
        Assert.True(second.IsAvailable);
        Assert.Contains("--capture aaaaaaaa-1111-4111-8111-111111111111", first.Command, StringComparison.Ordinal);
        Assert.Contains("--context aaaaaaaa-2222-4222-8222-222222222222", first.Command, StringComparison.Ordinal);
        Assert.Contains("--capture bbbbbbbb-1111-4111-8111-111111111111", second.Command, StringComparison.Ordinal);
        Assert.Contains("--context bbbbbbbb-2222-4222-8222-222222222222", second.Command, StringComparison.Ordinal);
        Assert.NotEqual(first.Command, second.Command);
        Assert.Equal("First Claude", firstConfiguration.Alias);
        Assert.Equal("Second Claude", secondConfiguration.Alias);
    }

    [Fact]
    public void RemovedOrForeignAccountHasNoReopenCommand()
    {
        var accountId = QuotaAccountId.New();
        var otherId = QuotaAccountId.New();
        var configuration = CreateConfiguration(
            accountId,
            "11111111-1111-4111-8111-111111111111",
            "22222222-2222-4222-8222-222222222222");

        AssertUnavailable(Create(null, accountId));
        AssertUnavailable(Create(configuration, otherId));
        AssertUnavailable(Create(configuration with { ProviderId = "codex" }, accountId));
    }

    [Fact]
    public void ReopenStatusResolvesAliasAndUnavailableMessageWhileAddKeepsItsText()
    {
        var accountId = QuotaAccountId.New();
        var available = Create(
            CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"),
            accountId);

        Assert.Equal("Work account", available.ResolveReopenStatusText(" Work account "));
        Assert.Equal("Finish Claude Code setup", available.ResolveReopenStatusText(" "));
        Assert.Equal(
            "Work account: Setup command unavailable.",
            ClaudeCodeSetupPresentation.HelperMissing.ResolveReopenStatusText("Work account"));
        Assert.Equal(
            "Setup command unavailable.",
            ClaudeCodeSetupPresentation.HelperMissing.ResolveReopenStatusText(" "));
        Assert.DoesNotContain(
            "Account added",
            ClaudeCodeSetupPresentation.HelperMissing.ResolveReopenStatusText("Work account"),
            StringComparison.Ordinal);
        Assert.Equal(
            "Account added; setup command unavailable.",
            ClaudeCodeSetupPresentation.HelperMissing.UnavailableMessage);
    }

    [Fact]
    public void MissingOrUnsupportedHelperIsUnavailableWithItsOwnRecovery()
    {
        var accountId = QuotaAccountId.New();
        var valid = CreateConfiguration(accountId, "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222");

        var missing = ClaudeCodeSetupPresentation.Create(valid, accountId, helperPath: null);
        var unsupported = ClaudeCodeSetupPresentation.Create(
            valid,
            accountId,
            @"\\server\share\BaboJUPulse.ClaudeCode.StatusLine.exe");

        Assert.False(missing.IsAvailable);
        Assert.Equal(string.Empty, missing.Command);
        Assert.Contains("Restore the complete app folder", missing.UnavailableExplanation, StringComparison.Ordinal);
        Assert.False(unsupported.IsAvailable);
        Assert.Equal(string.Empty, unsupported.Command);
        Assert.Contains("Move the app", unsupported.UnavailableExplanation, StringComparison.Ordinal);
    }

    private static ClaudeCodeSetupPresentation Create(
        AccountConfiguration? configuration,
        QuotaAccountId? accountId) =>
        ClaudeCodeSetupPresentation.Create(configuration, accountId, HelperPath);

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
