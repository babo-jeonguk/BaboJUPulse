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

public enum ClaudeCodeSetupPillTone
{
    Neutral,
    Caution,
    Critical,
    Accent,
    Healthy,
}

public enum ClaudeCodeSetupReinspectionOutcome
{
    Proceed,
    ShowUpdatedState,
    TextChanged,
}

/// <summary>
/// Immutable progress through the three Claude Code setup steps: copy, paste, use. The
/// text is ready to paste, so the screen does not have to explain commas, braces, or JSON
/// escaping. Copying and opening are only clicks; only a receipt completes setup.
/// </summary>
public sealed record ClaudeCodeSetupGuide
{
    public ClaudeCodeSetupGuide(
        ClaudeCodeSetupPresentation setup,
        ClaudeCodeSettingsState? settingsState = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        Setup = setup;
        SettingsState = settingsState;
    }

    public ClaudeCodeSetupPresentation Setup { get; }

    /// <summary>Null before the first check, or for an account without a declared folder.</summary>
    public ClaudeCodeSettingsState? SettingsState { get; private init; }

    public bool IsCopied { get; private init; }

    public bool IsOpened { get; private init; }

    public PassiveReceiptStatus Receipt { get; private init; }

    public bool IsConnected => Receipt == PassiveReceiptStatus.Received;

    public bool HasReceiptProblem =>
        Receipt is PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable;

    public bool CanCopy =>
        CopyText.Length > 0 &&
        SettingsState is not (ClaudeCodeSettingsState.Invalid or ClaudeCodeSettingsState.CurrentCommand);

    /// <summary>Exactly what the screen shows and Copy writes.</summary>
    public string CopyText =>
        !Setup.IsAvailable
            ? string.Empty
            : CreateCopyText();

    /// <summary>True when the copied entry goes between the file's existing braces.</summary>
    public bool PastesInsideBraces =>
        Setup.IsAvailable &&
        SettingsState is ClaudeCodeSettingsState.EmptyObject or ClaudeCodeSettingsState.NoStatusLine ||
        OutcomeUsesManualEntry();

    /// <summary>True when the copied string literal follows "command": in the file.</summary>
    public bool ShowsCommandKey =>
        Setup.IsAvailable &&
        SettingsState is ClaudeCodeSettingsState.OldCommand or ClaudeCodeSettingsState.CurrentCommand;

    /// <summary>True when the bare command goes into the user's own status line script.</summary>
    public bool UsesStatusLineScript =>
        Setup.IsAvailable && SettingsState == ClaudeCodeSettingsState.OtherStatusLine;

    public string PasteTitle =>
        !Setup.IsAvailable
            ? string.Empty
            : SettingsState switch
            {
                ClaudeCodeSettingsState.NoFile => "Paste into the empty file and save",
                ClaudeCodeSettingsState.EmptyObject => "Paste between { and } and save",
                ClaudeCodeSettingsState.NoStatusLine => "Paste after the first { and save",
                ClaudeCodeSettingsState.OldCommand => "Replace the old command and save",
                ClaudeCodeSettingsState.OtherStatusLine => "Add to your status line script",
                ClaudeCodeSettingsState.Invalid => "Fix the file and save",
                ClaudeCodeSettingsState.Unreadable => "Check settings.json yourself",
                ClaudeCodeSettingsState.CurrentCommand => "Replace the command and save",
                _ when OutcomeUsesManualEntry() => "Paste after the first { and save",
                _ => "Checking settings.json",
            };

    public string ReceiptText =>
        Receipt switch
        {
            PassiveReceiptStatus.Received => "Connected",
            PassiveReceiptStatus.Conflict => "Two sessions disagree. Use one at a time.",
            PassiveReceiptStatus.Unavailable => "Can't read this account's capture.",
            _ => FileReceiptText,
        };

    public ClaudeCodeSetupPillTone PillTone =>
        Receipt switch
        {
            PassiveReceiptStatus.Received => ClaudeCodeSetupPillTone.Healthy,
            PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable => ClaudeCodeSetupPillTone.Critical,
            _ => FilePillTone,
        };

    public ClaudeCodeSetupStepState CopyStep
    {
        get
        {
            if (!Setup.IsAvailable)
            {
                return ClaudeCodeSetupStepState.Pending;
            }

            if (IsConnected || SettingsState == ClaudeCodeSettingsState.CurrentCommand)
            {
                return ClaudeCodeSetupStepState.Done;
            }

            if (!CanCopy)
            {
                return ClaudeCodeSetupStepState.Pending;
            }

            return IsCopied ? ClaudeCodeSetupStepState.Done : ClaudeCodeSetupStepState.Current;
        }
    }

    /// <summary>Opening the file is not saving it, so only a receipt completes this step.</summary>
    public ClaudeCodeSetupStepState PasteStep
    {
        get
        {
            if (!Setup.IsAvailable)
            {
                return ClaudeCodeSetupStepState.Pending;
            }

            if (IsConnected || SettingsState == ClaudeCodeSettingsState.CurrentCommand)
            {
                return ClaudeCodeSetupStepState.Done;
            }

            if (SettingsState == ClaudeCodeSettingsState.Invalid)
            {
                return ClaudeCodeSetupStepState.Current;
            }

            return IsCopied ? ClaudeCodeSetupStepState.Current : ClaudeCodeSetupStepState.Pending;
        }
    }

