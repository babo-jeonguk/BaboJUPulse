using System.Text.Encodings.Web;
using System.Text.Json;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public enum ClaudeCodeSetupStepState
{
    Pending,
    Current,
    Done,
}

/// <summary>
/// Immutable progress through the three Claude Code setup steps: copy, paste, use. The
/// text is ready to paste, so the screen does not have to explain commas, braces, or JSON
/// escaping. Copying and opening are only clicks; only a receipt completes setup.
/// </summary>
public sealed record ClaudeCodeSetupGuide
{
    public ClaudeCodeSetupGuide(ClaudeCodeSetupPresentation setup, bool isSettingsFileEmpty)
    {
        ArgumentNullException.ThrowIfNull(setup);
        Setup = setup;
        IsSettingsFileEmpty = isSettingsFileEmpty;
    }

    public ClaudeCodeSetupPresentation Setup { get; }

    /// <summary>True when the settings file is missing or has no settings to keep.</summary>
    public bool IsSettingsFileEmpty { get; private init; }

    /// <summary>Only the user knows this, because the app never reads the file.</summary>
    public bool HasStatusLine { get; private init; }

    public bool IsCopied { get; private init; }

    public bool IsOpened { get; private init; }

    public PassiveReceiptStatus Receipt { get; private init; }

    /// <summary>True when the copied text goes between the file's existing braces.</summary>
    public bool PastesInsideBraces => !HasStatusLine && !IsSettingsFileEmpty;

    /// <summary>Exactly what the screen shows and Copy writes.</summary>
    public string CopyText =>
        !Setup.IsAvailable
            ? string.Empty
            : HasStatusLine
                ? Setup.Command
                : IsSettingsFileEmpty
                    ? $"{{\n{CreateSettingsEntry(Setup.Command)}\n}}"
                    : $"{CreateSettingsEntry(Setup.Command)},";

    public string PasteTitle =>
        HasStatusLine
            ? "Add to your status line script"
            : IsSettingsFileEmpty
                ? "Paste over the empty file and save"
                : "Paste after the first { and save";

    public bool IsConnected => Receipt == PassiveReceiptStatus.Received;

    public bool HasReceiptProblem =>
        Receipt is PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable;

    public string ReceiptText => Receipt switch
    {
        PassiveReceiptStatus.Received => "Connected",
        PassiveReceiptStatus.Conflict => "Two sessions disagree. Use one at a time.",
        PassiveReceiptStatus.Unavailable => "Can't read this account's capture.",
        _ => "Waiting",
    };

    public ClaudeCodeSetupStepState CopyStep =>
        IsCopied || IsConnected ? ClaudeCodeSetupStepState.Done : ClaudeCodeSetupStepState.Current;

    /// <summary>Opening the file is not saving it, so only a receipt completes this step.</summary>
    public ClaudeCodeSetupStepState PasteStep =>
        IsConnected
            ? ClaudeCodeSetupStepState.Done
            : IsCopied ? ClaudeCodeSetupStepState.Current : ClaudeCodeSetupStepState.Pending;

    /// <summary>
    /// A paste the app cannot see, such as into a script, must not hold this step back, so
    /// copying is enough to make it current when there is no file to open.
    /// </summary>
    public ClaudeCodeSetupStepState UseStep =>
        IsConnected
            ? ClaudeCodeSetupStepState.Done
            : IsCopied && (IsOpened || HasStatusLine || !Setup.HasSettingsFolder)
                ? ClaudeCodeSetupStepState.Current
                : ClaudeCodeSetupStepState.Pending;

    public ClaudeCodeSetupGuide WithStatusLine(bool hasStatusLine) =>
        hasStatusLine == HasStatusLine
            ? this
            : this with { HasStatusLine = hasStatusLine, IsCopied = false, IsOpened = false };

    /// <summary>
    /// Applies a new look at the file. Text copied for the other case no longer fits, so it
    /// has to be copied again; a bare command fits either way.
    /// </summary>
    public ClaudeCodeSetupGuide WithSettingsFile(bool isEmpty) =>
        isEmpty == IsSettingsFileEmpty
            ? this
            : this with
            {
                IsSettingsFileEmpty = isEmpty,
                IsCopied = IsCopied && HasStatusLine,
                IsOpened = false,
            };

    public ClaudeCodeSetupGuide MarkCopied() => Setup.IsAvailable ? this with { IsCopied = true } : this;

    public ClaudeCodeSetupGuide MarkOpened() => Setup.HasSettingsFolder ? this with { IsOpened = true } : this;

    public ClaudeCodeSetupGuide WithReceipt(PassiveReceiptStatus receipt) => this with { Receipt = receipt };

    private static string CreateSettingsEntry(string command)
    {
        // Relaxed escaping keeps non-ASCII folder names readable; the text is pasted into a
        // local JSON file and is never embedded in HTML.
        var value = JsonEncodedText.Encode(command, JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
        return $"  \"statusLine\": {{\n    \"type\": \"command\",\n    \"command\": \"{value}\"\n  }}";
    }
}
