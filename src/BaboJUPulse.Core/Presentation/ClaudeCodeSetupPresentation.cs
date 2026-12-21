using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Structured Claude Code setup presentation derived only from the committed account
/// record resolved by its local **QuotaAccountId**. It carries text and a forwarding
/// command template for explicit copying; it never edits settings, executes helpers, or
/// reads a configuration directory.
/// </summary>
public sealed record ClaudeCodeSetupPresentation(
    bool IsAvailable,
    string Heading,
    string ContextNotice,
    string CommandTemplate,
    string PlaceholderExplanation,
    string InstallInstructions,
    string Limitations,
    string SwitchGuidance,
    string UnavailableMessage)
{
    public const string UnavailableTemplateMessage = "Account added; setup command unavailable.";

    public static ClaudeCodeSetupPresentation Unavailable { get; } = new(
        IsAvailable: false,
        Heading: "Finish Claude Code setup",
        ContextNotice: "The local account exists, but its subscription and source are unverified.",
        CommandTemplate: string.Empty,
        PlaceholderExplanation: string.Empty,
        InstallInstructions: string.Empty,
        Limitations: string.Empty,
        SwitchGuidance: string.Empty,
        UnavailableMessage: UnavailableTemplateMessage);

    public static ClaudeCodeSetupPresentation Create(
        AccountConfiguration? configuration,
        QuotaAccountId? committedAccountId)
    {
        if (configuration is null ||
            committedAccountId is not { } accountId ||
            configuration.AccountId != accountId.Value ||
            !string.Equals(
                configuration.ProviderId,
                "claude-code",
                StringComparison.Ordinal))
        {
            return Unavailable;
        }

        if (!TryReadSetting(
                configuration,
                "captureGeneration",
                out var generation) ||
            !TryReadSetting(
                configuration,
                "captureContext",
                out var context))
        {
            return Unavailable;
        }

        return new ClaudeCodeSetupPresentation(
            IsAvailable: true,
            Heading: "Finish Claude Code setup",
            ContextNotice:
                "The local Claude Code account exists. BaboJUPulse cannot verify its subscription or source for this local context.",
            CommandTemplate: $"\"<forwarder-path>\" --capture {generation} --context {context}",
            PlaceholderExplanation:
                "Replace <forwarder-path> with the path to the forwarding helper you published.",
            InstallInstructions:
                "Install this command in your user statusLine setting for the existing configuration directory you selected (CLAUDE_CONFIG_DIR). Each account needs its own context directory and its own command. If you wrap an existing status line, feed the same stdin to both commands and preserve the existing stdout.",
            Limitations:
                "A project-local, shared-project, or managed statusLine setting can override or suppress this command. Distinct directories do not prove distinct subscriptions: shared credentials, a keyless Console login stored outside the directory, or copying this command into another context can defeat the intended routing. BaboJUPulse does not edit or restore Claude settings and does not read the directory contents.",
            SwitchGuidance:
                "Before switching accounts, organizations, or configuration contexts, stop old sessions, remove this account, and enroll again. Never reuse the old capture generation.",
            UnavailableMessage: string.Empty);
    }

    private static bool TryReadSetting(
        AccountConfiguration configuration,
        string key,
        out string value)
    {
        if (configuration.ProviderSettings.TryGetValue(key, out var stored) &&
            !string.IsNullOrWhiteSpace(stored))
        {
            value = stored;
            return true;
        }

        value = string.Empty;
        return false;
    }
}
