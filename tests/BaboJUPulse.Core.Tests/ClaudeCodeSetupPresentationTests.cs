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
        Assert.Equal("Finish Claude Code setup", setup.Heading);
        Assert.Equal(
            "\"<forwarder-path>\" --capture generation-1 --context context-1",
            setup.CommandTemplate);
        Assert.DoesNotContain("\\\"", setup.CommandTemplate, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", setup.CommandTemplate, StringComparison.Ordinal);
        Assert.DoesNotContain("<missing>", setup.CommandTemplate, StringComparison.Ordinal);
        Assert.Equal(string.Empty, setup.UnavailableMessage);
        Assert.Equal(string.Empty, setup.UnavailableExplanation);
    }

    [Fact]
    public void InstructionsDistinguishNewAndExistingStatusLines()
    {
        var accountId = QuotaAccountId.New();
        var setup = ClaudeCodeSetupPresentation.Create(
            CreateConfiguration(accountId, "generation-1", "context-1"),
            accountId);

        Assert.Contains("Your Account is added", setup.Intro, StringComparison.Ordinal);
        Assert.Contains("small display", setup.Intro, StringComparison.Ordinal);
        Assert.Contains("share quota values locally", setup.Intro, StringComparison.Ordinal);
        Assert.Contains("no account ID", setup.ContextNotice, StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse.ClaudeCode.StatusLine.exe", setup.HelperInstruction, StringComparison.Ordinal);
        Assert.Contains("self-contained Windows publish", setup.HelperInstruction, StringComparison.Ordinal);
        Assert.Contains("<forwarder-path>", setup.PlaceholderExplanation, StringComparison.Ordinal);
        Assert.Contains(".exe", setup.PlaceholderExplanation, StringComparison.Ordinal);
        Assert.Contains("forward slashes", setup.PlaceholderExplanation, StringComparison.Ordinal);
        Assert.Contains("keep the quotes", setup.PlaceholderExplanation, StringComparison.Ordinal);
        Assert.Contains("--capture", setup.PlaceholderExplanation, StringComparison.Ordinal);
        Assert.Contains("--context", setup.PlaceholderExplanation, StringComparison.Ordinal);
        Assert.Contains("user settings", setup.DestinationInstruction, StringComparison.Ordinal);
        Assert.Contains("configuration folder you selected", setup.DestinationInstruction, StringComparison.Ordinal);
        Assert.Contains("CLAUDE_CONFIG_DIR", setup.DestinationInstruction, StringComparison.Ordinal);
        Assert.Contains("not project or managed settings", setup.DestinationInstruction, StringComparison.Ordinal);
        Assert.Contains("statusLine entry", setup.NewStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("type set to \"command\"", setup.NewStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("command value", setup.NewStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("Keep your other settings", setup.NewStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("same input", setup.ExistingStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("wrapper", setup.ExistingStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("helper alone", setup.ExistingStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains(
            "existing command's output and options",
            setup.ExistingStatusLineInstruction,
            StringComparison.Ordinal);
        Assert.DoesNotContain("stdin", setup.ExistingStatusLineInstruction, StringComparison.Ordinal);
        Assert.DoesNotContain("stdout", setup.ExistingStatusLineInstruction, StringComparison.Ordinal);
        Assert.Contains("\\\"", setup.JsonHint, StringComparison.Ordinal);
        Assert.Contains(
            "Copy button gives you the command, not a JSON entry",
            setup.JsonHint,
            StringComparison.Ordinal);
        Assert.Contains("docs/claude-code-statusline.md", setup.GuidePointer, StringComparison.Ordinal);
    }

    [Fact]
    public void GuidanceDistinguishesLocalReceiptFromSubscriptionIdentity()
    {
        var accountId = QuotaAccountId.New();
        var setup = ClaudeCodeSetupPresentation.Create(
            CreateConfiguration(accountId, "generation-1", "context-1"),
            accountId);

        Assert.Contains("Waiting for status line data", setup.WaitingHelp, StringComparison.Ordinal);
        Assert.Contains("no valid data has arrived yet", setup.WaitingHelp, StringComparison.Ordinal);
        Assert.Contains(
            "Status line data received; backend source time is unknown",
            setup.ReceivedHelp,
            StringComparison.Ordinal);
        Assert.Contains("accepted local data", setup.ReceivedHelp, StringComparison.Ordinal);
        Assert.Contains(
            "does not tell you when the provider measured it",
            setup.ReceivedHelp,
            StringComparison.Ordinal);
        Assert.NotEqual(setup.WaitingHelp, setup.ReceivedHelp);
        Assert.Contains("cannot verify which subscription or folder", setup.ContextNotice, StringComparison.Ordinal);
        Assert.Contains("Use this command only in the selected folder", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("project or managed status line can override it", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("Separate folders do not prove separate subscriptions", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("shared credentials", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("Console login stored outside the folder", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("Don't copy this command to another folder", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("several helpers", setup.Limitations, StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse does not start Claude Code", setup.Ownership, StringComparison.Ordinal);
        Assert.Contains("inspect the folder's contents", setup.Ownership, StringComparison.Ordinal);
        Assert.Contains("change or restore Claude Code settings", setup.Ownership, StringComparison.Ordinal);
        Assert.Contains("CLAUDE_CONFIG_DIR", setup.ResultInstruction, StringComparison.Ordinal);
        Assert.Contains("Tray Popup", setup.ResultInstruction, StringComparison.Ordinal);
        Assert.Contains("this Account", setup.ResultInstruction, StringComparison.Ordinal);

        var switchText = setup.SwitchGuidance;
        var stop = switchText.IndexOf("stop the old Claude Code sessions", StringComparison.Ordinal);
        var remove = switchText.IndexOf("Remove this Account", StringComparison.Ordinal);
        var enroll = switchText.IndexOf("Enroll again", StringComparison.Ordinal);
        var install = switchText.IndexOf("install the new command", StringComparison.Ordinal);
        var never = switchText.IndexOf("Never reuse the old command", StringComparison.Ordinal);
        var sameFolder = switchText.IndexOf("same folder can go undetected", StringComparison.Ordinal);
        Assert.True(stop >= 0 && stop < remove);
        Assert.True(remove < enroll);
        Assert.True(enroll < install);
        Assert.True(install < never);
        Assert.True(never < sameFolder);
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
                ["captureGeneration"] = "generation-1",
                ["captureContext"] = "context-1",
            });

        var setup = ClaudeCodeSetupPresentation.Create(configuration, accountId);

        Assert.True(setup.IsAvailable);
        Assert.Equal(
            "\"<forwarder-path>\" --capture generation-1 --context context-1",
            setup.CommandTemplate);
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
                        ["captureGeneration"] = "generation-1",
                    }),
                accountId),
            ClaudeCodeSetupPresentation.Create(
                CreateConfiguration(
                    accountId,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["captureContext"] = "context-1",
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
        Assert.Equal(
            "The local Account exists, but its subscription and source are unverified.",
            setup.ContextNotice);
        Assert.Equal(string.Empty, setup.Intro);
        Assert.Equal(string.Empty, setup.CommandTemplate);
        Assert.Equal(string.Empty, setup.PlaceholderExplanation);
        Assert.Equal(string.Empty, setup.HelperInstruction);
        Assert.Equal(string.Empty, setup.DestinationInstruction);
        Assert.Equal(string.Empty, setup.NewStatusLineInstruction);
        Assert.Equal(string.Empty, setup.JsonHint);
        Assert.Equal(string.Empty, setup.ExistingStatusLineInstruction);
        Assert.Equal(string.Empty, setup.GuidePointer);
        Assert.Equal(string.Empty, setup.ResultInstruction);
        Assert.Equal(string.Empty, setup.WaitingHelp);
        Assert.Equal(string.Empty, setup.ReceivedHelp);
        Assert.Equal(string.Empty, setup.Limitations);
        Assert.Equal(string.Empty, setup.Ownership);
        Assert.Equal(string.Empty, setup.SwitchGuidance);
        Assert.Equal("Account added; setup command unavailable.", setup.UnavailableMessage);
        Assert.Contains("no usable command for this Account", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Contains("Don't use a command from another Account", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Contains("Choose Done to close", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.Contains("Account stays added", setup.UnavailableExplanation, StringComparison.Ordinal);
        Assert.DoesNotContain("<forwarder-path>", setup.UnavailableExplanation, StringComparison.Ordinal);
    }

    private static AccountConfiguration CreateConfiguration(
        QuotaAccountId accountId,
        string generation,
        string context) =>
        CreateConfiguration(
            accountId,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["captureGeneration"] = generation,
                ["captureContext"] = context,
                ["configDirectory"] = @"C:\Synthetic\ClaudeConfig",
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
