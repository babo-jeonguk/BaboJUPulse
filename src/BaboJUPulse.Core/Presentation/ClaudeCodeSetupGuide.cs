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

public enum ClaudeCodeSetupLayout
{
    EmptyFile,
    HasSettings,
    HasStatusLine,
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

    /// <summary>
    /// The user's manual layout choice while the file layout is unknown: an unreadable file
    /// or an account without a declared folder.
    /// </summary>
    public ClaudeCodeSetupLayout? LayoutChoice { get; private init; }

    public bool HasLayoutChoice =>
        ClaudeCodeSetupPastePlan.OffersLayoutChoice(Setup, SettingsState, IsConnected);

    public bool IsCopied { get; private init; }

    public bool IsOpened { get; private init; }

    public PassiveReceiptStatus Receipt { get; private init; }

    public bool IsConnected => Receipt == PassiveReceiptStatus.Received;

    public bool HasReceiptProblem =>
        Receipt is PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable;

    public ClaudeCodeSetupPastePlan PastePlan =>
        ClaudeCodeSetupPastePlan.Create(Setup, SettingsState, LayoutChoice, IsConnected);

    public bool CanCopy => PastePlan.CanCopy;

    /// <summary>Exactly what the screen shows and Copy writes.</summary>
    public string CopyText => PastePlan.Text;

    /// <summary>True when the copied entry goes between the file's existing braces.</summary>
    public bool PastesInsideBraces => PastePlan.PastesInsideBraces;

    /// <summary>True when the copied string literal follows "command": in the file.</summary>
    public bool ShowsCommandKey => PastePlan.ShowsCommandKey;

    /// <summary>True when the bare command goes into the user's own status line script.</summary>
    public bool UsesStatusLineScript => PastePlan.UsesStatusLineScript;

    public string PasteTitle => PastePlan.Title;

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

    public ClaudeCodeSetupStage Stage
    {
        get
        {
            if (!Setup.IsAvailable)
            {
                return ClaudeCodeSetupStage.Waiting;
            }

            if (IsConnected)
            {
                return ClaudeCodeSetupStage.Connected;
            }

            if (SettingsState == ClaudeCodeSettingsState.CurrentCommand)
            {
                return ClaudeCodeSetupStage.UseWindows;
            }

            if (SettingsState is null && Setup.HasSettingsFolder)
            {
                return ClaudeCodeSetupStage.Waiting;
            }

            if (!Setup.HasSettingsFolder && LayoutChoice is null)
            {
                return ClaudeCodeSetupStage.ChooseLayout;
            }

            if (SettingsState == ClaudeCodeSettingsState.Invalid ||
                (SettingsState == ClaudeCodeSettingsState.Unreadable &&
                 Setup.HasSettingsFolder &&
                 LayoutChoice is null))
            {
                return ClaudeCodeSetupStage.OpenFile;
            }

            var plan = PastePlan;
            if (plan.CanCopy && !IsCopied)
            {
                return ClaudeCodeSetupStage.Copy;
            }

            if (plan.UsesStatusLineScript)
            {
                return ClaudeCodeSetupStage.PasteInScript;
            }

            return Setup.HasSettingsFolder && !IsOpened
                ? ClaudeCodeSetupStage.OpenCopiedFile
                : ClaudeCodeSetupStage.PasteInSettings;
        }
    }

    public ClaudeCodeSetupGuidance Guidance => ClaudeCodeSetupGuidance.For(Stage);

    public ClaudeCodeSetupStepState CopyStep => Guidance.Copy;

    /// <summary>Opening the file is not saving it, so only a receipt completes this step.</summary>
    public ClaudeCodeSetupStepState PasteStep => Guidance.Paste;

    /// <summary>
    /// A paste the app cannot see, such as into a script, must not hold this step back, so
    /// copying is enough to make it current when there is no file to open.
    /// </summary>
    public ClaudeCodeSetupStepState UseStep => Guidance.Use;

    public bool ShowCopyButton => SettingsState != ClaudeCodeSettingsState.CurrentCommand;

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

        var layoutUnknown = settingsState == ClaudeCodeSettingsState.Unreadable ||
            (settingsState is null && !Setup.HasSettingsFolder);
        var updated = this with
        {
            SettingsState = settingsState,
            LayoutChoice = layoutUnknown ? LayoutChoice : null,
        };
        return updated.PastePlan.IsCompatibleWith(PastePlan)
            ? updated
            : updated with { IsCopied = false, IsOpened = false };
    }

    public ClaudeCodeSetupGuide WithLayoutChoice(ClaudeCodeSetupLayout? choice)
    {
        if (!HasLayoutChoice || choice == LayoutChoice)
        {
            return this;
        }

        return this with { LayoutChoice = choice, IsCopied = false, IsOpened = false };
    }

    public ClaudeCodeSetupGuide WithReceipt(PassiveReceiptStatus receipt) =>
        this with { Receipt = receipt };

    public ClaudeCodeSetupGuide MarkCopied() =>
        Setup.IsAvailable && CanCopy ? this with { IsCopied = true } : this;

    public ClaudeCodeSetupGuide MarkOpened() =>
        Setup.HasSettingsFolder ? this with { IsOpened = true } : this;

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
}
