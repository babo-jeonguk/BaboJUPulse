using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Claude Code setup values derived only from the committed account record resolved by its
/// local **QuotaAccountId** and the bundled helper's path. It never edits settings, executes
/// helpers, or reads a configuration directory itself; the setup view inspects only
/// `statusLine` in <see cref="SettingsPath"/> while setup is open.
/// </summary>
public sealed record ClaudeCodeSetupPresentation(
    bool IsAvailable,
    string Heading,
    string ContextNotice,
    string Command,
    string CaptureGeneration,
    string CaptureContext,
    string SettingsPath,
    string UnavailableMessage,
    string UnavailableExplanation)
{
    public const string UnavailableCommandMessage = "Account added; setup command unavailable.";
    public const string ReopenUnavailableMessage = "Setup command unavailable.";

    private const string SettingsFileName = "settings.json";
    private const string SetupHeading = "Finish Claude Code setup";
    private const string UnverifiedNotice = "Subscription not verified";

    public static ClaudeCodeSetupPresentation Unavailable { get; } =
        CreateUnavailable("No command for this account. Don't reuse another account's.");

    public static ClaudeCodeSetupPresentation HelperMissing { get; } =
        CreateUnavailable("Helper missing. Restore the complete app folder.");

    public static ClaudeCodeSetupPresentation HelperPathUnsupported { get; } =
        CreateUnavailable("Move the app to a drive-letter folder without $, `, or curly double quotes.");

    /// <summary>False for an account without a declared folder: there is no file to name.</summary>
    public bool HasSettingsFolder => SettingsPath.Length > SettingsFileName.Length;

    /// <summary>
    /// Footer text for a reopened setup screen. The Add flow keeps its own added message.
    /// </summary>
    public string ResolveReopenStatusText(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        var name = alias.Trim();
        if (IsAvailable)
        {
            return name.Length == 0 ? SetupHeading : name;
        }

        return name.Length == 0 ? ReopenUnavailableMessage : $"{name}: {ReopenUnavailableMessage}";
    }

    public static ClaudeCodeSetupPresentation Create(
        AccountConfiguration? configuration,
        QuotaAccountId? committedAccountId,
        string? helperPath)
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

        if (!TryReadSetting(configuration, "captureGeneration", out var generation) ||
            !TryReadSetting(configuration, "captureContext", out var context) ||
            !ClaudeCodeHelperCommand.IsCanonicalId(generation) ||
            !ClaudeCodeHelperCommand.IsCanonicalId(context))
        {
            return Unavailable;
        }

        if (helperPath is null)
        {
            return HelperMissing;
        }

        if (ClaudeCodeHelperCommand.TryCreate(helperPath, generation, context) is not { } command)
        {
            return HelperPathUnsupported;
        }

        return new ClaudeCodeSetupPresentation(
            IsAvailable: true,
            Heading: SetupHeading,
            ContextNotice: UnverifiedNotice,
            Command: command,
            CaptureGeneration: generation,
            CaptureContext: context,
            SettingsPath: TryReadSetting(configuration, "claudeConfigDir", out var directory)
                ? $"{directory.TrimEnd('\\', '/')}\\{SettingsFileName}"
                : SettingsFileName,
            UnavailableMessage: string.Empty,
            UnavailableExplanation: string.Empty);
    }

    private static ClaudeCodeSetupPresentation CreateUnavailable(string explanation) => new(
        IsAvailable: false,
        Heading: SetupHeading,
        ContextNotice: UnverifiedNotice,
        Command: string.Empty,
        CaptureGeneration: string.Empty,
        CaptureContext: string.Empty,
        SettingsPath: string.Empty,
        UnavailableMessage: UnavailableCommandMessage,
        UnavailableExplanation: explanation);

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
