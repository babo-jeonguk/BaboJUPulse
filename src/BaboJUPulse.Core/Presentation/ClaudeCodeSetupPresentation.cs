using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Claude Code setup values derived only from the committed account record resolved by its
/// local **QuotaAccountId**. It never edits settings, executes helpers, or reads a
/// configuration directory; <see cref="SettingsPath"/> only names the file to paste into.
/// </summary>
public sealed record ClaudeCodeSetupPresentation(
    bool IsAvailable,
    string Heading,
    string ContextNotice,
    string CommandTemplate,
    string SettingsPath,
    string UnavailableMessage,
    string UnavailableExplanation)
{
    public const string HelperPlaceholder = "<forwarder-path>";
    public const string UnavailableTemplateMessage = "Account added; setup command unavailable.";

    private const string SettingsFileName = "settings.json";
    private const string SetupHeading = "Finish Claude Code setup";
    private const string UnverifiedNotice = "Subscription not verified";

    public static ClaudeCodeSetupPresentation Unavailable { get; } = new(
        IsAvailable: false,
        Heading: SetupHeading,
        ContextNotice: UnverifiedNotice,
        CommandTemplate: string.Empty,
        SettingsPath: string.Empty,
        UnavailableMessage: UnavailableTemplateMessage,
        UnavailableExplanation: "No command for this account. Don't reuse another account's.");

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
            Heading: SetupHeading,
            ContextNotice: UnverifiedNotice,
            CommandTemplate: $"\"{HelperPlaceholder}\" --capture {generation} --context {context}",
            SettingsPath: TryReadSetting(configuration, "configDirectory", out var directory)
                ? $"{directory.TrimEnd('\\', '/')}\\{SettingsFileName}"
                : SettingsFileName,
            UnavailableMessage: string.Empty,
            UnavailableExplanation: string.Empty);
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