    /// <summary>
    /// A paste the app cannot see, such as into a script, must not hold this step back, so
    /// copying is enough to make it current when there is no file to open.
    /// </summary>
    public ClaudeCodeSetupStepState UseStep
    {
        get
        {
            if (!Setup.IsAvailable)
            {
                return ClaudeCodeSetupStepState.Pending;
            }

            if (IsConnected)
            {
                return ClaudeCodeSetupStepState.Done;
            }

            if (SettingsState == ClaudeCodeSettingsState.CurrentCommand)
            {
                return ClaudeCodeSetupStepState.Current;
            }

            if (!IsCopied)
            {
                return ClaudeCodeSetupStepState.Pending;
            }

            return IsOpened || UsesStatusLineScript || !Setup.HasSettingsFolder
                ? ClaudeCodeSetupStepState.Current
                : ClaudeCodeSetupStepState.Pending;
        }
    }

    /// <summary>
    /// Applies a new look at the file. Text copied for another state no longer fits, so it
    /// has to be copied again.
    /// </summary>
    public ClaudeCodeSetupGuide WithSettingsState(ClaudeCodeSettingsState? settingsState)
    {
        if (settingsState == SettingsState)
        {
            return this;
        }

        var updated = this with { SettingsState = settingsState };
        return updated.CopyText == CopyText
            ? updated
            : updated with { IsCopied = false, IsOpened = false };
    }

    public ClaudeCodeSetupGuide WithSample(ClaudeCodeSetupSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var nextState = sample.SettingsState ?? SettingsState;
        var updated = WithSettingsState(nextState);
        if (IsConnected)
        {
            return updated;
        }

        return updated with { Receipt = sample.Receipt };
    }

    public ClaudeCodeSetupGuide WithReceipt(PassiveReceiptStatus receipt) =>
        IsConnected ? this : this with { Receipt = receipt };

    /// <summary>
    /// Decides what a re-inspection may do next. Invalid and an already saved command
    /// need no copy or open stop; another state with different copy text requires the
    /// user to copy again.
    /// </summary>
    public static ClaudeCodeSetupReinspectionOutcome ClassifyReinspection(
        ClaudeCodeSetupGuide previous,
        ClaudeCodeSetupGuide updated)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(updated);

        if (updated.SettingsState is ClaudeCodeSettingsState.Invalid or ClaudeCodeSettingsState.CurrentCommand)
        {
            return ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState;
        }

        return string.Equals(updated.CopyText, previous.CopyText, StringComparison.Ordinal)
            ? ClaudeCodeSetupReinspectionOutcome.Proceed
            : ClaudeCodeSetupReinspectionOutcome.TextChanged;
    }

    public ClaudeCodeSetupGuide MarkCopied() =>
        Setup.IsAvailable && CanCopy ? this with { IsCopied = true } : this;

    public ClaudeCodeSetupGuide MarkOpened() =>
        Setup.HasSettingsFolder ? this with { IsOpened = true } : this;

    private string CreateCopyText() =>
        SettingsState switch
        {
            ClaudeCodeSettingsState.NoFile => CreateSettingsDocument(Setup.Command),
            ClaudeCodeSettingsState.EmptyObject => CreateSettingsEntry(Setup.Command),
            ClaudeCodeSettingsState.NoStatusLine => $"{CreateSettingsEntry(Setup.Command)},",
            ClaudeCodeSettingsState.OldCommand or ClaudeCodeSettingsState.CurrentCommand =>
                CreateJsonString(Setup.Command),
            ClaudeCodeSettingsState.OtherStatusLine => Setup.Command,
            ClaudeCodeSettingsState.Unreadable => Setup.Command,
            ClaudeCodeSettingsState.Invalid => string.Empty,
            _ when OutcomeUsesManualEntry() => $"{CreateSettingsEntry(Setup.Command)},",
            _ => string.Empty,
        };

    private bool OutcomeUsesManualEntry() =>
        Setup.IsAvailable &&
        SettingsState is null &&
        !Setup.HasSettingsFolder;

    private string FileReceiptText =>
        !Setup.HasSettingsFolder
            ? "Waiting"
            : SettingsState switch
            {
                null => "Checking",
                ClaudeCodeSettingsState.NoFile or ClaudeCodeSettingsState.NoStatusLine or
                    ClaudeCodeSettingsState.EmptyObject => "Not saved yet",
                ClaudeCodeSettingsState.OldCommand => "Old command",
                ClaudeCodeSettingsState.OtherStatusLine => "Other status line in use",
                ClaudeCodeSettingsState.Invalid => "Fix settings.json",
                ClaudeCodeSettingsState.Unreadable => "Can't read settings.json",
                ClaudeCodeSettingsState.CurrentCommand => "Saved. Run Claude Code",
                _ => "Checking",
            };

    private ClaudeCodeSetupPillTone FilePillTone
    {
        get
        {
            if (!Setup.HasSettingsFolder)
            {
                return ClaudeCodeSetupPillTone.Neutral;
            }

            return SettingsState switch
            {
                ClaudeCodeSettingsState.OldCommand or ClaudeCodeSettingsState.OtherStatusLine or
                    ClaudeCodeSettingsState.Unreadable => ClaudeCodeSetupPillTone.Caution,
                ClaudeCodeSettingsState.Invalid => ClaudeCodeSetupPillTone.Critical,
                ClaudeCodeSettingsState.CurrentCommand => ClaudeCodeSetupPillTone.Accent,
                _ => ClaudeCodeSetupPillTone.Neutral,
            };
        }
    }

    private static string CreateSettingsDocument(string command) =>
        $"{{\n{CreateSettingsEntry(command)}\n}}";

    private static string CreateSettingsEntry(string command)
    {
        // Relaxed escaping keeps non-ASCII folder names readable; the text is pasted into a
        // local JSON file and is never embedded in HTML.
        var value = Encode(command);
        return $"  \"statusLine\": {{\n    \"type\": \"command\",\n    \"command\": \"{value}\"\n  }}";
    }

    private static string CreateJsonString(string command) => $"\"{Encode(command)}\"";

    private static string Encode(string value) =>
        JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString();
}
