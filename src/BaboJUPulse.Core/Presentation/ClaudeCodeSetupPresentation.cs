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
    string Intro,
    string ContextNotice,
    string CommandTemplate,
    string PlaceholderExplanation,
    string HelperInstruction,
    string DestinationInstruction,
    string NewStatusLineInstruction,
    string JsonHint,
    string ExistingStatusLineInstruction,
    string GuidePointer,
    string ResultInstruction,
    string WaitingHelp,
    string ReceivedHelp,
    string Limitations,
    string Ownership,
    string SwitchGuidance,
    string UnavailableMessage,
    string UnavailableExplanation)
{
    public const string UnavailableTemplateMessage = "Account added; setup command unavailable.";

    public static ClaudeCodeSetupPresentation Unavailable { get; } = new(
        IsAvailable: false,
        Heading: "Finish Claude Code setup",
        Intro: string.Empty,
        ContextNotice: "The local Account exists, but its subscription and source are unverified.",
        CommandTemplate: string.Empty,
        PlaceholderExplanation: string.Empty,
        HelperInstruction: string.Empty,
        DestinationInstruction: string.Empty,
        NewStatusLineInstruction: string.Empty,
        JsonHint: string.Empty,
        ExistingStatusLineInstruction: string.Empty,
        GuidePointer: string.Empty,
        ResultInstruction: string.Empty,
        WaitingHelp: string.Empty,
        ReceivedHelp: string.Empty,
        Limitations: string.Empty,
        Ownership: string.Empty,
        SwitchGuidance: string.Empty,
        UnavailableMessage: UnavailableTemplateMessage,
        UnavailableExplanation:
            "BaboJUPulse has no usable command for this Account. Don't use a command from another Account. Choose Done to close; the Account stays added.");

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
            Intro:
                "Your Account is added. To see its quota in BaboJUPulse, set up a Claude Code status line. Claude Code can run a command for its status line, the small display that shows session information. That command can also share quota values locally.",
            ContextNotice:
                "Claude Code sends no account ID with these values. BaboJUPulse cannot verify which subscription or folder they came from.",
            CommandTemplate: $"\"<forwarder-path>\" --capture {generation} --context {context}",
            PlaceholderExplanation:
                "In your copy, replace only <forwarder-path> with the full path to the .exe. Use forward slashes (/) and keep the quotes. Leave the --capture and --context values as shown.",
            HelperInstruction:
                "Get BaboJUPulse.ClaudeCode.StatusLine.exe from the project's self-contained Windows publish. Keep it in a folder you control. It saves the five-hour and seven-day quota values that Claude Code reports for BaboJUPulse to read.",
            DestinationInstruction:
                "Open the Claude Code user settings for the configuration folder you selected when adding this Account (CLAUDE_CONFIG_DIR). Change only the statusLine setting for that folder, not project or managed settings.",
            NewStatusLineInstruction:
                "Add a statusLine entry with type set to \"command\". Set its command value to your edited command. Keep your other settings.",
            JsonHint:
                "In JSON, write each quote around the helper path as \\\". The Copy button gives you the command, not a JSON entry.",
            ExistingStatusLineInstruction:
                "Don't replace it with the helper alone. Use your own wrapper: a script that passes the same input to the helper and your existing command. Keep the existing command's output and options so your status line still displays. Set statusLine to run the wrapper.",
            GuidePointer:
                "For a JSON example and a wrapper example, see docs/claude-code-statusline.md in the BaboJUPulse repository.",
            ResultInstruction:
                "Use Claude Code normally with CLAUDE_CONFIG_DIR set to that same folder. In the BaboJUPulse Tray Popup, look at this Account.",
            WaitingHelp:
                "“Waiting for status line data” means no valid data has arrived yet.",
            ReceivedHelp:
                "“Status line data received; backend source time is unknown” means BaboJUPulse accepted local data. It does not tell you when the provider measured it.",
            Limitations:
                "Use this command only in the selected folder. A project or managed status line can override it. Separate folders do not prove separate subscriptions: shared credentials or a Console login stored outside the folder can still be the same login. Don't copy this command to another folder or send one session's data to several helpers.",
            Ownership:
                "BaboJUPulse does not start Claude Code, inspect the folder's contents, or change or restore Claude Code settings.",
            SwitchGuidance:
                "Before switching logins, organizations, or configuration folders, stop the old Claude Code sessions. Remove this Account from BaboJUPulse and remove its command from the old user settings. Enroll again for the new context and install the new command. Never reuse the old command. A login change in the same folder can go undetected.",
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
